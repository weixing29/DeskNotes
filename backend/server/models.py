from datetime import datetime

from sqlalchemy import BigInteger, Boolean, Column, DateTime, Float, ForeignKey, Integer, String, Text, UniqueConstraint, Index
from sqlalchemy.orm import declarative_base, relationship
from sqlalchemy.dialects import mysql

from .db import db


Base = declarative_base()
ID_TYPE=BigInteger().with_variant(Integer,"sqlite")
TIME_TYPE=DateTime().with_variant(mysql.DATETIME(fsp=6),"mysql").with_variant(mysql.DATETIME(fsp=6),"mariadb")
NOTE_TEXT=Text().with_variant(mysql.LONGTEXT(),"mysql").with_variant(mysql.LONGTEXT(),"mariadb")


def utcnow():
    return datetime.utcnow()


class User(Base):
    __tablename__ = "users"

    id = Column(ID_TYPE, primary_key=True)
    username = Column(String(64), nullable=False, unique=True)
    password_hash = Column(String(255), nullable=False)
    role = Column(String(16), nullable=False, default="user")
    is_active = Column(Boolean, nullable=False, default=True)
    public_signup = Column(Boolean, nullable=False, default=False, server_default="0", index=True)
    created_at = Column(TIME_TYPE, nullable=False, default=utcnow)
    last_login_at = Column(TIME_TYPE, nullable=True)

    tokens = relationship("AuthToken", back_populates="user", cascade="all, delete-orphan")
    notes = relationship("Note", back_populates="user", cascade="all, delete-orphan")


class AuthToken(Base):
    __tablename__ = "auth_tokens"

    id = Column(ID_TYPE, primary_key=True)
    user_id = Column(ID_TYPE, ForeignKey("users.id", ondelete="CASCADE"), nullable=False)
    token_hash = Column(String(64), nullable=False, unique=True)
    created_at = Column(TIME_TYPE, nullable=False, default=utcnow)
    expires_at = Column(TIME_TYPE, nullable=False)

    user = relationship("User", back_populates="tokens")


class Note(Base):
    __tablename__ = "notes"
    __table_args__ = (UniqueConstraint("user_id", "note_id", name="uq_notes_user_note"), Index("ix_notes_user_modified","user_id","modified_utc"), Index("ix_notes_user_updated","user_id","updated_at"),)

    id = Column(ID_TYPE, primary_key=True)
    user_id = Column(ID_TYPE, ForeignKey("users.id", ondelete="CASCADE"), nullable=False)
    note_id = Column(String(64), nullable=False)
    title = Column(String(512), nullable=False, default="", server_default="")
    source = Column(String(128), nullable=False, default="DeskNotes", server_default="DeskNotes")
    category = Column(String(64), nullable=False, default="待分类", server_default="待分类")
    category_locked = Column(Boolean, nullable=False, default=False, server_default="0")
    source_hash = Column(String(64), nullable=False, default="", server_default="")
    text = Column(NOTE_TEXT, nullable=False, default="")
    rtf = Column(NOTE_TEXT, nullable=False, default="")
    x = Column(Integer, nullable=False, default=0)
    y = Column(Integer, nullable=False, default=0)
    width = Column(Integer, nullable=False, default=340)
    height = Column(Integer, nullable=False, default=280)
    color = Column(String(32), nullable=False, default="Yellow")
    font_size = Column(Float, nullable=False, default=11.0)
    created_utc = Column(TIME_TYPE, nullable=False, default=utcnow)
    modified_utc = Column(TIME_TYPE, nullable=False, default=utcnow)
    deleted = Column(Boolean, nullable=False, default=False)
    updated_at = Column(TIME_TYPE, nullable=False, default=utcnow)

    user = relationship("User", back_populates="notes")



class UpdateDevice(Base):
    __tablename__="update_devices"
    user_id=Column(ID_TYPE,ForeignKey("users.id",ondelete="CASCADE"),primary_key=True)
    device_id=Column(String(64),primary_key=True)
    device_name=Column(String(128),nullable=False,default="")
    installed_version=Column(String(32),nullable=False,default="")
    seen_push_id=Column(String(36),nullable=False,default="")
    last_seen_at=Column(TIME_TYPE,nullable=False,default=utcnow,index=True)

class ReleasePush(Base):
    __tablename__="release_push"
    id=Column(Integer,primary_key=True)
    push_id=Column(String(36),nullable=False,default="")
    pushed_version=Column(String(32),nullable=False,default="")
    release_sha256=Column(String(64),nullable=False,default="")
    pushed_at=Column(TIME_TYPE,nullable=True)

class SignupControl(Base):
    __tablename__="signup_control"
    id=Column(Integer,primary_key=True)
    window_start=Column(TIME_TYPE,nullable=False,default=utcnow)
    attempts=Column(Integer,nullable=False,default=0)

class SignupRate(Base):
    __tablename__="signup_rate"
    source_key=Column(String(64),primary_key=True)
    window_start=Column(TIME_TYPE,nullable=False,default=utcnow)
    attempts=Column(Integer,nullable=False,default=0)
    last_seen_at=Column(TIME_TYPE,nullable=False,default=utcnow,index=True)
