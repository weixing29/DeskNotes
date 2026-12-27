"""Additive schema migration, with a genuinely read-only default plan."""
import argparse,json
from sqlalchemy import create_engine,inspect,text
from server.config import Config
from server.models import Base
COLUMNS={
 "users":{"role":"VARCHAR(16) NOT NULL DEFAULT 'user'","is_active":"BOOLEAN NOT NULL DEFAULT TRUE","public_signup":"BOOLEAN NOT NULL DEFAULT FALSE"},
 "notes":{"title":"VARCHAR(512) NOT NULL DEFAULT ''","source":"VARCHAR(128) NOT NULL DEFAULT 'DeskNotes'",
          "category":"VARCHAR(64) NOT NULL DEFAULT '待分类'","category_locked":"BOOLEAN NOT NULL DEFAULT FALSE",
          "source_hash":"VARCHAR(64) NOT NULL DEFAULT ''"}
}
def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--apply",action="store_true",help="Actually add missing tables, columns and indexes.")
    parser.add_argument("--backup-confirmed",action="store_true",help="Confirm a tested backup exists and writers are quiesced.")
    args=parser.parse_args()
    if args.apply and not args.backup_confirmed:raise SystemExit("--apply requires --backup-confirmed")
    engine=create_engine(Config.SQLALCHEMY_DATABASE_URI)
    insp=inspect(engine);tables=set(insp.get_table_names());plan=[]
    for table,columns in COLUMNS.items():
        if table not in tables:continue
        existing={c["name"] for c in insp.get_columns(table)}
        for name,definition in columns.items():
            if name not in existing:plan.append(f"ALTER TABLE {table} ADD COLUMN {name} {definition}")
    if "users" in tables and "ix_users_public_signup" not in {i["name"] for i in insp.get_indexes("users")}:
        plan.append("CREATE INDEX ix_users_public_signup ON users (public_signup)")
    if "notes" in tables and "updated_at" in {c["name"] for c in insp.get_columns("notes")}:
        if "ix_notes_user_updated" not in {i["name"] for i in insp.get_indexes("notes")}:
            plan.append("CREATE INDEX ix_notes_user_updated ON notes (user_id, updated_at)")
    missing=sorted(set(Base.metadata.tables)-tables)
    print(json.dumps({"apply":args.apply,"additiveStatements":len(plan),"plan":plan,"missingTables":missing},ensure_ascii=False))
    if args.apply:
        with engine.begin() as conn:
            before=conn.execute(text("SELECT COUNT(*) FROM notes")).scalar() if "notes" in tables else 0
            for command in plan:conn.execute(text(command))
        Base.metadata.create_all(engine)
        with engine.connect() as conn:after=conn.execute(text("SELECT COUNT(*) FROM notes")).scalar()
        if before!=after:raise SystemExit("Record count changed unexpectedly. Check backup.")
        print(json.dumps({"migration":"ok","noteCount":after,"timestampsRewritten":False}))
    engine.dispose()
if __name__=="__main__":main()
