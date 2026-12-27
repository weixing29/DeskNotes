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

    @app.post("/api/auth/register")
    def register():
        payload = request.get_json(silent=True) or {}
        try:
            username = normalize_username(payload.get("username"))
            password = validate_password(payload.get("password"))
        except ValueError as exc:
            return jsonify({"error": str(exc)}), 400

        if db.session.query(User).filter_by(username=username).first() is not None:
            return jsonify({"error": "用户名已存在。"}), 409

        user = User(username=username, password_hash=generate_password_hash(password))
        db.session.add(user)
        db.session.flush()
        raw_token, expires_at = issue_token(user)
        db.session.commit()
        return jsonify({
            "token": raw_token,
            "expiresAt": expires_at.isoformat() + "Z",
            "user": public_user(user),
        }), 201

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
        payload = request.get_json(silent=True) or {}
        items = payload.get("notes")
        if not isinstance(items, list) or len(items) > 500:
            return jsonify({"error": "notes 必须是且不超过 500 项的数组。"}), 400
        try:
            results = []
            for item in items:
                note, changed = upsert_note(g.current_user, item)
                results.append({"id": note.note_id, "changed": changed, "note": note_to_json(note)})
            db.session.commit()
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
            modified_utc = parse_datetime(payload.get("modifiedUtc"))
            note, changed = delete_note(g.current_user, note_id, modified_utc)
            db.session.commit()
        except ValueError as exc:
            db.session.rollback()
            return jsonify({"error": str(exc)}), 400
        except (IntegrityError, OperationalError):
            db.session.rollback()
            return jsonify({"error": "并发同步，请稍后重试。"}), 409
        return jsonify({"changed": changed, "note": note_to_json(note)})

    @app.get("/api/version/latest")
    def latest_version():
        latest_path = Path(app.config["RELEASE_DIR"]) / "latest.json"
        if not latest_path.exists():
            return jsonify({"error": "尚未发布版本。"}), 404
        try:
            return jsonify(json.loads(latest_path.read_text(encoding="utf-8")))
        except (OSError, json.JSONDecodeError):
            return jsonify({"error": "版本清单无效。"}), 500

    @app.get("/api/update/<path:filename>")
    def download_update(filename):
        if Path(filename).name != filename or filename in {"", ".", ".."}:
            return jsonify({"error": "文件名无效。"}), 400
        return send_from_directory(app.config["RELEASE_DIR"], filename, as_attachment=True)

    @app.errorhandler(ValueError)
    def handle_value_error(error):
        return jsonify({"error": str(error)}), 400

    return app


app = create_app()


if __name__ == "__main__":
    app.run(host="127.0.0.1", port=8777, debug=False)
