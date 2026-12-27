import json
import threading
import time
from datetime import datetime, timedelta
from sqlalchemy.exc import IntegrityError, OperationalError
from pathlib import Path

from flask import Flask, g, jsonify, request, send_from_directory, redirect
from werkzeug.security import check_password_hash, generate_password_hash

from .admin import admin_bp
from .config import Config
from .db import db
from .models import Base, Note, User
from .security import (
    auth_required,
    issue_token,
    normalize_username,
    public_user,
    validate_password,
)
from .sync import delete_note, note_to_json, parse_datetime, upsert_note
from .updates import decorated_manifest,check_device,DOWNLOAD_RE
from .public_limits import PublicLimit,acquire_signup,lock_public_user,note_metrics,enforce_notes,enforce_device,info


_login_attempts = {}
_attempts_lock = threading.Lock()


def create_app(test_config=None):
    app = Flask(__name__)
    app.config.from_object(Config)
    if test_config:
        app.config.update(test_config)

    db.init_app(app)
    app.register_blueprint(admin_bp, url_prefix="/admin")
    with app.app_context():
        Base.metadata.create_all(db.engine)

    @app.teardown_appcontext
    def remove_session(exception=None):
        db.session.remove()

    @app.get("/admin")
    def admin_redirect():
        return redirect(app.config["PUBLIC_BASE_URL"].rstrip("/")+"/admin/", code=308)

    @app.get("/api/health")
    def health():
        return jsonify({"status": "ok", "service": "desknotes-api", "schemaVersion": 3, "time": datetime.utcnow().isoformat() + "Z"})

    @app.get("/api/public/info")
    def public_info():
        return jsonify(info(app))

    def limit_response(exc):
        db.session.rollback()
        response=jsonify({"error":str(exc)})
        if exc.retry_after:response.headers["Retry-After"]=str(exc.retry_after)
        return response,exc.status

    @app.post("/api/auth/register")
    def register():
        if not app.config.get("ALLOW_REGISTRATION",False):
            return jsonify({"error":"本服务仅供授权账户使用，已关闭自助注册。请使用管理员授权账号，或自行部署 DeskNotes 同步服务。"}),403
        if request.content_length and request.content_length>16384:
            return jsonify({"error":"注册请求过大。"}),413
        try:
            acquire_signup(app,request)
            payload=request.get_json(silent=True)
            try:
                if not isinstance(payload,dict):raise ValueError("注册请求格式无效。")
                username=normalize_username(payload.get("username"))
                password=validate_password(payload.get("password"))
            except ValueError as exc:
                db.session.commit()
                return jsonify({"error":str(exc)}),400
            if db.session.query(User).filter_by(username=username).first() is not None:
                db.session.commit()
                return jsonify({"error":"用户名已存在。"}),409
            user=User(username=username,password_hash=generate_password_hash(password),role="user",public_signup=True)
            db.session.add(user);db.session.flush()
            raw_token,expires_at=issue_token(user);db.session.commit()
            return jsonify({"token":raw_token,"expiresAt":expires_at.isoformat()+"Z","user":public_user(user)}),201
        except PublicLimit as exc:return limit_response(exc)
        except (IntegrityError,OperationalError):
            db.session.rollback()
            return jsonify({"error":"注册请求冲突，请稍后重试。"}),409

    @app.post("/api/auth/login")
    def login():
        payload = request.get_json(silent=True) or {}
        username = str(payload.get("username", "")).strip().lower()
        password = payload.get("password", "")
        client_ip = request.remote_addr or "unknown"
        key = client_ip + "|" + username
        now = time.time()
        with _attempts_lock:
            attempts = [stamp for stamp in _login_attempts.get(key, []) if now - stamp < 300]
            if len(attempts) >= 10:
                return jsonify({"error": "尝试次数过多，请 5 分钟后再试。"}), 429
            _login_attempts[key] = attempts

        user = db.session.query(User).filter_by(username=username).first()
        if user is None or not check_password_hash(user.password_hash, str(password)):
            with _attempts_lock:
                _login_attempts.setdefault(key, []).append(now)
            return jsonify({"error": "用户名或密码错误。"}), 401

        with _attempts_lock:
            _login_attempts.pop(key, None)
        user.last_login_at = datetime.utcnow()
        db.session.flush()
        raw_token, expires_at = issue_token(user)
        db.session.commit()
        return jsonify({
            "token": raw_token,
            "expiresAt": expires_at.isoformat() + "Z",
            "user": public_user(user),
        })

    @app.post("/api/auth/logout")
    @auth_required
    def logout():
        db.session.delete(g.current_token)
        db.session.commit()
        return jsonify({"ok": True})

    @app.get("/api/auth/me")
    @auth_required
    def me():
        return jsonify({"user": public_user(g.current_user)})

    @app.get("/api/sync/notes")
    @auth_required
    def pull_notes():
        since_value = request.args.get("since")
        watermark = datetime.utcnow()
        query = db.session.query(Note).filter(Note.user_id == g.current_user.id, Note.updated_at <= watermark)
        if since_value:
            since = parse_datetime(since_value, "since")
            # Inclusive overlap prevents losing an update around the cursor boundary.
            query = query.filter(Note.updated_at >= since - timedelta(seconds=5))
        notes = query.order_by(Note.updated_at.asc(), Note.id.asc()).all()
        return jsonify({
            "notes": [note_to_json(note) for note in notes],
            "serverTime": watermark.isoformat() + "Z",
        })

    @app.post("/api/sync/notes")
    @auth_required
    def push_notes():
        if g.current_user.public_signup and request.content_length and request.content_length>32*1024*1024:
            return jsonify({"error":"免费账户单次同步请求超过 32 MiB。"}),413
        payload=request.get_json(silent=True)
        items=payload.get("notes") if isinstance(payload,dict) else None
        if not isinstance(items, list) or len(items) > 500:
            return jsonify({"error": "notes 必须是且不超过 500 项的数组。"}), 400
        try:
            limited=lock_public_user(g.current_user)
            before=note_metrics(g.current_user.id) if limited else None
            results = []
            for item in items:
                note, changed = upsert_note(g.current_user, item)
                results.append({"id": note.note_id, "changed": changed, "note": note_to_json(note)})
            if limited:
                after=note_metrics(g.current_user.id)
                if not (after[1]==before[1] and after[0]<=before[0] and all(isinstance(x,dict) and x.get("deleted") is True for x in items)):
                    enforce_notes(app,before,after)
            db.session.commit()
        except PublicLimit as exc:return limit_response(exc)
        except ValueError as exc:
            db.session.rollback()
            return jsonify({"error": str(exc)}), 400
        except (IntegrityError, OperationalError):
            db.session.rollback()
            return jsonify({"error": "并发同步，请稍后重试。"}), 409
        return jsonify({"results": results, "serverTime": datetime.utcnow().isoformat() + "Z"})

    @app.post("/api/sync/notes/<note_id>/delete")
    @auth_required
    def remove_note(note_id):
        payload = request.get_json(silent=True) or {}
        try:
            limited=lock_public_user(g.current_user)
            before=note_metrics(g.current_user.id) if limited else None
            modified_utc = parse_datetime(payload.get("modifiedUtc"))
            note, changed = delete_note(g.current_user, note_id, modified_utc)
            if limited:
                after=note_metrics(g.current_user.id)
                if after[1]>before[1]:enforce_notes(app,before,after)
            db.session.commit()
        except PublicLimit as exc:return limit_response(exc)
        except ValueError as exc:
            db.session.rollback()
            return jsonify({"error": str(exc)}), 400
        except (IntegrityError, OperationalError):
            db.session.rollback()
            return jsonify({"error": "并发同步，请稍后重试。"}), 409
        return jsonify({"changed": changed, "note": note_to_json(note)})

    @app.get("/api/version/latest")
    def latest_version():
        result=decorated_manifest(app)
        if result is None:return jsonify({"error":"尚未发布有效版本。"}),404
        response=jsonify(result);response.headers["Cache-Control"]="no-store";return response

    @app.post("/api/update/check")
    @auth_required
    def device_update_check():
        if g.current_user.role!="user":return jsonify({"error":"设备检查需要普通用户账户。"}),403
        try:
            payload=request.get_json(silent=True)
            if lock_public_user(g.current_user) and isinstance(payload,dict):
                enforce_device(app,g.current_user.id,payload.get("deviceId"))
            check_device(g.current_user,payload)
        except PublicLimit as e:return limit_response(e)
        except ValueError as e:
            db.session.rollback();return jsonify({"error":str(e)}),400
        except (IntegrityError,OperationalError):
            db.session.rollback();return jsonify({"error":"并发设备检查，请重试。"}),409
        result=decorated_manifest(app)
        if result is None:return jsonify({"error":"尚未发布有效版本。"}),404
        response=jsonify(result);response.headers["Cache-Control"]="no-store";return response

    @app.get("/api/update/<path:filename>")
    def download_update(filename):
        directory=Path(app.config["RELEASE_DIR"]).resolve();target=directory/filename
        if not DOWNLOAD_RE.fullmatch(filename) or target.is_symlink() or target.resolve().parent!=directory:return jsonify({"error":"文件名无效。"}),400
        response=send_from_directory(directory,filename,as_attachment=True);response.headers["Cache-Control"]="no-store";return response

    @app.errorhandler(ValueError)
    def handle_value_error(error):
        return jsonify({"error": str(error)}), 400

    return app


app = create_app()


if __name__ == "__main__":
    app.run(host="127.0.0.1", port=8777, debug=False)
