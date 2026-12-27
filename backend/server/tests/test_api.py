import json
import tempfile
import unittest
from pathlib import Path

from server.app import create_app
from server.db import db


class ApiTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.app = create_app({
            "TESTING": True,
            "ALLOW_REGISTRATION": True,
            "SQLALCHEMY_DATABASE_URI": "sqlite:///:memory:",
            "RELEASE_DIR": self.temp.name,
        })
        self.client = self.app.test_client()

    def tearDown(self):
        with self.app.app_context():
            db.session.remove()
            db.engine.dispose()
        self.temp.cleanup()

    def register(self, username="alice", password="password123"):
        response = self.client.post("/api/auth/register", json={"username": username, "password": password})
        self.assertEqual(response.status_code, 201, response.get_data(as_text=True))
        return response.get_json()

    def auth(self, token):
        return {"Authorization": "Bearer " + token}

    def test_registration_requires_explicit_opt_in(self):
        from server.models import User
        self.app.config["ALLOW_REGISTRATION"]=False
        response=self.client.post("/api/auth/register",json={"username":"shouldnotexist","password":"synthetic-password"})
        self.assertEqual(response.status_code,403)
        with self.app.app_context():
            self.assertEqual(db.session.query(User).count(),0)
        self.app.config["ALLOW_REGISTRATION"]=True
        self.assertIn("token",self.register())

    def test_health(self):
        response = self.client.get("/api/health")
        self.assertEqual(response.status_code, 200)
        self.assertEqual(response.get_json()["status"], "ok")

    def test_register_login_me(self):
        registered = self.register()
        self.assertEqual(registered["user"]["username"], "alice")
        me = self.client.get("/api/auth/me", headers=self.auth(registered["token"]))
        self.assertEqual(me.status_code, 200)
        self.assertEqual(me.get_json()["user"]["username"], "alice")

        duplicate = self.client.post("/api/auth/register", json={"username": "alice", "password": "password123"})
        self.assertEqual(duplicate.status_code, 409)

        login = self.client.post("/api/auth/login", json={"username": "alice", "password": "password123"})
        self.assertEqual(login.status_code, 200)
        self.assertIn("token", login.get_json())

        bad_login = self.client.post("/api/auth/login", json={"username": "alice", "password": "wrong-password"})
        self.assertEqual(bad_login.status_code, 401)

    def test_note_sync_and_tombstone(self):
        token = self.register()["token"]
        note = {
            "id": "note-1",
            "text": "hello",
            "rtf": "{\\rtf1\\ansi hello}",
            "x": 10,
            "y": 20,
            "width": 360,
            "height": 330,
            "color": "Yellow",
            "fontSize": 11,
            "createdUtc": "2026-12-15T01:00:00Z",
            "modifiedUtc": "2026-12-15T01:00:01Z",
            "deleted": False,
        }
        pushed = self.client.post("/api/sync/notes", headers=self.auth(token), json={"notes": [note]})
        self.assertEqual(pushed.status_code, 200, pushed.get_data(as_text=True))
        self.assertTrue(pushed.get_json()["results"][0]["changed"])

        pulled = self.client.get("/api/sync/notes", headers=self.auth(token))
        self.assertEqual(pulled.status_code, 200)
        self.assertEqual(pulled.get_json()["notes"][0]["rtf"], note["rtf"])

        older = dict(note)
        older["text"] = "older"
        older["modifiedUtc"] = "2026-12-15T00:59:00Z"
        ignored = self.client.post("/api/sync/notes", headers=self.auth(token), json={"notes": [older]})
        self.assertFalse(ignored.get_json()["results"][0]["changed"])

        deleted = self.client.post(
            "/api/sync/notes/note-1/delete",
            headers=self.auth(token),
            json={"modifiedUtc": "2026-12-15T01:00:02Z"},
        )
        self.assertEqual(deleted.status_code, 200)
        self.assertTrue(deleted.get_json()["note"]["deleted"])

        pulled_after = self.client.get("/api/sync/notes", headers=self.auth(token))
        self.assertTrue(pulled_after.get_json()["notes"][0]["deleted"])

    def test_version_manifest(self):
        Path(self.temp.name, "latest.json").write_text(json.dumps({
            "version": "1.1.0",
            "url": "https://example.com/DeskNotes-1.1.0.zip",
            "sha256": "abc",
            "notes": "test",
        }), encoding="utf-8")
        response = self.client.get("/api/version/latest")
        self.assertEqual(response.status_code, 200)
        self.assertEqual(response.get_json()["version"], "1.1.0")


if __name__ == "__main__":
    unittest.main()
