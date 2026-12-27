import re
from datetime import datetime, timedelta, timezone

from .models import Note, db, utcnow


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
        parsed = parsed.astimezone().replace(tzinfo=None)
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


def upsert_note(user, payload):
    if not isinstance(payload, dict):
        raise ValueError("便笺数据必须是对象。")
    note_id = payload.get("id")
    if not isinstance(note_id, str) or not note_id.strip() or len(note_id) > 64:
        raise ValueError("便笺 id 无效。")
    note_id = note_id.strip()

    modified_utc = parse_datetime(payload.get("modifiedUtc"))
    existing = (
        db.session.query(Note)
        .filter_by(user_id=user.id, note_id=note_id)
        .first()
    )
    if existing is not None and existing.modified_utc > modified_utc:
        return existing, False

    text = payload.get("text", "")
    rtf = payload.get("rtf", "")
    if not isinstance(text, str) or not isinstance(rtf, str):
        raise ValueError("便笺 text 和 rtf 必须是文本。")
    if len(text) > 2_000_000 or len(rtf) > 24_000_000:
        raise ValueError("便笺内容超过大小限制。")

    if existing is None:
        existing = Note(user_id=user.id, note_id=note_id)
        db.session.add(existing)

    existing.text = text
    existing.rtf = rtf
    existing.x = clamp_int(payload.get("x"), 0, -100000, 100000, "x")
    existing.y = clamp_int(payload.get("y"), 0, -100000, 100000, "y")
    existing.width = clamp_int(payload.get("width"), 340, 260, 1400, "width")
    existing.height = clamp_int(payload.get("height"), 280, 180, 1100, "height")
    existing.color = str(payload.get("color") or "Yellow")[:32]
    existing.font_size = clamp_float(payload.get("fontSize"), 11.0, 8.0, 32.0, "fontSize")
    existing.created_utc = parse_datetime(payload.get("createdUtc"), "createdUtc")
    existing.modified_utc = modified_utc
    existing.deleted = bool(payload.get("deleted", False))
    existing.updated_at = utcnow()
    db.session.flush()
    return existing, True


def delete_note(user, note_id, modified_utc):
    if not isinstance(note_id, str) or not note_id.strip() or len(note_id) > 64:
        raise ValueError("便笺 id 无效。")
    note = (
        db.session.query(Note)
        .filter_by(user_id=user.id, note_id=note_id.strip())
        .first()
    )
    if note is not None and note.modified_utc > modified_utc:
        return note, False
    if note is None:
        note = Note(user_id=user.id, note_id=note_id.strip())
        db.session.add(note)
    note.text = ""
    note.rtf = ""
    note.deleted = True
    note.modified_utc = modified_utc
    note.updated_at = utcnow()
    db.session.flush()
    return note, True
