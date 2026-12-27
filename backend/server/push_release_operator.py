"""Release push operator CLI for an explicitly authorized existing server operator."""
import argparse,json
from .app import app
from .updates import manifest,validate_release,release_lock,record_push
def main():
    p=argparse.ArgumentParser();p.add_argument("--version",required=True);p.add_argument("--sha256",required=True);p.add_argument("--confirm-push",action="store_true")
    args=p.parse_args()
    with app.app_context(),release_lock(app):
        m=manifest(app);check=validate_release(app,m)
        if not check["valid"] or args.version!=m["version"] or args.sha256.lower()!=m["sha256"].lower():raise SystemExit("Manifest/package checks failed or target changed")
        print(json.dumps(record_push(m) if args.confirm_push else {"version":m["version"],"sha256":m["sha256"],"valid":True,"dryRun":True}))
if __name__=="__main__":main()
