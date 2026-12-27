import hashlib
import re
import secrets
from datetime import datetime, timedelta
from functools import wraps

from flask import g, jsonify, request

from .db import db
from .models import AuthToken, User, utcnow


USERNAME_RE = re.compile(r"^[A-Za-z0-9_.-]{3,32}$")


def normalize_username(value):
    if not isinstance(value, str):
        raise ValueError("用户名必须是文本。")
    username = value.strip().lower()
    if not USERNAME_RE.match(username):
        raise ValueError("用户名需为 3–32 位字母、数字、点、下划线或连字符。")
    return username


def validate_password(value):
    if not isinstance(value, str) or len(value) < 8 or len(value) > 128:
        raise ValueError("密码长度需为 8–128 位。")
    return value


def hash_token(raw_token):
    return hashlib.sha256(raw_token.encode("utf-8")).hexdigest()


def issue_token(user):
    raw_token = secrets.token_urlsafe(32)
    expires_at = utcnow() + timedelta(days=30)
    token = AuthToken(
        user_id=user.id,
        token_hash=hash_token(raw_token),
        created_at=utcnow(),
        expires_at=expires_at,
    )
    db.session.add(token)
    db.session.flush()
    return raw_token, expires_at


def load_auth_token():
    header = request.headers.get("Authorization", "")
    if not header.startswith("Bearer "):
        return None
    raw_token = header[7:].strip()
    if not raw_token:
        return None
    return db.session.query(AuthToken).filter_by(token_hash=hash_token(raw_token)).first()


def auth_required(view):
    @wraps(view)
    def wrapped(*args, **kwargs):
        token = load_auth_token()
        if token is None or token.expires_at <= utcnow():
            return jsonify({"error": "登录已失效，请重新登录。"}), 401
        user = db.session.get(User, token.user_id)
        if user is None:
            return jsonify({"error": "用户不存在。"}), 401
        if not user.is_active:
            return jsonify({"error": "账户已被禁用。"}), 403
        g.current_user = user
        g.current_token = token
        return view(*args, **kwargs)

    return wrapped


def public_user(user):
    return {
        "id": user.id,
        "username": user.username,
        "role": user.role,
        "isActive": user.is_active,
        "publicSignup":bool(user.public_signup),
        "createdAt": user.created_at.isoformat() + "Z",
        "lastLoginAt": user.last_login_at.isoformat() + "Z" if user.last_login_at else None,
    }
