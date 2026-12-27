import hashlib,io,json,tempfile,unittest,zipfile
from datetime import timedelta
from pathlib import Path
from server.app import create_app
from server.db import db
from server.models import User,UpdateDevice,utcnow
from werkzeug.security import generate_password_hash
class UpdateTests(unittest.TestCase):
 def setUp(self):
  self.tmp=tempfile.TemporaryDirectory();self.root=Path(self.tmp.name)
  self.app=create_app({"TESTING":True,"ALLOW_REGISTRATION":True,"SECRET_KEY":"test-only","SQLALCHEMY_DATABASE_URI":"sqlite:///:memory:","RELEASE_DIR":str(self.root),"PUBLIC_BASE_URL":"https://example.com/desknotes-api/"})
  self.c=self.app.test_client()
  with self.app.app_context():
   db.session.add(User(username="admin",password_hash=generate_password_hash("test-password"),role="admin"));db.session.commit()
  token=self.c.post("/api/auth/register",json={"username":"alice","password":"test-password"}).get_json()["token"];self.auth={"Authorization":"Bearer "+token};self.release=self.write_release("1.4.0")
 def tearDown(self):
  with self.app.app_context():db.session.remove();db.engine.dispose()
  self.tmp.cleanup()
 def write_release(self,v):
  filename=f"DeskNotes-{v}.zip";p=self.root/filename
  with zipfile.ZipFile(p,"w") as z:z.writestr("DeskNotes.exe",b"synthetic package")
  m={"version":v,"url":"https://example.com/desknotes-api/api/update/"+filename,"sha256":hashlib.sha256(p.read_bytes()).hexdigest(),"notes":"synthetic"}
  (self.root/"latest.json").write_text(json.dumps(m));return m
 def login(self):
  r=self.c.post("/admin/login",json={"username":"admin","password":"test-password"});self.assertEqual(r.status_code,200);return {"X-CSRF-Token":r.get_json()["csrfToken"]}
 def push(self,headers,release=None):
  m=release or self.release;return self.c.post("/admin/api/releases/push",json={"version":m["version"],"sha256":m["sha256"]},headers=headers)
 def check(self,version="1.3.2",seen="",name="TEST-PC"):
  return self.c.post("/api/update/check",json={"deviceId":"0123456789abcdef","deviceName":name,"installedVersion":version,"seenPushId":seen},headers=self.auth)
 def test_push_csrf_receipt_offline_and_upgrade(self):
  self.assertEqual(self.push({}).status_code,401)
  csrf=self.login()
  self.assertEqual(self.push({}).status_code,403);self.assertEqual(self.push({"X-CSRF-Token":"wrong"}).status_code,403)
  self.assertNotIn("pushId",self.c.get("/api/version/latest").get_json())
  push=self.push(csrf);self.assertEqual(push.status_code,200);pid=push.get_json()["pushId"]
  self.assertEqual(self.c.get("/api/version/latest").get_json()["pushId"],pid)
  self.assertEqual(self.check().get_json()["pushId"],pid)
  status=self.c.get("/admin/api/releases").get_json();self.assertTrue(status["releaseCheck"]["valid"]);self.assertEqual(status["summary"]["received"],0);self.assertEqual(status["summary"]["online"],1)
  self.check(seen=pid);self.assertEqual(self.c.get("/admin/api/releases").get_json()["summary"]["received"],1)
  self.check(version="1.4.0.0",seen=pid);self.assertEqual(self.c.get("/admin/api/releases").get_json()["summary"]["upgraded"],1)
  with self.app.app_context():
   d=db.session.query(UpdateDevice).one();d.last_seen_at=utcnow()-timedelta(minutes=4);db.session.commit()
  self.assertFalse(self.c.get("/admin/api/releases").get_json()["devices"][0]["online"])
  self.assertIn("一键推送最新版本",self.c.get("/admin/").get_data(as_text=True))
  self.write_release("1.4.1")
  self.assertNotIn("pushId",self.c.get("/api/version/latest").get_json());self.assertIsNone(self.c.get("/admin/api/releases").get_json()["push"])
 def test_tampering_url_and_stale_view(self):
  csrf=self.login();p=self.root/"DeskNotes-1.4.0.zip";p.write_bytes(b"tampered")
  self.assertEqual(self.push(csrf).status_code,409)
  m=self.write_release("1.4.0");m["url"]="https://evil.example/DeskNotes-1.4.0.zip";(self.root/"latest.json").write_text(json.dumps(m));self.assertEqual(self.push(csrf).status_code,409)
  self.release=self.write_release("1.4.0");self.assertEqual(self.push(csrf,{"version":"1.3.2","sha256":"0"*64}).status_code,409)
 def test_auth_device_validation_user_isolation(self):
  self.assertEqual(self.c.post("/api/update/check",json={}).status_code,401)
  self.assertEqual(self.c.post("/api/update/check",json={},headers=self.auth).status_code,400)
  self.assertEqual(self.check(name="TEST\nSERVER").status_code,400);self.assertEqual(self.check().status_code,200)
  bob=self.c.post("/api/auth/register",json={"username":"bob","password":"test-password"}).get_json()["token"]
  r=self.c.post("/api/update/check",json={"deviceId":"0123456789abcdef","deviceName":"BOB","installedVersion":"1.3.2"},headers={"Authorization":"Bearer "+bob});self.assertEqual(r.status_code,200)
  with self.app.app_context():self.assertEqual(db.session.query(UpdateDevice).count(),2)
  self.assertEqual(self.c.get("/api/update/latest.json").status_code,400);self.assertEqual(self.c.get("/api/update/DeskNotes-1.4.0.zip").status_code,200)
 def test_upload_csrf_invalid_zip_and_no_auto_push(self):
  csrf=self.login();self.assertEqual(self.c.post("/admin/api/releases/upload").status_code,403)
  self.assertEqual(self.c.post("/admin/api/releases/upload",headers=csrf,data={"version":"1.4.1","notes":"x","file":(io.BytesIO(b"invalid"),"DeskNotes.zip")},content_type="multipart/form-data").status_code,400)
  self.assertEqual(self.c.get("/api/version/latest").get_json()["version"],"1.4.0");self.assertNotIn("pushId",self.c.get("/api/version/latest").get_json())
