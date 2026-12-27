"""Authorized self-host operator: provision or reset an ordinary sync account."""
import argparse,getpass,os
from werkzeug.security import generate_password_hash
from server.app import app
from server.db import db
from server.models import User
from server.security import normalize_username,validate_password
def main():
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument("--username",required=True)
    p.add_argument("--reset-password",action="store_true")
    args=p.parse_args()
    username=normalize_username(args.username)
    supplied=os.environ.get("DESKNOTES_USER_PASSWORD")
    password=supplied or getpass.getpass("Sync password: ")
    if not supplied and password!=getpass.getpass("Confirm password: "):raise SystemExit("Passwords do not match.")
    validate_password(password)
    with app.app_context():
        user=db.session.query(User).filter_by(username=username).one_or_none()
        if user:
            if user.role!="user":raise SystemExit("This tool cannot change an administrator.")
            if not args.reset_password:raise SystemExit("Account exists; specify --reset-password explicitly.")
        else:
            user=User(username=username,role="user",is_active=True)
            db.session.add(user)
        user.password_hash=generate_password_hash(password)
        db.session.commit()
    print("Sync account ready.")
if __name__=="__main__":main()
