from pathlib import Path
import numpy as np,json,hashlib,re,sys,collections,csv
OUT=Path(__file__).parent;repo=next(x for x in OUT.parents if (x/'ProjectSettings/ProjectVersion.txt').is_file());lib=repo/'Library/SealCalibration1128';E=lib/'ThreeWearers/Evaluation'
load=lambda p:json.loads(p.read_text(encoding='utf-8-sig'))
plan=load(E/'initial-baseline.json')['trials'];labels=load(E/'P01-P02-human-labels.json')['annotations']
replay={r['trial']:r for line in(E/'initial-baseline.results.jsonl').read_text(encoding='utf-8-sig').splitlines() if(r:=json.loads(line))['variant']=='five-baseline'}
profdir=lib/'TuningProject/Assets'; targets=('规印','矩印','准印')
d=np.load(OUT/'dev-matrices.npz'); X=d['X'];y=d['y'];pair=d['pair'];obs=d['obs'];other=d['other'];fids=d['fids'].tolist(); bounds=d['interval']
def col(name):return X[:,fids.index(name)]
def parse(name):
 p=profdir/('CurrentProfiles' if name=='规印' else 'MergedCalibration')/(name+'.asset');text=p.read_text(encoding='utf-8-sig');base,extra=text.split('  pico:')
 scalar=lambda text,k,default:float(re.search(r'(?m)^\s*'+k+r':\s*(\S+)',text)[1]) if re.search(r'(?m)^\s*'+k+r':\s*(\S+)',text) else default
 pat=(r'featureId: ([^\n]+)\n\s+min: (\S+)\n\s+max: (\S+)\n\s+tolerance: (\S+)\n\s+weight: (\S+)\n\s+required: (\S+)')
 rules={k.strip():(float(a),float(b),float(c),float(w))for k,a,b,c,w,req in re.findall(pat,base) if float(w)>0}
 assert not any(float(req)>0 for *_,req in re.findall(pat,base)) and 'additionalRules: []'in extra
 groups=[[x.strip()[2:]for x in g.splitlines() if x.strip().startswith('- ')]for g in extra.split('    additionalRules:')[0].split('    - anyOf:')[1:]]
 return rules,groups,scalar(extra,'toleranceMultiplier',1),scalar(extra,'evidenceMatch',0),scalar(extra,'minimumCoverage',.8),scalar(base,'threshold',.8),scalar(base,'maximumFourFingerGap',999),scalar(base,'maximumFourFingerAxisSpread',999)
def evalprof(name):
 rules,groups,tol,eth,cov,threshold,gap,spread=parse(name);scores={};total=sum(z[3]for z in rules.values());available=np.zeros(len(y));earned=np.zeros(len(y))
 for k,(lo,hi,t,w)in rules.items():
  v=col(k);s=np.clip(1-np.maximum(np.maximum(lo-v,v-hi),0)/(t*tol),0,1);scores[k]=s;finite=np.isfinite(v);available+=w*finite;earned+=np.nan_to_num(s)*w
 ratio=np.divide(earned,available,out=np.zeros(len(y)),where=available>0);gs=np.array([np.max(np.nan_to_num(np.array([scores[k] for k in g]),nan=-1),axis=0)>=eth for g in groups])
 shape=(col('Both.FourFingerLateralGap')<=gap)&(col('Both.FourFingerAxisSpread')<=spread) if name=='规印' else np.full(len(y),True)
 return dict(score=ratio,threshold=ratio>=threshold,coverage=available/total>=cov,groupsOk=np.all(gs,axis=0),hard=shape,passed=pair&(available/total>=cov)&(ratio>=threshold)&np.all(gs,axis=0)&shape,gs=gs),groups
S={p:evalprof(p)[0] for p in targets}
def val(a):return float(a) if np.isfinite(a) else None
def span(v):return [val(a)for a in np.nanpercentile(v,[10,50,90])] if v.size and np.any(np.isfinite(v))else [None]*3
def seq(i):
 s,e=bounds[i];return np.arange(s,e)
def summary(p,ix):
 st=S[p];n=len(ix);return dict(n=n,currentPair=int(pair[ix].sum()),shape=int(st['hard'][ix].sum()),scoreAtThreshold=int(st['threshold'][ix].sum()),evidence=int(st['groupsOk'][ix].sum()),coverage=int(st['coverage'][ix].sum()),allButShape=int((pair[ix]&st['threshold'][ix]&st['coverage'][ix]&st['groupsOk'][ix]).sum()),allButScore=int((pair[ix]&st['hard'][ix]&st['coverage'][ix]&st['groupsOk'][ix]).sum()),full=int(st['passed'][ix].sum()),score=span(st['score'][ix]),groupsPassed=[int(g[ix].sum())for g in st['gs']],geom={k:span(col(k)[ix]) for k in ('Both.FourFingerLateralGap','Both.FourFingerAxisSpread','Both.WristDistance','Both.PalmAngle','Both.IndexTipDistance','Both.MiddleTipDistance','Both.ThumbTipDistance','Both.IndexDirectionAngle','Both.RightWristInLeft.X','Both.RightWristInLeft.Y','Both.RightWristInLeft.Z','L.Index.Curl','R.Index.Curl','L.Middle.Curl','R.Middle.Curl')},spanThumbIndex=[span(other[ix,0]),span(other[ix,2])])
def pick(a):
 id=f"{a['session']}.{a['trial']}.{a['attempt']}"; i=next(i for i,t in enumerate(plan) if t['id']==id);ix=seq(i);lo=a['sessionStartSeconds'];hi=a['sessionEndSeconds'];return ix[np.argmin(abs(y[ix]-lo)):][:1] if lo==hi else ix[(y[ix]>=lo)&(y[ix]<=hi)]
report=[]
for a in labels:
 ix=pick(a);report.append(dict(id=a['id'],wearer=a['wearer'],trial=a['trial'],round=a['round'],extent=a['extent'],observed=a['observedAction'],truth=a['expectedSeal'],kind=a['evidenceKind'],start=a['sessionStartSeconds'],end=a['sessionEndSeconds'],seals={p:summary(p,ix)for p in targets}))
out=[]
for i,t in enumerate(plan):
 ix=seq(i);inwin=ix[(y[ix]>=t['enter'])&(y[ix]<t['exit'])];r=replay[t['id']];p=t['expected']
 di=dict(id=t['id'],expected=p,confirmed=r['confirmed'],recognized=r['recognized'],start=t['start'],enter=t['enter'],exit=t['exit'],hold=t['hold'],ambiguous=r['ambiguous'])
 if p in targets:
  di['during']=summary(p,inwin);di['firstThresholdMs']=r['targetFirstPassingMs'];di['scoreEdges']=r['targetThresholdEdges'];di['agreesFirstPassExistence']=(di['during']['full']>0)==(r['targetFirstPassingMs']>=0)
 out.append(di)
(OUT/'results.json').write_text(json.dumps(dict(trials=out,annotations=report),ensure_ascii=False,indent=1),'utf8')
for row in report:
 p=row['truth'];p='规印' if row['wearer']=='P02' and row['trial']==7 and row['kind']=='coarse_consistent' else p
 if p not in targets:continue
 c=row['seals'][p];g=c['geom'];print(row['id'],p,row['kind'],c['n'],c['shape'],c['scoreAtThreshold'],c['evidence'],c['full'],round(c['score'][1] or 0,2),c['groupsPassed'],[round(g['Both.'+k][1] or 0,3)for k in ('FourFingerLateralGap','FourFingerAxisSpread','WristDistance','PalmAngle','IndexTipDistance','MiddleTipDistance','ThumbTipDistance','IndexDirectionAngle')])
