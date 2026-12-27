"""Bounded, transactional self-service cloud signup and public account quotas."""
import hashlib,hmac,ipaddress
from datetime import timedelta
from sqlalchemy import func,cast,LargeBinary,text
from .db import db
from .models import User,Note,SignupControl,SignupRate,UpdateDevice,utcnow
class PublicLimit(ValueError):
    def __init__(self,message,status=413,retry_after=None):
        super().__init__(message);self.status=status;self.retry_after=retry_after

def source_key(app,request):
    try:
        remote=ipaddress.ip_address(request.remote_addr or "0.0.0.0")
    except ValueError:
        remote=ipaddress.ip_address("0.0.0.0")
    # Only a loopback reverse proxy explicitly configured to overwrite X-Real-IP is trusted.
    if remote.is_loopback and app.config.get("TRUST_LOCAL_PROXY",False):
        try:remote=ipaddress.ip_address(request.headers.get("X-Real-IP",""))
        except ValueError:pass
    # Group IPv6 privacy addresses by /64; store a keyed pseudonym, never the raw address.
    source=str(ipaddress.ip_network(str(remote)+"/64",strict=False)) if remote.version==6 else str(remote)
    return hmac.new(str(app.config["SECRET_KEY"]).encode(),source.encode(),hashlib.sha256).hexdigest()

def sqlite_write_lock():
    if db.engine.dialect.name=="sqlite":
        # SQLite has no row locks; serialize writers before measuring limits.
        db.session.execute(text("BEGIN IMMEDIATE"))

def acquire_signup(app,request):
    sqlite_write_lock()
    current=utcnow()
    gate=db.session.query(SignupControl).filter_by(id=1).with_for_update().first()
    if gate is None:
        gate=SignupControl(id=1,window_start=current,attempts=0);db.session.add(gate);db.session.flush()
    if gate.window_start<=current-timedelta(hours=1):gate.window_start=current;gate.attempts=0
    if gate.attempts>=app.config["PUBLIC_SIGNUP_GLOBAL_PER_HOUR"]:
        raise PublicLimit("公开注册请求过多，请稍后再试。",429,3600)
    key=source_key(app,request)
    row=db.session.query(SignupRate).filter_by(source_key=key).with_for_update().first()
    if row is None:
        row=SignupRate(source_key=key,window_start=current,attempts=0,last_seen_at=current);db.session.add(row)
    elif row.window_start<=current-timedelta(hours=1):
        row.window_start=current;row.attempts=0
    if row.attempts>=app.config["PUBLIC_SIGNUP_PER_SOURCE_PER_HOUR"]:
        raise PublicLimit("此网络注册次数已达上限，请一小时后再试。",429,3600)
    # Global gate serializes account creation across workers, not just one process.
    count=len(db.session.query(User.id).filter(User.public_signup.is_(True)).with_for_update().all())
    if count>=app.config["PUBLIC_MAX_ACCOUNTS"]:
        raise PublicLimit("免费云同步名额已满，请稍后再试，或自行部署同步服务。",429,3600)
    gate.attempts+=1;row.attempts+=1;row.last_seen_at=current
    db.session.query(SignupRate).filter(SignupRate.last_seen_at<current-timedelta(days=1)).delete(synchronize_session=False)

def lock_public_user(user):
    if not user.public_signup:return False
    sqlite_write_lock()
    db.session.query(User).filter_by(id=user.id).with_for_update().populate_existing().one()
    return True

def note_metrics(user_id):
    # Locking SELECT reads current committed rows on MySQL even under REPEATABLE READ.
    # Only byte lengths/deletion flags, not note content, are returned to Python.
    def byte_len(column):
        return func.length(cast(column,LargeBinary)) if db.engine.dialect.name=="sqlite" else func.octet_length(column)
    size=sum(func.coalesce(byte_len(column),0) for column in (Note.text,Note.rtf,Note.title,Note.source,Note.category,Note.source_hash))
    rows=db.session.query(Note.deleted,size).filter_by(user_id=user_id).with_for_update().all()
    return (sum(not deleted for deleted,_ in rows),len(rows),sum(int(value or 0) for _,value in rows))

def enforce_notes(app,before,after):
    # Existing over-limit rows may be deleted or reduced; no growth beyond any limit.
    names=("有效便笺数量","便笺记录总数","云同步存储容量")
    limits=(app.config["PUBLIC_MAX_ACTIVE_NOTES"],app.config["PUBLIC_MAX_TOTAL_NOTES"],app.config["PUBLIC_MAX_STORAGE_BYTES"])
    for name,old,new,limit in zip(names,before,after,limits):
        if new>limit and new>old:
            label=f"{limit//1048576} MiB" if name=="云同步存储容量" and limit>=1048576 else str(limit)
            raise PublicLimit(f"免费账户{name}已达到上限（{label}）。请清理已有便笺或自行部署同步服务。")

def enforce_device(app,user_id,device_id):
    rows=db.session.query(UpdateDevice.device_id).filter_by(user_id=user_id).with_for_update().all()
    if not any(row[0]==device_id for row in rows) and len(rows)>=app.config["PUBLIC_MAX_DEVICES"]:
        raise PublicLimit("免费账户登记设备数已达上限，请自行部署同步服务。",429,3600)

def info(app):
    return {"registrationEnabled":bool(app.config["ALLOW_REGISTRATION"]),"publicAccountLimit":app.config["PUBLIC_MAX_ACCOUNTS"],
        "maxStorageBytes":app.config["PUBLIC_MAX_STORAGE_BYTES"],"maxActiveNotes":app.config["PUBLIC_MAX_ACTIVE_NOTES"],
        "maxTotalRecords":app.config["PUBLIC_MAX_TOTAL_NOTES"],"maxDevices":app.config["PUBLIC_MAX_DEVICES"],
        "signupPerSourcePerHour":app.config["PUBLIC_SIGNUP_PER_SOURCE_PER_HOUR"],"signupGlobalPerHour":app.config["PUBLIC_SIGNUP_GLOBAL_PER_HOUR"],
        "accountIsolation":True,"endToEndEncrypted":False}
