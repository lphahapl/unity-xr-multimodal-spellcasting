import contextlib,io
with contextlib.redirect_stdout(io.StringIO()):
 from candidate import hold,pick,seq,y,obs,other,pair,plan,labels,OUT,col
import json,numpy as np
specs={
'矩印':{'Both.WristDistance':(.038,.105),'Both.PalmAngle':(132,180),'Both.IndexDirectionAngle':(120,180),'Both.IndexTipDistance':(.045,.135),'Both.MiddleTipDistance':(.045,.135),'Both.ThumbTipDistance':(0,.08),'L.Index.Curl':(199,280),'R.Index.Curl':(199,280),'L.Middle.Curl':(204,280),'R.Middle.Curl':(204,280)},
'准印':{'Both.WristDistance':(.15,.24),'Both.PalmAngle':(105,165),'Both.IndexDirectionAngle':(110,160),'Both.RightWristInLeft.X':(.12,.21),'Both.RightWristInLeft.Y':(-.085,.025),'Both.RightWristInLeft.Z':(.045,.14),'Both.ThumbTipDistance':(0,.085),'Both.IndexTipDistance':(.19,.29),'L.Index.Curl':(158,204),'R.Index.Curl':(158,204)}
}
results={};rs={}
for name,spec in specs.items():
 x=pair.copy()
 for k,(a,b)in spec.items():v=col(k);x&=(v>=a)&(v<=b)
 rs[name]=x
 rows=[{**{k:a[k] for k in ('id','session','trial','wearer','phase','observedAction','expectedSeal','evidenceKind')},**hold(pick(a),x)}for a in labels]
 trials=[]
 for i,t in enumerate(plan):
  ids=seq(i);q=ids[(y[ids]>=t['enter'])&(y[ids]<t['exit'])];trials.append(dict(id=t['id'],expected=t['expected'],before=hold(ids[y[ids]<t['enter']],x),during=hold(q,x),after=hold(ids[y[ids]>=t['exit']],x),all=hold(ids,x)))
 results[name]=dict(spec=spec,annotations=rows,trials=trials)
 print(name)
 for pred in [lambda r:r['expectedSeal']==name,lambda r:r['evidenceKind']=='verified_natural_negative',lambda r:r['evidenceKind']=='verified_seal_positive'and r['expectedSeal']!=name]:
  z=[r for r in rows if pred(r)];print(len(z),sum(a['n'] for a in z),sum(a['passed'] for a in z),[(a['id'],a['maxRunMs'])for a in z if a['passed']])
 print('full non-target',[(r['id'].split('-')[-1],r['expected'],r['all']['maxRunMs'])for r in trials if r['expected']!=name and r['all']['passed']])
 print('intended',[(r['id'].split('-')[-1],r['during']['maxRunMs']) for r in trials if r['expected']==name])
 print('overlap with other baseline confirmed intervals')
from measure import S
for name,x in rs.items():
 print(name,'frame overlaps other exact engine reproductions',[(p,int((x&v['passed']).sum())) for p,v in S.items()if p!=name])
(OUT/'paired-candidates.json').write_text(json.dumps(results,ensure_ascii=False,indent=1),'utf8')
