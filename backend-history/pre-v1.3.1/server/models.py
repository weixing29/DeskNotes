from datetime import datetime

from sqlalchemy import Boolean, Column, DateTime, Float, ForeignKey, Integer, String, Text, UniqueConstraint
from sqlalchemy.orm import declarative_base, relationship

from .db import db


Base = declarative_base()


def utcnow():
    return datetime.utcnow()


class User(Base):
    __tablename__ = "users"

    id = Column(Integer, primary_key=True)
    username = Column(String(64), nullable=False, unique=True)
    password_hash = Column(String(255), nullable=False)
    role = Column(String(16), nullable=False, default="user")
    is_active = Column(Boolean, nullable=False, default=True)
    created_at = Column(DateTime, nullable=False, default=utcnow)
    last_login_at = Column(DateTime, nullable=True)

    tokens = relationship("AuthToken", back_populates="user", cascade="all, delete-orphan")
    notes = relationship("Note", back_populates="user", cascade="all, delete-orphan")


class AuthToken(Base):
    __tablename__ = "auth_tokens"

    id = Column(Integer, primary_key=True)
    user_id = Column(Integer, ForeignKey("users.id", ondelete="CASCADE"), nullable=False)
    token_hash = Column(String(64), nullable=False, unique=True)
    created_at = Column(DateTime, nullable=False, default=utcnow)
    expires_at = Column(DateTime, nullable=False)

    user = relationship("User", back_populates="tokens")


class Note(Base):
    __tablename__ = "notes"
    __table_args__ = (UniqueConstraint("user_id", "note_id", name="uq_notes_user_note"),)

    id = Column(Integer, primary_key=True)
    user_id = Column(Integer, ForeignKey("users.id", ondelete="CASCADE"), nullable=False)
    note_id = Column(String(64), nullable=False)
    title = Column(String(512), nullable=False, default="", server_default="")
    source = Column(String(128), nullable=False, default="DeskNotes", server_default="DeskNotes")
    category = Column(String(64), nullable=False, default="待分类", server_default="待分类")
    category_locked = Column(Boolean, nullable=False, default=False, server_default="0")
    source_hash = Column(String(64), nullable=False, default="", server_default="")
    text = Column(Text, nullable=False, default="")
    rtf = Column(Text, nullable=False, default="")
    x = Column(Integer, nullable=False, default=0)
    y = Column(Integer, nullable=False, default=0)
    width = Column(Integer, nullable=False, default=340)
    height = Column(Integer, nullable=False, default=280)
    color = Column(String(32), nullable=False, default="Yellow")
    font_size = Column(Float, nullable=False, default=11.0)
    created_utc = Column(DateTime, nullable=False, default=utcnow)
    modified_utc = Column(DateTime, nullable=False, default=utcnow)
    deleted = Column(Boolean, nullable=False, default=False)
    updated_at = Column(DateTime, nullable=False, default=utcnow)

    user = relationship("User", back_populates="notes")


