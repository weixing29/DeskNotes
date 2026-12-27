"""Portable self-hosted settings. Never commit a production secret or database URI."""
import os,secrets,tempfile
from datetime import timedelta
from pathlib import Path
from urllib.parse import urlsplit

_MODE=os.environ.get("DESKNOTES_ENV","development").strip().lower()
_PROD=_MODE in ("production","prod")
_DB=os.environ.get("DESKNOTES_DATABASE_URL")
_SECRET=os.environ.get("DESKNOTES_SECRET_KEY")
_BASE=os.environ.get("DESKNOTES_PUBLIC_BASE_URL","http://127.0.0.1:8777/")
if _PROD:
    if not _DB:
        raise RuntimeError("Production requires DESKNOTES_DATABASE_URL.")
    if not _SECRET or len(_SECRET)<32 or _SECRET.lower().startswith(("replace","change","example","dev-only")):
        raise RuntimeError("Production requires a unique strong DESKNOTES_SECRET_KEY (32+ characters).")
    parsed=urlsplit(_BASE)
    if parsed.scheme!="https" or not parsed.hostname or parsed.username or parsed.password or parsed.query or parsed.fragment:
        raise RuntimeError("Production requires an explicit HTTPS DESKNOTES_PUBLIC_BASE_URL.")
_DATA=Path(os.environ.get("DESKNOTES_DATA_DIR",str(Path(__file__).resolve().parent/"data"))).expanduser().resolve()
_DATA.mkdir(parents=True,exist_ok=True)
class Config:
    SQLALCHEMY_DATABASE_URI=_DB or "sqlite:///"+(_DATA/"desknotes-dev.sqlite3").as_posix()
    SQLALCHEMY_TRACK_MODIFICATIONS=False
    RELEASE_DIR=os.environ.get("DESKNOTES_RELEASE_DIR",str(_DATA/"releases"))
    PUBLIC_BASE_URL=_BASE
    ALLOW_REGISTRATION = os.environ.get("DESKNOTES_ALLOW_REGISTRATION","false").strip().lower() in ("1","true","yes","on")
    TRUST_LOCAL_PROXY = os.environ.get("DESKNOTES_TRUST_LOCAL_PROXY","false").strip().lower() in ("1","true","yes","on")
    PUBLIC_MAX_ACCOUNTS = int(os.environ.get("DESKNOTES_PUBLIC_MAX_ACCOUNTS","200"))
    PUBLIC_MAX_ACTIVE_NOTES = int(os.environ.get("DESKNOTES_PUBLIC_MAX_ACTIVE_NOTES","1000"))
    PUBLIC_MAX_TOTAL_NOTES = int(os.environ.get("DESKNOTES_PUBLIC_MAX_TOTAL_NOTES","3000"))
    PUBLIC_MAX_STORAGE_BYTES = int(os.environ.get("DESKNOTES_PUBLIC_MAX_STORAGE_BYTES",str(20*1024*1024)))
    PUBLIC_SIGNUP_PER_SOURCE_PER_HOUR = int(os.environ.get("DESKNOTES_PUBLIC_SIGNUP_PER_SOURCE_PER_HOUR","3"))
    PUBLIC_SIGNUP_GLOBAL_PER_HOUR = int(os.environ.get("DESKNOTES_PUBLIC_SIGNUP_GLOBAL_PER_HOUR","30"))
    PUBLIC_MAX_DEVICES = int(os.environ.get("DESKNOTES_PUBLIC_MAX_DEVICES","20"))
    TOKEN_DAYS=int(os.environ.get("DESKNOTES_TOKEN_DAYS","30"))
    SECRET_KEY=_SECRET or secrets.token_urlsafe(48)
    SESSION_COOKIE_NAME="desknotes_admin"
    SESSION_COOKIE_HTTPONLY=True
    SESSION_COOKIE_SAMESITE="Lax"
    SESSION_COOKIE_SECURE=_PROD or urlsplit(_BASE).scheme=="https"
    PERMANENT_SESSION_LIFETIME=timedelta(hours=12)
    MAX_CONTENT_LENGTH=64*1024*1024
    JSON_SORT_KEYS=False
class TestConfig(Config):
    TESTING=True
    SQLALCHEMY_DATABASE_URI="sqlite:///:memory:"
