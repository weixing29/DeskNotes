import io
import zipfile
import json
import tempfile
import unittest
from pathlib import Path

from werkzeug.security import generate_password_hash

from server.app import create_app
from server.db import db
from server.models import User


class AdminTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.app = create_app({
            "TESTING": True,
            "SECRET_KEY": "test-secret",
            "SQLALCHEMY_DATABASE_URI": "sqlite:///:memory:",
            "RELEASE_DIR": self.temp.name,
            "PUBLIC_BASE_URL": "https://example.com/desknotes-api/",
        })
        self.client = self.app.test_client()
        with self.app.app_context():
            admin = User(username="admin", password_hash=generate_password_hash("admin-password"), role="admin")
            user = User(username="alice", password_hash=generate_password_hash("user-password"), role="user")
            db.session.add_all([admin, user])
            db.session.commit()
            self.admin_id = admin.id
            self.user_id = user.id

    def tearDown(self):
        with self.app.app_context():
            db.session.remove()
            db.engine.dispose()
        self.temp.cleanup()

    def login(self, username="admin", password="admin-password"):
        return self.client.post("/admin/login", json={"username": username, "password": password})

    def test_login_page_and_admin_login(self):
        self.assertEqual(self.client.get("/admin/").status_code, 200)
        self.assertEqual(self.login("admin", "wrong").status_code, 401)
        self.assertEqual(self.login().status_code, 200)
        self.assertEqual(self.client.get("/admin/api/me").status_code, 200)
        self.assertEqual(self.client.get("/admin/api/overview").status_code, 200)

    def test_redirect_and_sensitive_preview_mask(self):
        from server.models import Note
        response=self.client.get("/admin")
        self.assertEqual(response.status_code,308)
        self.assertEqual(response.headers["Location"],"https://example.com/desknotes-api/admin/")
        with self.app.app_context():
            db.session.add(Note(user_id=self.user_id,note_id="sensitive-demo",title="银行账户",text="synthetic private sample",rtf="",category="财务与经营",category_locked=True))
            db.session.commit()
        self.login()
        row=self.client.get("/admin/api/notes").get_json()["items"][0]
        self.assertEqual(row["preview"],"私密笔记（内容隐藏）")
        self.assertEqual(row["category"],"财务与经营")
    def test_non_admin_cannot_access_admin_api(self):
        self.login("alice", "user-password")
        self.assertEqual(self.client.get("/admin/api/overview").status_code, 401)

    def test_user_management(self):
        self.login()
        response = self.client.post(f"/admin/api/users/{self.user_id}/status", json={"active": False})
        self.assertEqual(response.status_code, 200)
        self.assertFalse(response.get_json()["user"]["isActive"])
        response = self.client.delete(f"/admin/api/users/{self.user_id}")
        self.assertEqual(response.status_code, 200)

    def test_release_upload(self):
        login=self.login().get_json()
        package=io.BytesIO()
        with zipfile.ZipFile(package,"w") as z:z.writestr("DeskNotes.exe",b"synthetic-test")
        package.seek(0)
        response = self.client.post("/admin/api/releases/upload", headers={"X-CSRF-Token":login["csrfToken"]}, data={
            "version": "1.2.3",
            "notes": "test release",
            "file": (package, "DeskNotes-1.2.3.zip"),
        }, content_type="multipart/form-data")
        self.assertEqual(response.status_code, 200, response.get_data(as_text=True))
        manifest = response.get_json()["release"]
        self.assertEqual(manifest["version"], "1.2.3")
        self.assertTrue(manifest["url"].endswith("DeskNotes-1.2.3.zip"))
        self.assertEqual(len(manifest["sha256"]), 64)


if __name__ == "__main__":
    unittest.main()
