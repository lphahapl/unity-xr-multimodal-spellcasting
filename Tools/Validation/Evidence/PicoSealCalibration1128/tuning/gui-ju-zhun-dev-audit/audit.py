from pathlib import Path
import numpy as np,json,hashlib,re,sys,collections,csv
OUT=Path(__file__).parent; repo=next(x for x in OUT.parents if (x/'ProjectSettings/ProjectVersion.txt').is_file())
lib=repo/'Library/SealCalibration1128'; E=lib/'ThreeWearers/Evaluation'; decode=lambda p:json.loads(p.read_text(encoding='utf-8-sig'))
plan=decode(E/'initial-baseline.json')['trials']; labels=decode(E/'P01-P02-human-labels.json')['annotations']
allowed={'native-20261128-164535-f1f2c1f6','native-20261128-171217-4682fa7c','native-20261128-181050-18e464bc'}
assert all(t['id'].split('.')[0] in allowed and 1<=int(t['id'].split('.')[1])<=30 and t['split']=='development' for t in plan)
assert all(a['wearer'] in ('P01','P02') and a['round']<=2 and a['trial']<=30 for a in labels)
replay={j['trial']:j for line in (E/'initial-baseline.results.jsonl').read_text(encoding='utf8').splitlines() if (j:=json.loads(line))['variant']=='five-baseline'}
profdir=lib/'TuningProject/Assets'; targets=('规印','矩印','准印'); X=[]; y=[]; pair=[]; trials=[]; obs=[]; other=[]; encoded=[]; fids=None
for t in plan:
 f=Path(t['file']);assert f.parent.name==t['id'].split('.')[0] and f.parent.parent.name=='Five' and f.name.startswith('hands-')
 r=replay[t['id']]; assert r['expected']==t['expected']
 start=len(X)
 with f.with_suffix('.features.jsonl').open(encoding='utf-8-sig') as ff,f.open(encoding='utf-8-sig')as rr:
  for fl,rl in zip(ff,rr,strict=True):
   a=json.loads(fl); stamp=a['time']
   if not(t['start']<=stamp<t['end']):continue
   b=json.loads(rl); assert b['time']==stamp; l,h=b['left'],b['right']
   if fids is None:fids=[k['id']for k in a['features']]
   assert fids==[k['id']for k in a['features']]
   X.append([k['value'] if k['valid'] and k['highConfidence'] else float('nan') for k in a['features']]); y.append(stamp)
   ok=all(o['connected']and o['tracked']and o['fresh']and 0<=stamp-o['observedAt']<=.12 for o in (l,h))and abs(l['observedAt']-h['observedAt'])<=.06
   pair.append(ok); obs.append((l['observedAt'],h['observedAt'],l['version'],h['version']))
   # Distinctive thumb/index quadrilateral in world space, independent of feature thresholds.
   aux=[]
   for h in (l,h):
    p=lambda i:np.array(list(h['joints'][i]['position'].values()))
    aux.extend([np.linalg.norm(p(10)-p(5)),np.linalg.norm(p(7)-p(22))] if ok and all(h['jointValid'][i]for i in (5,7,10,22))else [np.nan]*2)
   other.append(aux)
 end=len(X);trials.append((start,end,t))
X=np.array(X,dtype=np.float64);y=np.array(y); pair=np.array(pair);obs=np.array(obs);other=np.array(other)
np.savez_compressed(OUT/'dev-matrices.npz',X=X,y=y,pair=pair,obs=obs,other=other,fids=fids,interval=np.array([(a,b)for a,b,t in trials]))
