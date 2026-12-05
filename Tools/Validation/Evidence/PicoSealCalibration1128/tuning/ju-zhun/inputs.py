import hashlib,json,math,os,statistics
from pathlib import Path
import numpy as np
D=Path(__file__).resolve().parent; repo=D.parents[5]
stored=Path(os.environ['USERPROFILE'])/'AppData/LocalLow/DefaultCompany/NarutoVR/SealRecordings'
cache=repo/'Library/SealCalibration1128/Inputs'
digest=lambda b:hashlib.sha256(b).hexdigest()
def write(p,v):p.write_text(json.dumps(v,ensure_ascii=False,indent=2),encoding='utf8')
inputs=[]; meta={}
def add(i,stamp,label,alter=None):
    [source]=stored.glob('hands-'+stamp+'-*.jsonl')
    raw=source.read_bytes();dest=cache/source.name
    if not dest.exists():dest.write_bytes(raw)
    assert digest(dest.read_bytes())==digest(raw)
    inputs.append(dict(id=i,file=str(dest),label=label,alter=alter or ''))
    if source.name in meta:return
    rows=[json.loads(l) for l in raw.decode('utf-8-sig').splitlines()]
    def point(h,j):return np.array([h['joints'][j]['position'][c] for c in 'xyz'])
    quantities={};fresh=lambda h,t:h['connected'] and h['tracked'] and h['fresh'] and 0<=t-h['observedAt']<=.12
    for f in rows:
        if not all(fresh(f[k],f['time']) for k in ('left','right')):continue
        l,r=f['left'],f['right'];vals={'wristDistCm':100*np.linalg.norm(point(l,1)-point(r,1)),
        'leftMinusRightTrackingZCm':100*(point(l,1)[2]-point(r,1)[2]),'palmCentersCm':100*np.linalg.norm(point(l,0)-point(r,0))}
        for side,h in [('left',l),('right',r)]:
            v=point(h,10)-point(h,7);norm=np.linalg.norm(v)
            if norm: vals[side+'.indexUpComponent']=v[1]/norm
            palm=np.cross(point(h,7)-point(h,1),point(h,22)-point(h,1))*(1 if side=='left' else -1)
            if np.linalg.norm(palm): vals[side+'.wristIndexPinkyNormalZ']=palm[2]/np.linalg.norm(palm)
            vals[side+'.fourFingersTipToOppositePalmMedianCm']=100*np.median([np.linalg.norm(point(h,j)-point(r if side=='left' else l,0)) for j in (10,15,20,25)])
        for k,v in vals.items():quantities.setdefault(k,[]).append(float(v))
    m=dict(source=str(source),sha256=digest(raw),frames=len(rows),labels=sorted({f['label'] for f in rows}),spanSeconds=rows[-1]['time']-rows[0]['time'],runtime=sorted({f['source'] for f in rows}))
    for side in ('left','right'):
        hands=[r[side] for r in rows];m[side]={'fresh':sum(fresh(h,f['time']) for h,f in zip(hands,rows)),'highConfidence':sum(h['highConfidence'] for h in hands),'full26':sum(all(h['jointValid']) for h in hands), 'invalidByJoint':[sum(not h['jointValid'][i] for h in hands) for i in range(26)]}
    m['kinematicsP10MedianP90']={k:[round(float(n),4) for n in np.percentile(v,[10,50,90])] for k,v in quantities.items()}
    meta[source.name]=m
for i,s,k in [('ju-latest','20261128-153414','矩印'),('zhun-latest','20261128-153604','准印'),('ju-earlier','20261128-153116','矩印'),('no-track','20261128-153220','矩印'),('gui','20261128-091651','规印'),('heng','20261128-101012','衡印'),('historical-lv','20261029-111525','寅'),('historical-ju','20261029-111313','丑')]:add(i,s,k)
add('clasp-separated22cm','20261128-153414','矩印','separate')
add('zhun-reverse-tracking-z','20261128-153604','准印','reverse-z')
add('zhun-turn-up-down','20261128-153604','准印','pitch-180')
write(D/'inputs.json',dict(inputs=inputs));write(D/'inputs-evidence.json',meta)
