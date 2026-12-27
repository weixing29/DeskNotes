"""Create an administrator with an operator-supplied secret; no default passwords."""
import argparse,getpass,os
from werkzeug.security import generate_password_hash
from server.app import app
from server.db import db
from server.models import User
from server.security import normalize_username,validate_password

def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--username",default=os.environ.get("DESKNOTES_ADMIN_USERNAME","admin"))
    parser.add_argument("--reset-password",action="store_true",help="Explicitly change an existing administrator password.")
    parser.add_argument("--promote",action="store_true",help="Explicitly promote an existing ordinary user.")
    args=parser.parse_args()
    username=normalize_username(args.username)
    supplied=os.environ.get("DESKNOTES_ADMIN_PASSWORD")
    password=supplied or getpass.getpass("Administrator password: ")
    if not supplied and password!=getpass.getpass("Confirm password: "):
        raise SystemExit("Passwords do not match.")
    validate_password(password)
    if len(password)<12:
        raise SystemExit("Use at least 12 characters for an administrator password.")
    with app.app_context():
        user=db.session.query(User).filter_by(username=username).one_or_none()
        if user is not None:
            if user.role=="admin" and not args.reset_password:
                raise SystemExit("Administrator already exists; use --reset-password explicitly.")
            if user.role!="admin" and not args.promote:
                raise SystemExit("User already exists; use --promote explicitly.")
        else:
            user=User(username=username)
            db.session.add(user)
        user.password_hash=generate_password_hash(password)
        user.role="admin"
        user.is_active=True
        db.session.commit()
    print("Administrator ready.")
if __name__=="__main__":main()
