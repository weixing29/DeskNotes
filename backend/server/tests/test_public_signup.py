import unittest,tempfile
from datetime import datetime,timedelta,timezone
from pathlib import Path
from concurrent.futures import ThreadPoolExecutor
from server.app import create_app
from server.db import db
from server.models import User,Note,UpdateDevice
from werkzeug.security import generate_password_hash

class PublicSignupTests(unittest.TestCase):
 def setUp(self):
  self.tmp=tempfile.TemporaryDirectory();self.app=create_app({"TESTING":True,"SECRET_KEY":"synthetic-test-secret","SQLALCHEMY_DATABASE_URI":"sqlite:///"+str(Path(self.tmp.name)/"test.sqlite3"),"RELEASE_DIR":self.tmp.name,"ALLOW_REGISTRATION":True,"PUBLIC_MAX_ACCOUNTS":10,"PUBLIC_SIGNUP_PER_SOURCE_PER_HOUR":10,"PUBLIC_SIGNUP_GLOBAL_PER_HOUR":20,"PUBLIC_MAX_ACTIVE_NOTES":3,"PUBLIC_MAX_TOTAL_NOTES":5,"PUBLIC_MAX_STORAGE_BYTES":2048,"PUBLIC_MAX_DEVICES":2})
  self.c=self.app.test_client()
  with self.app.app_context():
   db.session.add(User(username="admin-demo",password_hash=generate_password_hash("synthetic-admin-password"),role="admin"))
   db.session.add(User(username="authorized-demo",password_hash=generate_password_hash("synthetic-user-password"),role="user"))
   db.session.commit()
  self.when=datetime.now(timezone.utc)-timedelta(seconds=10)
 def tearDown(self):
  with self.app.app_context():db.session.remove();db.engine.dispose()
  self.tmp.cleanup()
 def signup(self,name,ip="198.51.100.1",headers=None,client=None):
  return (client or self.c).post("/api/auth/register",json={"username":name,"password":"synthetic-user-password"},headers=headers or {},environ_base={"REMOTE_ADDR":ip})
 def auth(self,r):
  self.assertEqual(r.status_code,201);self.assertTrue(r.get_json()["user"]["publicSignup"]);return {"Authorization":"Bearer "+r.get_json()["token"]}
 def note(self,nid="same",body="synthetic note",delta=0,**kw):
  value={"id":nid,"text":body,"rtf":"","createdUtc":self.when.isoformat(),"modifiedUtc":(self.when+timedelta(seconds=delta)).isoformat()}
  value.update(kw);return value
 def push(self,auth,note,client=None):
  return (client or self.c).post("/api/sync/notes",json={"notes":[note]},headers=auth)
 def pull(self,auth):
  return self.c.get("/api/sync/notes",headers=auth).get_json()["notes"]
 def test_isolation_same_id_payload_userid_delete_devices_and_admin(self):
  ar=self.signup("alice-public");a=self.auth(ar);br=self.signup("bob-public");b=self.auth(br);bid=br.get_json()["user"]["id"]
  self.assertEqual(self.push(a,self.note(body="synthetic A body",title="private title A",rtf="private rtf A",userId=bid)).status_code,200)
  self.assertEqual(self.push(b,self.note(body="synthetic B body",title="private title B")).status_code,200)
  self.assertEqual(self.pull(a)[0]["text"],"synthetic A body");self.assertEqual(self.pull(b)[0]["text"],"synthetic B body")
  d=self.c.post("/api/sync/notes/same/delete",json={"modifiedUtc":(self.when+timedelta(seconds=1)).isoformat(),"userId":bid},headers=a);self.assertEqual(d.status_code,200)
  self.assertTrue(self.pull(a)[0]["deleted"]);self.assertFalse(self.pull(b)[0]["deleted"])
  for auth in (a,b):
   self.c.post("/api/update/check",json={"deviceId":"same-device-id","deviceName":"TEST-PC","installedVersion":"1.4.1"},headers=auth)
  with self.app.app_context():self.assertEqual(db.session.query(UpdateDevice).count(),2)
  self.assertEqual(self.c.get("/api/sync/notes").status_code,401);self.assertEqual(self.c.post("/api/sync/notes",json={"notes":[]}).status_code,401)
  self.assertEqual(self.c.post("/api/sync/notes/same/delete",json={}).status_code,401);self.assertEqual(self.c.post("/api/update/check",json={}).status_code,401)
  login=self.c.post("/admin/login",json={"username":"admin-demo","password":"synthetic-admin-password"});self.assertEqual(login.status_code,200)
  admin=self.c.get("/admin/api/notes?includeDeleted=true");self.assertEqual(admin.status_code,200)
  data=admin.get_json()["items"]
  self.assertEqual(len(data),2)
  for row in data:
   self.assertEqual(row["preview"],"公开注册用户：正文与标题不显示");self.assertIsNone(row["category"]);self.assertIsNone(row["source"]);self.assertNotIn("title",row);self.assertNotIn("text",row);self.assertNotIn("rtf",row)
 def test_quota_active_total_storage_and_authorized_exempt(self):
  self.app.config.update(PUBLIC_MAX_ACTIVE_NOTES=2,PUBLIC_MAX_TOTAL_NOTES=3,PUBLIC_MAX_STORAGE_BYTES=1024)
  a=self.auth(self.signup("quota-public"))
  self.assertEqual(self.push(a,self.note("one")).status_code,200);self.assertEqual(self.push(a,self.note("two")).status_code,200)
  self.assertEqual(self.push(a,self.note("three")).status_code,413)
  self.assertEqual(self.c.post("/api/sync/notes/one/delete",json={"modifiedUtc":(self.when+timedelta(seconds=1)).isoformat()},headers=a).status_code,200)
  self.assertEqual(self.push(a,self.note("three")).status_code,200)
  self.assertEqual(self.c.post("/api/sync/notes/two/delete",json={"modifiedUtc":(self.when+timedelta(seconds=1)).isoformat()},headers=a).status_code,200)
  self.assertEqual(self.push(a,self.note("four")).status_code,413)
  self.assertEqual(self.push(a,self.note("three","x"*2000,delta=2)).status_code,413)
  self.assertEqual(self.c.post("/api/sync/notes/three/delete",json={"modifiedUtc":(self.when+timedelta(seconds=3)).isoformat()},headers=a).status_code,200)
  self.assertEqual(len(self.pull(a)),3);self.assertTrue(all(n["deleted"] for n in self.pull(a)))
  r=self.c.post("/api/auth/login",json={"username":"authorized-demo","password":"synthetic-user-password"});self.assertEqual(r.status_code,200);self.assertFalse(r.get_json()["user"]["publicSignup"])
  private={"Authorization":"Bearer "+r.get_json()["token"]}
  self.assertEqual(self.push(private,self.note("large","x"*3000)).status_code,200)
  self.c.post("/admin/login",json={"username":"admin-demo","password":"synthetic-admin-password"})
  row=self.c.get("/admin/api/notes").get_json()["items"][0];self.assertFalse(row["publicSignup"]);self.assertTrue(row["preview"].startswith("xxx"))
 def test_rate_account_cap_trusted_proxy(self):
  self.app.config.update(PUBLIC_SIGNUP_PER_SOURCE_PER_HOUR=1,PUBLIC_MAX_ACCOUNTS=2,TRUST_LOCAL_PROXY=True)
  self.auth(self.signup("one-public",ip="127.0.0.1",headers={"X-Real-IP":"198.51.100.7"}))
  self.assertEqual(self.signup("duplicate-net",ip="127.0.0.1",headers={"X-Real-IP":"198.51.100.7"}).status_code,429)
  self.auth(self.signup("two-public",ip="127.0.0.1",headers={"X-Real-IP":"198.51.100.8"}))
  self.assertEqual(self.signup("cap-public",ip="127.0.0.1",headers={"X-Real-IP":"198.51.100.9"}).status_code,429)
  with self.app.app_context():self.assertEqual(db.session.query(User).filter_by(public_signup=True).count(),2)
 def test_device_limit_and_public_info(self):
  a=self.auth(self.signup("device-public"))
  self.app.config["PUBLIC_MAX_DEVICES"]=1
  self.c.post("/api/update/check",json={"deviceId":"device-id-one","deviceName":"TEST","installedVersion":"1.4.1"},headers=a)
  self.assertEqual(self.c.post("/api/update/check",json={"deviceId":"device-id-two","deviceName":"TEST","installedVersion":"1.4.1"},headers=a).status_code,429)
  p=self.c.get("/api/public/info").get_json();self.assertEqual(p["maxDevices"],1);self.assertFalse(p["endToEndEncrypted"])
 def test_concurrent_registration_and_note_quota(self):
  self.app.config["PUBLIC_MAX_ACCOUNTS"]=1
  def register(i):
   r=self.signup("race-user-"+str(i),ip="198.51.100."+str(i+1),client=self.app.test_client())
   return r.status_code,r.get_json()
  with ThreadPoolExecutor(2) as pool:results=list(pool.map(register,(0,1)))
  self.assertEqual(sorted(r[0] for r in results),[201,429])
  auth={"Authorization":"Bearer "+next(x[1]["token"] for x in results if x[0]==201)}
  self.app.config["PUBLIC_MAX_ACTIVE_NOTES"]=1
  def write(i):return self.push(auth,self.note("race-note-"+str(i)),client=self.app.test_client()).status_code
  with ThreadPoolExecutor(2) as pool:codes=list(pool.map(write,(0,1)))
  self.assertIn(200,codes);self.assertEqual(sum(n["deleted"] is False for n in self.pull(auth)),1)
