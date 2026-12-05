from pathlib import Path
import json, os,hashlib
root=Path(__file__).resolve().parent
cap=Path(os.environ['USERPROFILE'])/'AppData/LocalLow/DefaultCompany/NarutoVR/SealRecordings'
def source(stamp):
    [p]=cap.glob(f'hands-{stamp}-*.jsonl');return str(p)
lv=source("20261029-111525"); gui=source("20261128-091651"); heng=source("20261128-101012");ju=source("20261029-111313");broad=source("20261029-110658")
trials=[]
def add(i,split,path,expected,**extra):
    trials.append(dict(id=i,split=split,file=path,expected=expected,**extra))
for i,p,key in [('lv',lv,'律印'),('gui',gui,'规印'),('heng',heng,'衡印')]:
    add(i,'reference-seen',p,key)
add('ju','historical-contrast',ju,'矩印')
add('old-gui','historical-contrast',broad,'none')
for stamp in ('20261029-035523','20261029-035858','20261029-104916','20261029-105107','20261029-105235','20261029-105330','20261029-105427','20261122-171949','20261127-112457'):
    add('unlabelled-'+stamp,'unlabelled-survey',source(stamp),'unknown')
add('no-tracking','historical-contrast',source('20261122-171807'),'none')
for i,p,expected,mods in [('lv',lv,'律印',['right-offset-18','right-ring-tip']),('gui',gui,'规印',['right-offset-18','left-thumb-tip']),('heng',heng,'衡印',['left-thumb-tip','no-right'])]:
    for m in mods: add(i+'-'+m,'artificial-stress',p,expected,modification=m)
for m in ['pinky-spread','left-pinky-tip','right-offset-65','no-right']:
    add('gui-reject-'+m,'artificial-negative',gui,'none',modification=m)
repeated=Path('D:/Temp/QuestPicoHands1127/masked-replay/historical-lv-repeated-observation.jsonl')
add('heng-left-index-tip','artificial-stress',heng,'衡印',modification='left-index-tip')
add('heng-left-index-root','artificial-negative',heng,'none',modification='left-index-root')
add('heng-left-pinky-missing','artificial-stress',heng,'衡印',modification='left-pinky-tip')
add('stale-lv','artificial-negative',str(repeated),'none')
add('gui-voice-only','recipe-test',gui,'规印',voice='飞炎术')
add('correct-order-expired','recipe-test',lv,'律印>规印',voice='飞炎术',following=gui)
add('correct-order-in-window','recipe-test',str(repeated.with_name('historical-lv-baseline.jsonl')),'律印>规印',voice='飞炎术',following=gui)
add('wrong-order','recipe-test',gui,'规印>律印',voice='飞炎术',following=lv)
add('fireball','recipe-test',lv,'律印',voice='火球术')
add('dragon-no-mouth','recipe-test',lv,'律印',voice='龙火之术')
add('dragon-mouth-gate-injected','recipe-test',lv,'律印',voice='龙火之术',mouth=True)
p={'variants':['baseline','shape-weight','metric-tolerance','wrist-and-tip','heng-hold110','heng-entry78','heng-shape'],'trials':trials}
cache=root.parents[4]/'Library/SealCalibration1128/Inputs'
cache.mkdir(parents=True,exist_ok=True)
import shutil
for t in trials:
    for k in ('file','following'):
        if k not in t:continue
        old=Path(t[k]);target=cache/old.name
        shutil.copyfile(old,target); t[k]=str(target)
(root/'offline.json').write_text(json.dumps(p,ensure_ascii=False,indent=2),encoding='utf8')
out=[]
for path in sorted({t[k] for t in trials for k in ('file','following') if k in t}):
    f=Path(path); raw=f.read_bytes(); data=[json.loads(l) for l in raw.decode('utf-8-sig').splitlines()]
    out.append({'file':str(f),'sha256':hashlib.sha256(raw).hexdigest(),'frames':len(data),'rawLabels':sorted({r['label'] for r in data}),'source':sorted({r.get('source','') for r in data}),'span_s':data[-1]['time']-data[0]['time']})
(root/'data-provenance.json').write_text(json.dumps(out,ensure_ascii=False,indent=2),encoding='utf8')
