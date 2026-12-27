import unittest, tempfile
from datetime import datetime, timedelta, timezone
from server.app import create_app
from server.db import db
from server.sync import parse_datetime

class MetadataTests(unittest.TestCase):
    def setUp(self):
        self.tmp=tempfile.TemporaryDirectory()
        self.app=create_app({"TESTING":True,"ALLOW_REGISTRATION":True,"SQLALCHEMY_DATABASE_URI":"sqlite:///:memory:","RELEASE_DIR":self.tmp.name})
        self.client=self.app.test_client()
        self.a=self.client.post("/api/auth/register",json={"username":"alice","password":"password123"}).get_json()["token"]
        self.b=self.client.post("/api/auth/register",json={"username":"bob","password":"password123"}).get_json()["token"]
        self.now=datetime.now(timezone.utc)-timedelta(days=1)
    def tearDown(self):
        with self.app.app_context(): db.session.remove(); db.engine.dispose()
        self.tmp.cleanup()
    def auth(self,token=None): return {"Authorization":"Bearer "+(token or self.a)}
    def note(self,delta=0,**kw):
        obj={"id":"id1","text":"OPV薄膜","rtf":"","modifiedUtc":(self.now+timedelta(seconds=delta)).isoformat(),"createdUtc":self.now.isoformat()}
        obj.update(kw); return obj
    def push(self,obj,token=None):
        res=self.client.post("/api/sync/notes",json={"notes":[obj]},headers=self.auth(token))
        self.assertEqual(res.status_code,200)
        return res.get_json()["results"][0]
    def test_timezones(self):
        self.assertEqual(parse_datetime("2025-01-01T08:00:00+08:00"),datetime(2025,1,1))
        self.assertEqual(parse_datetime("2025-01-01T00:00:00Z"),datetime(2025,1,1))
    def test_metadata_old_client_and_lock(self):
        n=self.push(self.note(title="材料",source="Obsidian",sourceHash="a"*64))["note"]
        self.assertEqual(n["category"],"OPV光伏与新能源")
        self.assertEqual(n["sourceHash"],"a"*64)
        n=self.push(self.note(1,text="密码：测试示例"))["note"]
        self.assertEqual(n["category"],"账户与安全")
        self.assertEqual(n["source"],"Obsidian")
        n=self.push(self.note(2,category="项目与待办",categoryLocked=True))["note"]
        self.assertTrue(n["categoryLocked"])
        n=self.push(self.note(3,text="阿里云服务器"))["note"]
        self.assertEqual(n["category"],"项目与待办")
        self.assertTrue(n["categoryLocked"])
        n=self.push(self.note(4,text="阿里云服务器",categoryLocked=False))["note"]
        self.assertEqual(n["category"],"开发与服务器")
    def test_original_category(self):
        from server.classification import classify
        self.assertEqual(classify("","---\ncategory: 联系地址\n---\n地址","Obsidian"),"联系地址")
        self.assertEqual(classify("","---\ncategory: 工作业务\n---\n计划","Obsidian"),"工作业务")
        self.assertEqual(classify("OPV","---\ncategory: 工作业务\n---\n计划","Obsidian"),"OPV光伏与新能源")
        self.assertEqual(classify("","---\ncategory: 日常杂记\n---\n普通","Obsidian"),"个人与生活")
        self.assertEqual(classify("","---\ncategory: 家庭亲友\nsensitive: true\n---\n普通","Obsidian"),"账户与安全")
        self.assertEqual(classify("","---\ncategory: 家庭亲友\n---\npassword test","Obsidian"),"账户与安全")
    def test_sensitive_opaque_financial_and_locked(self):
        from server.classification import classify,is_sensitive
        test_value="Demo"+"A1"*12
        self.assertTrue(is_sensitive(test_value,""))
        self.assertTrue(is_sensitive("","label: "+test_value+" some description"))
        self.assertTrue(is_sensitive("银行开户","示例"))
        self.assertTrue(is_sensitive("","文字 sk-"+"xY7"*6+" 更多文字"))
        self.assertTrue(is_sensitive("","ghp_"+"a1"*12+" 示例"))
        self.assertFalse(is_sensitive("# "+test_value,""))
        self.assertFalse(is_sensitive("","https://example.com/"+test_value))
        self.assertFalse(is_sensitive("A"*24,""))
        self.assertFalse(is_sensitive("1"*24,""))
        self.assertEqual(classify("","---\ncategory: 家庭亲友\nsensitive: 'yes'\n---\n普通","Obsidian"),"账户与安全")
        self.assertEqual(classify("","---\ncategory: 家庭亲友\n---\ncategory: 工作业务","Obsidian"),"家庭亲友")
        n=self.push(self.note(title="银行账号",category="财务与经营",categoryLocked=True))["note"]
        self.assertEqual(n["category"],"财务与经营")
        self.assertTrue(n["categoryLocked"])
    def test_equal_timestamp_and_tombstone(self):
        self.assertTrue(self.push(self.note())["changed"])
        self.assertFalse(self.push(self.note(text="conflicting"))["changed"])
        self.assertFalse(self.push(self.note(-1,text="stale"))["changed"])
        self.assertTrue(self.push(self.note(deleted=True))["note"]["deleted"])
        self.assertFalse(self.push(self.note(1,text="old device"))["changed"])
        self.assertTrue(self.push(self.note(1))["note"]["deleted"])
    def test_account_isolation_and_old_timestamp_incremental(self):
        since=self.client.get("/api/sync/notes",headers=self.auth()).get_json()["serverTime"]
        self.push(self.note())
        p=self.client.get("/api/sync/notes",headers=self.auth(),query_string={"since":since}).get_json()
        self.assertEqual(len(p["notes"]),1)
        self.assertIn("serverUpdatedUtc",p["notes"][0])
        self.assertEqual(len(self.client.get("/api/sync/notes",headers=self.auth(self.b)).get_json()["notes"]),0)
        self.assertEqual(self.client.get("/api/sync/notes").status_code,401)
    def test_repeated_old_push(self):
        self.push(self.note())
        self.assertFalse(self.push(self.note(3600))["changed"])

if __name__=="__main__": unittest.main()
