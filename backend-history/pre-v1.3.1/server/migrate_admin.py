from sqlalchemy import inspect, text

from server.app import app
from server.db import db


def main():
    with app.app_context():
        columns = {column["name"] for column in inspect(db.engine).get_columns("users")}
        if "role" not in columns:
            db.session.execute(text(
                "ALTER TABLE users ADD COLUMN role VARCHAR(16) NOT NULL DEFAULT 'user'"
            ))
        if "is_active" not in columns:
            db.session.execute(text(
                "ALTER TABLE users ADD COLUMN is_active BOOLEAN NOT NULL DEFAULT TRUE"
            ))
        db.session.commit()
    print("ADMIN_MIGRATION_OK")


if __name__ == "__main__":
    main()
