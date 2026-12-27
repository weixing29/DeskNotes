"""Read-only data source bridge; all content stays on the user's PC until DeskNotes sync."""
import argparse, hashlib, json, os, pathlib, re, sqlite3, time, uuid, zipfile
from collections import Counter
from datetime import datetime, timezone
U=pathlib.Path.home()
DATA=pathlib.Path(os.environ.get('DESKNOTES_DATA_DIR') or str(pathlib.Path(os.environ.get('LOCALAPPDATA', str(U/'AppData/Local')))/'DeskNotes'))
STICKY=pathlib.Path(os.environ.get('LOCALAPPDATA',str(U/'AppData/Local')))/'Packages/Microsoft.MicrosoftStickyNotes_8wekyb3d8bbwe/LocalState/plum.sqlite'
OBS=pathlib.Path(os.environ.get('APPDATA',str(U/'AppData/Roaming')))/'obsidian/obsidian.json'
def digest(s): return hashlib.sha256(s.encode('utf-8')).hexdigest()
def ms(t): return '/Date(%d)/'%int(t*1000)
def ticks(t): return (int(t)-621355968000000000)/10000000 if t else time.time()
def record(id,body,title,source,created,modified,color):
    return dict(id=id,text=body,rtf='',title=title,source=source,sourceHash=digest(body),categoryLocked=False,x=100,y=100,width=520,height=460,color=color,fontSize=11,createdUtc=ms(created),modifiedUtc=ms(modified),deleted=False)
def collect():
    notes=[]; original=[]
    if STICKY.exists():
        with sqlite3.connect(STICKY.as_uri()+'?mode=ro',uri=True,timeout=15) as c:
            c.execute('PRAGMA query_only=ON')
            rows=c.execute("SELECT Id,Text,Theme,CreatedAt,UpdatedAt FROM Note WHERE DeletedAt IS NULL OR DeletedAt=0").fetchall()
            for idx,(nid,raw,theme,created,updated) in enumerate(rows,1):
                body=re.sub(r'(?m)^\\id=[0-9a-fA-F-]{36}(?: )?', '',raw or '')
                notes.append(record('win-'+hashlib.sha256(nid.encode()).hexdigest()[:32],body,'Windows 便笺 %02d'%idx,'Windows便笺',ticks(created),ticks(updated),theme if theme in ('Green','Yellow','Blue','Pink','Purple','White') else 'Yellow'))
    if OBS.exists():
        cfg=json.loads(OBS.read_text(encoding='utf-8-sig'))
        for vid,entry in sorted(cfg.get('vaults',{}).items()):
            root=pathlib.Path(entry['path'])
            if not root.is_dir():continue
            for f in sorted(root.rglob('*.md')):
                rel=f.relative_to(root)
                if any(part.startswith('.') for part in rel.parts):continue
                if not f.is_file() or f.is_symlink():continue
                if not f.resolve().is_relative_to(root.resolve()):continue
                raw=f.read_bytes()
                body=raw.decode('utf-8-sig')
                stat=f.stat()
                key='obs-'+hashlib.sha256((vid+'|'+rel.as_posix()).encode()).hexdigest()[:32]
                notes.append(record(key,body,rel.as_posix(),'Obsidian',stat.st_ctime,stat.st_mtime,'Blue'))
                original.append((vid,rel,raw))
    return notes,original
def write_json_atomic(path,value):
    tmp=path.with_name(path.name+'.'+uuid.uuid4().hex+'.tmp')
    tmp.write_text(json.dumps(value,ensure_ascii=False,separators=(',',':')),encoding='utf-8')
    os.replace(tmp,path)
def main():
    ap=argparse.ArgumentParser();ap.add_argument('--initial',action='store_true');args=ap.parse_args()
    DATA.mkdir(parents=True,exist_ok=True)
    notes,original=collect()
    if not notes: raise SystemExit('No source notes found; no data changed.')
    batch={'schemaVersion':3,'notes':notes}
    if args.initial:
        stamp=datetime.now().strftime('%Y%m%d-%H%M%S')
        backup=DATA/'SourceBackups'/stamp;backup.mkdir(parents=True,exist_ok=False)
        if STICKY.exists():
            with sqlite3.connect(STICKY.as_uri()+'?mode=ro',uri=True,timeout=15) as c, sqlite3.connect(backup/'sticky-notes.sqlite') as dest:c.backup(dest)
        with zipfile.ZipFile(backup/'obsidian-markdown.zip','w',compression=zipfile.ZIP_DEFLATED) as z:
            for vid,rel,raw in original:z.writestr(vid+'/'+rel.as_posix(),raw)
        write_json_atomic(backup/'initial-import.json',batch)
        if (DATA/'notes.json').exists(): raise SystemExit('Local notes.json already exists, refusing to overwrite.')
        # migration inserts all notes once. Subsequent scans only update the inbox.
        for n in notes:n['modifiedUtc']=ms(time.time())
        write_json_atomic(DATA/'notes.json',batch)

        print('Backup:',backup)
    # compare by parsing hash data so repeated unchanged polls do not touch the inbox.
    inbox=DATA/'import-inbox.json'
    stable={'schemaVersion':3,'notes':notes}
    if not inbox.exists() or inbox.read_text(encoding='utf-8')!=json.dumps(stable,ensure_ascii=False,separators=(',',':')):
        write_json_atomic(inbox,stable)
    print('Count:',dict(Counter(n['source'] for n in notes)), 'total',len(notes),'unique_ids',len({n['id'] for n in notes}))
if __name__=='__main__':main()
