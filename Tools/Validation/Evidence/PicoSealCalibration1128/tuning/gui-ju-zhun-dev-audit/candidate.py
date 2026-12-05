import contextlib,io
with contextlib.redirect_stdout(io.StringIO()):from measure import *
from hashlib import sha256
g=col
# Local three-sided hand frame without wrist axis: thumb tips close the base, index tips close the apex,
# both hands keep a real opening (own index/own thumb), straight fan and converging index directions.
def candidate(loosen=False):
 p=pair.copy()
 for name,mi,ma in [('Both.IndexTipDistance',0,.025),('Both.ThumbTipDistance',0,.040),('Both.MiddleTipDistance',0,.055),
    ('Both.PalmAngle',0,40),('Both.IndexDirectionAngle',50,105),('Both.WristDistance',.17,.30),
    ('L.Index.Curl',153,208),('R.Index.Curl',153,208),('Both.FourFingerLateralGap',0,.65),('Both.FourFingerAxisSpread',0,18)]:
  p&=(g(name)>=mi)&(g(name)<=ma)
 p&=(other[:,0]>=.055)&(other[:,2]>=.055)
 return p
C=candidate()
def hold(ix,p):
 # Distinct physical pair observation stamps; slightly stricter than the Unity hysteresis.
 n=0;start=None;prev=None;best=0;qual=0
 for j in ix:
  if not p[j]:start=prev=None;continue
  s=min(obs[j,:2]);n+=1
  if prev is None or s-prev>.12 or s<prev:start=s
  prev=s
  best=max(best,s-start)
  if s-start>=.070:qual+=1
 return dict(n=int(len(ix)),passed=int(n),sustained70ms=bool(qual),maxRunMs=round(float(best)*1000,1))
out=[]
for a in labels:
 ix=pick(a);obj={k:a[k] for k in ('id','session','trial','attempt','wearer','phase','cueTarget','extent','observedAction','expectedSeal','evidenceKind')};obj.update(hold(ix,C));out.append(obj)
trial=[]
for i,t in enumerate(plan):
 ix=seq(i); entering=ix[(y[ix]>=t['enter'])&(y[ix]<t['exit'])]
 trial.append(dict(id=t['id'],expected=t['expected'],cue=hold(entering,C),all=hold(ix,C),before=hold(ix[y[ix]<t['enter']],C),after=hold(ix[y[ix]>=t['exit']],C)))
results=dict(definition={'wristDistanceM':[.17,.30],'indexTipDistanceM':[0,.025],'thumbTipDistanceM':[0,.040],'middleTipDistanceM':[0,.055],'ownIndexThumbSpanM':[.055,None],'palmNormalAngleDegrees':[0,40],'indexAxisDegrees':[50,105],'eachIndexCurlDegrees':[153,208],'maxFourFingerGapInPalmWidths':.65,'maxFourFingerSpreadDegrees':18,'simultaneousHands':'both valid and observed, absolute sample skew <=60 ms, samples fresh for 120 ms','holdMs':70},annotations=out,trial=trial)
for k,items in [('humanGui',[x for x in out if x['expectedSeal']=='规印' and x['evidenceKind']=='verified_seal_positive']),('nature',[x for x in out if x['evidenceKind']=='verified_natural_negative']),('other human positive',[x for x in out if x['evidenceKind']=='verified_seal_positive'and x['expectedSeal']!='规印']),('P02#7',[x for x in out if x['id']=='D064'])]:
 print(k,len(items),sum(x['sustained70ms']for x in items),sum(x['passed']for x in items),sum(x['n']for x in items),[(x['id'],x['passed'],x['n'],x['maxRunMs'])for x in items if x['passed']])
print('non-gui prompted full-window candidate',[(t['id'].split('-')[-1],t['expected'],t['cue'],t['all']) for t in trial if t['expected']!='规印' and t['all']['passed']])
print('gui prompted',[(t['id'].split('-')[-1],t['cue'],t['before'],t['after']) for t in trial if t['expected']=='规印'])
print('human false',[(x['id'],x['observedAction'],x['expectedSeal'],x['evidenceKind'],x['maxRunMs'])for x in out if x['passed'] and x['expectedSeal']!='规印'])
(OUT/'candidate.json').write_text(json.dumps(results,ensure_ascii=False,indent=1),'utf8')
