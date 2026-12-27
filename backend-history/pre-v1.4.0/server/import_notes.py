"""One-time owner-directed server import; reads JSON from a secure local file or stdin, never prints notes."""
import argparse, json, sys
from collections import Counter
from .app import app
from .db import db
from .models import User, Note
from .sync import upsert_note
def main():
    parser=argparse.ArgumentParser()
    parser.add_argument("--username",required=True)
    parser.add_argument("--expected-user-id",type=int,required=True)
    parser.add_argument("--file",default="-")
    parser.add_argument("--dry-run",action="store_true")
    args=parser.parse_args()
    data=json.loads(sys.stdin.buffer.read()) if args.file=="-" else json.loads(open(args.file,encoding="utf-8-sig").read())
    batch=data.get("notes") if isinstance(data,dict) else data
    if not isinstance(batch,list) or len(batch)>10000: raise SystemExit("Invalid import batch")
    ids=[n.get("id") if isinstance(n,dict) else None for n in batch]
    if None in ids or len(ids)!=len(set(ids)): raise SystemExit("Missing or duplicate note IDs")
    with app.app_context():
        user=db.session.query(User).filter_by(username=args.username,id=args.expected_user_id,role="user",is_active=True).one_or_none()
        if user is None: raise SystemExit("Explicit target account mismatch")
        changed=0
        categories=Counter()
        try:
            for payload in batch:
                note,was_changed=upsert_note(user,payload)
                changed+=int(was_changed)
                categories[note.category]+=1
            if args.dry_run:
                db.session.rollback()
            else:
                db.session.commit()
        except Exception:
            db.session.rollback()
            raise SystemExit("Import aborted; no changes committed. Check payload schema.")
        active=db.session.query(Note).filter_by(user_id=user.id,deleted=False).count()
        print(json.dumps({"input":len(batch),"changed":changed,"unchanged":len(batch)-changed,"active":active,"categories":dict(categories),"dryRun":args.dry_run},ensure_ascii=False))
if __name__=="__main__": main()
