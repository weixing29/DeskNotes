import re
from datetime import datetime, timedelta, timezone

from .models import Note, db, utcnow
from .classification import CATEGORIES, classify


def parse_datetime(value, field_name="modifiedUtc"):
    if value is None:
        return utcnow()
    if not isinstance(value, str):
        raise ValueError(field_name + " 必须是 ISO 时间字符串。")
    text = value.strip()
    date_match = re.fullmatch(r"/Date\((-?\d+)(?:[+-]\d{4})?\)/", text)
    if date_match:
        milliseconds = int(date_match.group(1))
        parsed = datetime.fromtimestamp(milliseconds / 1000.0, tz=timezone.utc).replace(tzinfo=None)
    else:
        if text.endswith("Z"):
            text = text[:-1] + "+00:00"
        try:
            parsed = datetime.fromisoformat(text)
        except ValueError:
            raise ValueError(field_name + " 时间格式无效。")
    if parsed.tzinfo is not None:
        parsed = parsed.astimezone(timezone.utc).replace(tzinfo=None)
    if parsed > utcnow() + timedelta(days=1):
        raise ValueError(field_name + " 不能超前于当前时间。")
    return parsed


def clamp_int(value, default, minimum, maximum, field_name):
    if value is None:
        return default
    try:
        parsed = int(value)
    except (TypeError, ValueError):
        raise ValueError(field_name + " 必须是整数。")
    return max(minimum, min(maximum, parsed))


def clamp_float(value, default, minimum, maximum, field_name):
    if value is None:
        return default
    try:
        parsed = float(value)
    except (TypeError, ValueError):
        raise ValueError(field_name + " 必须是数字。")
    return max(minimum, min(maximum, parsed))


def note_to_json(note):
    return {
        "id": note.note_id,
        "title": note.title or "",
        "source": note.source or "DeskNotes",
        "category": note.category or "待分类",
        "categoryLocked": bool(note.category_locked),
        "sourceHash": note.source_hash or "",
        "serverUpdatedUtc": note.updated_at.isoformat() + "Z",
        "text": note.text,
        "rtf": note.rtf,
        "x": note.x,
        "y": note.y,
        "width": note.width,
        "height": note.height,
        "color": note.color,
        "fontSize": note.font_size,
        "createdUtc": note.created_utc.isoformat() + "Z",
        "modifiedUtc": note.modified_utc.isoformat() + "Z",
        "deleted": note.deleted,
    }


def bounded_text(payload, key, default, limit):
    value=payload.get(key, default)
    if value is None:
        value=default
    if not isinstance(value, str) or len(value)>limit:
        raise ValueError(key+" 字段无效。")
    return value


def upsert_note(user, payload):
    if not isinstance(payload, dict):
        raise ValueError("便笺数据必须是对象。")
    note_id = payload.get("id")
    if not isinstance(note_id, str) or not note_id.strip() or len(note_id) > 64:
        raise ValueError("便笺 id 无效。")
    note_id = note_id.strip()
    modified_utc = parse_datetime(payload.get("modifiedUtc"))
    existing = db.session.query(Note).filter_by(user_id=user.id, note_id=note_id).with_for_update().first()
    deleted = payload.get("deleted", False)
    if not isinstance(deleted,bool):
        raise ValueError("deleted 必须是布尔值。")
    # Tombstones retain identity even if an older device wakes much later.
    if existing is not None and existing.deleted:
        return existing, False
    if existing is not None and existing.modified_utc > modified_utc:
        return existing, False

    text=payload.get("text","")
    rtf=payload.get("rtf","")
    if not isinstance(text,str) or not isinstance(rtf,str):
        raise ValueError("便笺 text 和 rtf 必须是文本。")
    if len(text)>2_000_000 or len(rtf)>24_000_000:
        raise ValueError("便笺内容超过大小限制。")
    title=bounded_text(payload,"title",existing.title if existing else "",512)
    source=bounded_text(payload,"source",existing.source if existing else "DeskNotes",128) or "DeskNotes"
    source_hash=bounded_text(payload,"sourceHash",existing.source_hash if existing else "",64)
    if source_hash and not re.fullmatch(r"[0-9a-fA-F]{64}",source_hash):
        raise ValueError("sourceHash 字段无效。")
    source_hash=source_hash.lower()
    locked=payload.get("categoryLocked",bool(existing.category_locked) if existing else False)
    if not isinstance(locked,bool):
        raise ValueError("categoryLocked 必须是布尔值。")
    category=bounded_text(payload,"category",existing.category if existing else "",64)
    if locked and category not in CATEGORIES:
        raise ValueError("无效的便笺分类。")
    if not locked:
        category=classify(title,text,source)
    if deleted:
        # Wipe content when deleting as the existing API does; keep only identity/times.
        text=rtf=title=source_hash=""
        locked=False
        category="待分类"
    fields=dict(title=title,source=source,source_hash=source_hash,category=category,category_locked=locked,
        text=text,rtf=rtf,
        x=clamp_int(payload.get("x"),0,-100000,100000,"x"),
        y=clamp_int(payload.get("y"),0,-100000,100000,"y"),
        width=clamp_int(payload.get("width"),340,260,1400,"width"),
        height=clamp_int(payload.get("height"),280,180,1100,"height"),
        color=str(payload.get("color") or "Yellow")[:32],
        font_size=clamp_float(payload.get("fontSize"),11.0,8.0,32.0,"fontSize"),deleted=deleted)
    # Same timestamp cannot replace a different note via a stale device. Deletion wins a tie.
    if existing is not None and existing.modified_utc == modified_utc and not deleted:
        return existing,False
    if existing is not None and all(getattr(existing,k)==v for k,v in fields.items()):
        # Old clients omitted metadata; identical data must not advance the legacy shifted timestamp.
        if not any(k in payload for k in ("title","source","category","categoryLocked","sourceHash")):
            return existing,False
    if existing is None:
        existing=Note(user_id=user.id,note_id=note_id)
        existing.created_utc=parse_datetime(payload.get("createdUtc"),"createdUtc")
        db.session.add(existing)
    for k,v in fields.items():
        setattr(existing,k,v)
    existing.modified_utc=modified_utc
    existing.updated_at=utcnow()
    db.session.flush()
    return existing,True


def delete_note(user,note_id,modified_utc):
    if not isinstance(note_id,str) or not note_id.strip() or len(note_id)>64:
        raise ValueError("便笺 id 无效。")
    note=db.session.query(Note).filter_by(user_id=user.id,note_id=note_id.strip()).with_for_update().first()
    if note is not None and (note.deleted or note.modified_utc>modified_utc):
        return note,False
    if note is None:
        note=Note(user_id=user.id,note_id=note_id.strip())
        db.session.add(note)
    note.text=note.rtf=note.title=note.source_hash=""
    note.category="待分类"
    note.category_locked=False
    note.deleted=True
    note.modified_utc=modified_utc
    note.updated_at=utcnow()
    db.session.flush()
    return note,True
