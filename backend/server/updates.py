"""Release checks and authenticated device receipts, no forced install."""
import hashlib,json,re,uuid,zipfile,os
from contextlib import contextmanager
from datetime import timedelta
from pathlib import Path
from urllib.parse import urlsplit
from .db import db
from .models import ReleasePush,UpdateDevice,User,utcnow
VERSION_RE=re.compile(r"^[0-9]{1,6}\.[0-9]{1,6}\.[0-9]{1,6}$")
INSTALLED_RE=re.compile(r"^[0-9]{1,6}\.[0-9]{1,6}\.[0-9]{1,6}(?:\.[0-9]{1,6})?$")
DEVICE_RE=re.compile(r"^[A-Za-z0-9_.-]{8,64}$")
HASH_RE=re.compile(r"^[0-9a-fA-F]{64}$")
DOWNLOAD_RE=re.compile(r"^DeskNotes-(?:Setup-)?[0-9]{1,6}\.[0-9]{1,6}\.[0-9]{1,6}\.(?:zip|exe)$")
def iso(v):return v.isoformat()+"Z" if v else None
def version_tuple(v):
    if not isinstance(v,str) or not INSTALLED_RE.fullmatch(v):return ()
    p=tuple(map(int,v.split(".")));return p+(0,)*(4-len(p))
def manifest(app):
    try:
        data=json.loads((Path(app.config["RELEASE_DIR"])/"latest.json").read_text(encoding="utf-8"))
        return data if isinstance(data,dict) else None
    except (OSError,ValueError):return None
def sha256_file(path):
    h=hashlib.sha256()
    with open(path,"rb") as f:
        for b in iter(lambda:f.read(1048576),b""):h.update(b)
    return h.hexdigest()
def package_valid(path):
    try:
        with zipfile.ZipFile(path) as z:
            entries=z.infolist()
            if not entries or len(entries)>128 or sum(e.file_size for e in entries)>134217728:return False
            names=[e.filename for e in entries]
            if any(n.startswith("/") or chr(92) in n or ":" in n or ".." in n.split("/") for n in names):return False
            if len(names)!=len(set(n.lower() for n in names)):return False
            if not any(n.split("/")[-1].lower()=="desknotes.exe" for n in names):return False
            return z.testzip() is None
    except (OSError,RuntimeError,ValueError,zipfile.BadZipFile,NotImplementedError):return False
def validate_release(app,data=None):
    data=manifest(app) if data is None else data
    r={"valid":False,"message":"未发布有效版本。","expectedSha256":None,"actualSha256":None,"size":None}
    if not isinstance(data,dict):return r
    v=data.get("version");h=data.get("sha256");base=app.config["PUBLIC_BASE_URL"].rstrip("/")
    if not isinstance(v,str) or not VERSION_RE.fullmatch(v):r["message"]="版本号无效。";return r
    if not isinstance(h,str) or not HASH_RE.fullmatch(h):r["message"]="清单 SHA-256 无效。";return r
    r["expectedSha256"]=h.lower();parsed=urlsplit(base);file=f"DeskNotes-{v}.zip"
    if parsed.scheme!="https" or not parsed.hostname or parsed.username or parsed.password or parsed.query or parsed.fragment or data.get("url")!=base+"/api/update/"+file:
        r["message"]="更新包地址不是允许的 HTTPS 发布地址。";return r
    directory=Path(app.config["RELEASE_DIR"]).resolve();path=directory/file
    try:
        if not path.is_file() or path.is_symlink() or path.resolve().parent!=directory:r["message"]="服务器缺少对应版本安装包。";return r
        r["size"]=path.stat().st_size;r["actualSha256"]=sha256_file(path)
    except OSError:r["message"]="无法读取服务器安装包。";return r
    if r["actualSha256"]!=r["expectedSha256"]:r["message"]="安装包 SHA-256 与清单不一致。";return r
    if not package_valid(path):r["message"]="ZIP 安装包结构或完整性无效。";return r
    r["valid"]=True;r["message"]="SHA-256 与 ZIP 完整性校验通过。";return r
@contextmanager
def release_lock(app):
    d=Path(app.config["RELEASE_DIR"]);d.mkdir(parents=True,exist_ok=True)
    with open(d/".release.lock","a+b") as f:
        if os.name=="nt":
            import msvcrt
            if f.tell()==0:f.write(b"0");f.flush()
            f.seek(0);msvcrt.locking(f.fileno(),msvcrt.LK_LOCK,1)
            try:yield
            finally:f.seek(0);msvcrt.locking(f.fileno(),msvcrt.LK_UNLCK,1)
        else:
            import fcntl
            fcntl.flock(f,fcntl.LOCK_EX)
            try:yield
            finally:fcntl.flock(f,fcntl.LOCK_UN)
def current_push():return db.session.get(ReleasePush,1)
def push_info(p):
    return {"pushId":p.push_id,"pushedVersion":p.pushed_version,"pushedAt":iso(p.pushed_at)} if p and p.push_id else None
def matches_release(p,data):
    return bool(p and p.push_id and data and p.pushed_version==data.get("version") and p.release_sha256==str(data.get("sha256","")).lower())
def decorated_manifest(app,data=None):
    data=manifest(app) if data is None else data
    if data is None:return None
    result={k:v for k,v in data.items() if k not in ("pushId","pushedAt","pushedVersion")}
    p=current_push()
    if matches_release(p,data):result.update(push_info(p))
    return result
def record_push(data):
    p=db.session.query(ReleasePush).filter_by(id=1).with_for_update().first()
    if p is None:p=ReleasePush(id=1);db.session.add(p)
    p.push_id=str(uuid.uuid4());p.pushed_version=data["version"];p.release_sha256=data["sha256"].lower();p.pushed_at=utcnow()
    db.session.commit();return push_info(p)
def check_device(user,payload):
    if not isinstance(payload,dict):raise ValueError("设备更新请求格式无效。")
    did=payload.get("deviceId");name=payload.get("deviceName");v=payload.get("installedVersion");seen=payload.get("seenPushId","") or ""
    if not isinstance(did,str) or not DEVICE_RE.fullmatch(did):raise ValueError("deviceId 无效。")
    if not isinstance(name,str) or not name.strip() or len(name)>128 or any(ord(c)<32 or ord(c)==127 for c in name):raise ValueError("deviceName 无效。")
    if not version_tuple(v):raise ValueError("installedVersion 无效。")
    if not isinstance(seen,str) or len(seen)>36:raise ValueError("seenPushId 无效。")
    if seen:
        try:seen=str(uuid.UUID(seen))
        except ValueError:raise ValueError("seenPushId 无效。")
    d=db.session.query(UpdateDevice).filter_by(user_id=user.id,device_id=did).with_for_update().first()
    if d is None:d=UpdateDevice(user_id=user.id,device_id=did);db.session.add(d)
    d.device_name=name.strip();d.installed_version=v;d.last_seen_at=utcnow()
    p=current_push();active=p.push_id if p else ""
    if seen and (seen==active or d.seen_push_id!=active):d.seen_push_id=seen
    db.session.commit()
def device_status(app,data):
    p=current_push();matching=matches_release(p,data);now=utcnow()
    rows=db.session.query(UpdateDevice,User.username).join(User,User.id==UpdateDevice.user_id).order_by(UpdateDevice.last_seen_at.desc()).all()
    devices=[]
    for d,username in rows:
        online=d.last_seen_at>=now-timedelta(seconds=180);received=bool(matching and d.seen_push_id==p.push_id)
        upgraded=bool(matching and version_tuple(d.installed_version)>=version_tuple(p.pushed_version))
        status="已升级" if upgraded else "已收到提醒" if received else "等待客户端检查" if matching else "暂无本版本推送"
        devices.append({"userId":d.user_id,"username":username,"deviceId":d.device_id,"deviceName":d.device_name,"installedVersion":d.installed_version,"seenPushId":d.seen_push_id,"lastSeenAt":iso(d.last_seen_at),"online":online,"received":received,"upgraded":upgraded,"status":status})
    return {"push":push_info(p) if matching else None,"lastPush":push_info(p),"devices":devices,"onlineSeconds":180,"summary":{"total":len(devices),"online":sum(d["online"] for d in devices),"received":sum(d["received"] for d in devices),"upgraded":sum(d["upgraded"] for d in devices)}}
