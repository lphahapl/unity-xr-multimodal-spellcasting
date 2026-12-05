"""Prepare and verify a scoped Unity YAML merge. Publication is a separate, hash-guarded step."""
from pathlib import Path
import hashlib,re,json,sys,os
from datetime import datetime
D=Path(__file__).resolve().parent
T=D.parent;REPO=D.parents[5]
NAMES=('矩印','准印'); folder=REPO/'Assets/ScriptableObjects/手印识别配置'
frozen=json.loads((T/'frozen-profiles/identity.json').read_text('utf8'))['profiles']
sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
def section(text,k):
    return re.search(r'^  '+k+r':[^\n]*(?:\n(?!  [A-Za-z_]\w*:)[^\n]+)*',text,re.MULTILINE)
def merge(base,edited):
    for field in ('calibrated','rules','pico'):
        new=section(edited,field);old=section(base,field)
        assert new,field
        base=base[:old.start()]+new[0]+base[old.end():] if old else base.rstrip()+'\n'+new[0]+'\n'
    return base
def check():
    rows=[json.loads(s) for s in (D/'verified-replay.jsonl').read_text('utf-8-sig').splitlines()]
    assert (D/'cal-replay.jsonl').read_bytes()==(D/'verified-replay.jsonl').read_bytes()
    def find(key,pico=True,mode='calibrated'):
        return next(r for r in rows if (r['mode'],r['input'],r['pico'])==(mode,key,pico))
    for pico in [False,True]:
        for case in ['ju-latest','zhun-latest','ju-yaw90','ju-yaw-130','zhun-yaw90','zhun-yaw-130']:
            r=find(case,pico);ju=case.startswith('ju');assert r['transitions']==[NAMES[0 if ju else 1]] and r['atMs'][0]<160 and r['ambiguous']==0 and r['juPass' if ju else 'zhunPass']==r['frames'],r
        for case in ['no-track','ju-lose-one','ju-separate7','ju-separate12','ju-walk-fist','clasp-separated22cm','ju-parallel','zhun-parallel','zhun-neutral-palms','zhun-lose-one','zhun-reverse-tracking-z','zhun-reverse-z-yaw']:
            r=find(case,pico);assert r['juPass']==r['zhunPass']==0 and not r['transitions'],r
        for case,seal in [('gui','规印'),('heng','衡印'),('historical-lv','律印')]:
            a=find(case,pico);b=find(case,pico,'old')
            assert a['transitions']==b['transitions']==[seal] and a['atMs']==b['atMs'] and a['juPass']==a['zhunPass']==0
    for case,i in [('ju-lose-pinky',0),('zhun-lose-pinky',1)]:
        r=find(case);assert r['transitions']==[NAMES[i]] and r['atMs']==find(case.split('-')[0]+'-latest')['atMs']
    return rows
def main():
    mode=sys.argv[1]
    dest=REPO/'Library/SealCalibration1128/TuningProject/Assets/MergedCalibration'
    if mode=='restore':
        receipt=json.loads((D/'publication.json').read_text('utf8'))
        dest.mkdir(parents=True,exist_ok=True)
        for name in NAMES:
            src=D/(name+'-已标定候选.asset');assert sha(src)==receipt['profiles'][name]['after']
            (dest/(name+'.asset')).write_bytes(src.read_bytes())
        return
    selected={}; all_before={n:sha(folder/(n+'.asset')) for n in frozen}
    for name in NAMES:
        official=folder/(name+'.asset');base=T/'frozen-profiles/current'/(name+'.asset.txt');source=D/(name+'-隔离标定.asset')
        assert sha(official)==sha(base)==frozen[name]['current'],f'Official or prior baseline drifted: {name}'
        meta=official.with_suffix('.asset.meta');assert frozen[name]['guid'] in meta.read_text()
        body=merge(base.read_text(encoding='utf-8-sig'),source.read_text(encoding='utf-8-sig'))
        encoded=body.replace('\n','\r\n').encode('utf8') if b'\r\n' in base.read_bytes() else body.encode('utf8')
        final=D/(name+'-已标定候选.asset')
        if mode=='prepare':
            final.write_bytes(encoded);dest.mkdir(parents=True,exist_ok=True);(dest/(name+'.asset')).write_bytes(encoded)
        else:
            assert final.read_bytes()==encoded==(dest/(name+'.asset')).read_bytes()
        selected[name]={'before':sha(official),'after':sha(final),'meta':sha(meta),'guid':frozen[name]['guid']}
    if mode=='prepare':return
    assert mode=='publish'
    rows=check()
    for name in NAMES:
        official=folder/(name+'.asset');assert sha(official)==selected[name]['before']
        tmp=official.with_name(official.name+'.calibrating~')
        with tmp.open('xb') as f:f.write((D/(name+'-已标定候选.asset')).read_bytes())
        if sha(official)!=selected[name]['before']:tmp.unlink();raise ValueError('Concurrent edit')
        os.replace(tmp,official)
        assert sha(official)==selected[name]['after'] and sha(official.with_suffix('.asset.meta'))==selected[name]['meta']
    assert all(sha(folder/(n+'.asset'))==all_before[n] for n in frozen if n not in NAMES)
    receipt={'time':datetime.now().astimezone().isoformat(),'profiles':selected,'unchanged':{n:v for n,v in all_before.items() if n not in NAMES},'verifiedRows':len(rows),'replaySha256':sha(D/'verified-replay.jsonl')}
    (D/'publication.json').write_text(json.dumps(receipt,ensure_ascii=False,indent=2),encoding='utf8');print(json.dumps(receipt,ensure_ascii=False))
if __name__=='__main__':main()
