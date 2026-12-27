import hashlib
import json
import re
import threading
import time
from pathlib import Path

from flask import Blueprint, Flask, abort, current_app, g, jsonify, render_template, request, session
from sqlalchemy import func
from werkzeug.security import check_password_hash

from .db import db
from .models import Note, User
from .classification import classify
from .security import public_user


admin_bp = Blueprint("admin", __name__, template_folder="templates")
_login_attempts = {}
_attempts_lock = threading.Lock()
VERSION_RE = re.compile(r"^\d+\.\d+\.\d+$")


def admin_required(view):
    def wrapped(*args, **kwargs):
        user_id = session.get("admin_user_id")
        user = db.session.get(User, user_id) if user_id else None
        if user is None or user.role != "admin" or not user.is_active:
            return jsonify({"error": "管理员登录已失效。"}), 401
        g.admin_user = user
        return view(*args, **kwargs)

    wrapped.__name__ = view.__name__
    return wrapped


def read_latest_release(app):
    path = Path(app.config["RELEASE_DIR"]) / "latest.json"
    if not path.exists():
        return None
    try:
        return json.loads(path.read_text(encoding="utf-8"))
    except (OSError, json.JSONDecodeError):
        return None


@admin_bp.get("/")
def index():
    if session.get("admin_user_id"):
        return render_template("admin.html")
    return render_template("admin_login.html")


@admin_bp.post("/login")
def login():
    payload = request.get_json(silent=True) or {}
    username = str(payload.get("username", "")).strip().lower()
    password = str(payload.get("password", ""))
    key = (request.remote_addr or "unknown") + "|" + username
    now = time.time()
    with _attempts_lock:
        attempts = [stamp for stamp in _login_attempts.get(key, []) if now - stamp < 300]
        if len(attempts) >= 10:
            return jsonify({"error": "尝试次数过多，请 5 分钟后再试。"}), 429
        _login_attempts[key] = attempts

    user = db.session.query(User).filter_by(username=username, role="admin").first()
    if user is None or not user.is_active or not check_password_hash(user.password_hash, password):
        with _attempts_lock:
            _login_attempts.setdefault(key, []).append(now)
        return jsonify({"error": "管理员账号或密码错误。"}), 401

    with _attempts_lock:
        _login_attempts.pop(key, None)
    session.permanent = True
    session["admin_user_id"] = user.id
    return jsonify({"user": public_user(user)})


@admin_bp.post("/logout")
def logout():
    session.clear()
    return jsonify({"ok": True})


@admin_bp.get("/api/me")
@admin_required
def me():
    return jsonify({"user": public_user(g.admin_user)})


@admin_bp.get("/api/overview")
@admin_required
def overview():
    total_users = db.session.query(func.count(User.id)).scalar() or 0
    active_users = db.session.query(func.count(User.id)).filter(User.is_active.is_(True)).scalar() or 0
    admin_users = db.session.query(func.count(User.id)).filter(User.role == "admin").scalar() or 0
    total_notes = db.session.query(func.count(Note.id)).scalar() or 0
    active_notes = db.session.query(func.count(Note.id)).filter(Note.deleted.is_(False)).scalar() or 0
    deleted_notes = total_notes - active_notes
    storage_bytes = db.session.query(
        func.coalesce(func.sum(func.length(Note.text) + func.length(Note.rtf)), 0)
    ).scalar() or 0
    recent_users = db.session.query(User).order_by(User.created_at.desc()).limit(6).all()
    return jsonify({
        "users": {
            "total": total_users,
            "active": active_users,
            "admins": admin_users,
            "recent": [public_user(user) for user in recent_users],
        },
        "notes": {
            "total": total_notes,
            "active": active_notes,
            "deleted": deleted_notes,
            "storageBytes": int(storage_bytes),
        },
        "latestRelease": read_latest_release(current_app),
    })


@admin_bp.get("/api/users")
@admin_required
def users():
    page = max(1, int(request.args.get("page", 1)))
    page_size = max(1, min(100, int(request.args.get("pageSize", 20))))
    search = request.args.get("q", "").strip()
    total_query = db.session.query(User)
    if search:
        total_query = total_query.filter(User.username.ilike("%" + search + "%"))
    total = total_query.count()

    query = db.session.query(User, func.count(Note.id)).outerjoin(Note, Note.user_id == User.id)
    if search:
        query = query.filter(User.username.ilike("%" + search + "%"))
    rows = query.group_by(User.id).order_by(User.created_at.desc()).offset((page - 1) * page_size).limit(page_size).all()
    return jsonify({
        "total": total,
        "page": page,
        "pageSize": page_size,
        "items": [
            dict(public_user(user), noteCount=int(note_count))
            for user, note_count in rows
        ],
    })


@admin_bp.post("/api/users/<int:user_id>/status")
@admin_required
def update_user_status(user_id):
    if user_id == g.admin_user.id:
        return jsonify({"error": "不能禁用当前管理员账户。"}), 400
    user = db.session.get(User, user_id)
    if user is None:
        return jsonify({"error": "用户不存在。"}), 404
    payload = request.get_json(silent=True) or {}
    user.is_active = bool(payload.get("active", True))
    db.session.commit()
    return jsonify({"user": public_user(user)})


@admin_bp.post("/api/users/<int:user_id>/role")
@admin_required
def update_user_role(user_id):
    user = db.session.get(User, user_id)
    if user is None:
        return jsonify({"error": "用户不存在。"}), 404
    payload = request.get_json(silent=True) or {}
    role = payload.get("role")
    if role not in {"admin", "user"}:
        return jsonify({"error": "角色无效。"}), 400
    if user.id == g.admin_user.id and role != "admin":
        return jsonify({"error": "不能取消当前管理员角色的权限。"}), 400
    if user.role == "admin" and role != "admin":
        admin_count = db.session.query(func.count(User.id)).filter(User.role == "admin").scalar() or 0
        if admin_count <= 1:
            return jsonify({"error": "系统至少需要保留一名管理员。"}), 400
    user.role = role
    db.session.commit()
    return jsonify({"user": public_user(user)})


@admin_bp.delete("/api/users/<int:user_id>")
@admin_required
def delete_user(user_id):
    if user_id == g.admin_user.id:
        return jsonify({"error": "不能删除当前管理员账户。"}), 400
    user = db.session.get(User, user_id)
    if user is None:
        return jsonify({"error": "用户不存在。"}), 404
    if user.role == "admin":
        admin_count = db.session.query(func.count(User.id)).filter(User.role == "admin").scalar() or 0
        if admin_count <= 1:
            return jsonify({"error": "系统至少需要保留一名管理员。"}), 400
    username = user.username
    db.session.delete(user)
    db.session.commit()
    return jsonify({"ok": True, "username": username})


@admin_bp.get("/api/notes")
@admin_required
def notes():
    page = max(1, int(request.args.get("page", 1)))
    page_size = max(1, min(100, int(request.args.get("pageSize", 20))))
    user_id = request.args.get("userId")
    include_deleted = request.args.get("includeDeleted", "false").lower() == "true"
    query = db.session.query(Note, User.username).join(User, User.id == Note.user_id)
    if user_id:
        query = query.filter(Note.user_id == int(user_id))
    if not include_deleted:
        query = query.filter(Note.deleted.is_(False))
    total = query.count()
    rows = query.order_by(Note.modified_utc.desc()).offset((page - 1) * page_size).limit(page_size).all()
    return jsonify({
        "total": total,
        "page": page,
        "pageSize": page_size,
        "items": [
            {
                "id": note.note_id,
                "userId": note.user_id,
                "username": username,
                "preview": "私密笔记（内容隐藏）" if (note.category=="账户与安全" or classify(note.title,note.text,note.source)=="账户与安全") else (note.text or "")[:160],
                "category": note.category,
                "source": note.source,
                "serverUpdatedUtc": note.updated_at.isoformat() + "Z",
                "textLength": len(note.text or ""),
                "rtfLength": len(note.rtf or ""),
                "color": note.color,
                "deleted": note.deleted,
                "createdUtc": note.created_utc.isoformat() + "Z",
                "modifiedUtc": note.modified_utc.isoformat() + "Z",
            }
            for note, username in rows
        ],
    })


@admin_bp.get("/api/releases")
@admin_required
def releases():
    release_dir = Path(current_app.config["RELEASE_DIR"])
    release_dir.mkdir(parents=True, exist_ok=True)
    files = []
    for path in release_dir.iterdir():
        if path.is_file() and path.suffix.lower() == ".zip":
            files.append({
                "name": path.name,
                "size": path.stat().st_size,
                "modifiedAt": path.stat().st_mtime,
            })
    files.sort(key=lambda item: item["name"], reverse=True)
    return jsonify({"latest": read_latest_release(current_app), "files": files})


@admin_bp.post("/api/releases/upload")
@admin_required
def upload_release():
    payload = request.form
    version = str(payload.get("version", "")).strip()
    notes = str(payload.get("notes", "")).strip()
    upload = request.files.get("file")
    if not VERSION_RE.match(version):
        return jsonify({"error": "版本号格式应为 x.y.z。"}), 400
    if upload is None or not upload.filename.lower().endswith(".zip"):
        return jsonify({"error": "请上传 ZIP 更新包。"}), 400

    release_dir = Path(current_app.config["RELEASE_DIR"])
    release_dir.mkdir(parents=True, exist_ok=True)
    filename = "DeskNotes-" + version + ".zip"
    target = release_dir / filename
    temp = release_dir / (filename + "." + str(time.time_ns()) + ".tmp")
    upload.save(temp)
    sha256 = hashlib.sha256(temp.read_bytes()).hexdigest()
    temp.replace(target)
    public_base = current_app.config.get("PUBLIC_BASE_URL", "https://notes.example.com/desknotes-api/")
    manifest = {
        "version": version,
        "url": public_base.rstrip("/") + "/api/update/" + filename,
        "sha256": sha256,
        "notes": notes,
    }
    latest = release_dir / "latest.json"
    temp_latest = release_dir / ("latest.json." + str(time.time_ns()) + ".tmp")
    temp_latest.write_text(json.dumps(manifest, ensure_ascii=False, indent=2), encoding="utf-8")
    temp_latest.replace(latest)
    return jsonify({"ok": True, "release": manifest})
