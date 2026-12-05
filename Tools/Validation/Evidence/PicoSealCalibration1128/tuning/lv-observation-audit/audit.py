"""Reconstruct the frozen Lv profile's per-frame gate from development-only recorded inputs."""
from pathlib import Path
import csv
import hashlib
import json
import math
import re

import numpy as np


OUT = Path(__file__).resolve().parent
REPO = next(p for p in OUT.parents if (p / "ProjectSettings/ProjectVersion.txt").exists())
PRIVATE = REPO / "Library/SealCalibration1128/ThreeWearers"
TUNING = OUT.parent
SESSIONS = {"P01": "native-20261128-171217-4682fa7c", "P02": "native-20261128-181050-18e464bc"}
PHONE = {14: (116.70, 118.45), 22: (211.50, 213.08)}
MARKS = {14: [116.70, 117.5, 118.45], 22: [211.5, 212.5, 213.08]}
SLOPE = .9999342694
FIELDS = ("L.Index.Curl", "R.Index.Curl", "L.Middle.Curl", "R.Middle.Curl", "Both.IndexTipDistance",
          "Both.IndexDirectionAngle", "L.Index.ProximalBend", "R.Index.ProximalBend",
          "Both.IndexProximalDirectionAngle", "Both.WristDistance", "Both.PalmAngle", "Both.MiddleTipDistance")
PROFILE = TUNING / "frozen-profiles/current/律印.asset.txt"
def sha(path): return hashlib.sha256(path.read_bytes()).hexdigest()
def js(path): return json.loads(path.read_text(encoding="utf-8-sig"))
def rows(path):
    with path.open(encoding="utf-8-sig") as stream:
        for line in stream:
            yield json.loads(line)
def rules(part):
    pattern = (r"featureId: ([^\n]+)\n\s+min: (\S+)\n\s+max: (\S+)\n"
               r"\s+tolerance: (\S+)\n\s+weight: (\S+)\n\s+required: (\S+)")
    return {k: tuple(map(float,(a,b,c,w))) for k,a,b,c,w,r in re.findall(pattern,part) if float(w) > 0}
def scalar(text, key):
    return float(re.search(r"(?m)^\s*"+key+r":\s*(\S+)",text)[1])
def frozen(profile):
    ident = js(TUNING/"frozen-profiles/identity.json")["profiles"]["律印"]["current"]
    assert sha(profile)==ident
    standard, extra=profile.read_text(encoding="utf-8-sig").split("  pico:")
    ev,add=extra.split("    additionalRules:")
    gs=[[x.strip()[2:] for x in g.splitlines() if x.strip().startswith("- ")] for g in ev.split("    - anyOf:")[1:]]
    mapping={}
    for block in add.split("    - onlyIfMissing:")[1:]:
        k=block.splitlines()[0].strip()
        mapping[k]=rules(block)
    assert len(gs)==4 and len(rules(standard))==9 and len(mapping)==3
    return rules(standard),mapping,gs,{k:scalar(ev,k) for k in ['minimumCoverage','evidenceMatch','toleranceMultiplier']},scalar(standard,'threshold')
BASE, ALTS, GROUPS, SETTINGS, THRESHOLD = frozen(PROFILE)
GROUP_NAMES=['wrists','left_index','right_index','pair_index']
def pos(hand,i): return np.array([hand['joints'][i]['position'][k] for k in 'xyz'])
def angle(a,b):
    mag = np.linalg.norm(a)*np.linalg.norm(b)
    return float(np.degrees(np.arccos(np.clip(np.dot(a,b)/mag,-1,1)))) if mag>1e-10 else np.nan
def raw_geometry(row):
    l,r=row['left'],row['right']
    vec=lambda h:pos(h,10)-pos(h,7)
    d={ 'Both.WristDistance':float(np.linalg.norm(pos(l,1)-pos(r,1))),
        'Both.IndexTipDistance':float(np.linalg.norm(pos(l,10)-pos(r,10))),
        'Both.IndexDirectionAngle':angle(vec(l),vec(r)) }
    for p,h in [('L',l),('R',r)]:
        d[p+'.Index.ProximalBend']=angle(pos(h,8)-pos(h,7),pos(h,9)-pos(h,8))
    return d
def process(raw,features):
    assert raw['time']==features['time']
    f={v['id']:v for v in features['features']}
    valid=lambda k:k in f and f[k]['valid'] and f[k]['highConfidence'] and math.isfinite(f[k]['value'])
    active=BASE.copy()
    for k,v in ALTS.items():
        if not valid(k): active.update(v)
    weighted=available=total=0.; fits={}
    for k,(lo,hi,tol,w) in active.items():
        total+=w
        if not valid(k): continue
        available+=w; x=f[k]['value']
        fits[k]=max(0,1-max(lo-x,x-hi,0)/(tol*SETTINGS['toleranceMultiplier']))
        weighted+=w*fits[k]
    out={'t':raw['time'],'coverage':available/total,'score':weighted/available if available else 0}
    for n,g in zip(GROUP_NAMES,GROUPS):
        out[n]=max((fits.get(k,-1) for k in g),default=-1)
    t=raw['time']
    pair=all(raw[k]['tracked'] and raw[k]['fresh'] and raw[k]['connected'] and 0<=t-raw[k]['observedAt']<=.12 for k in ('left','right')) and abs(raw['left']['observedAt']-raw['right']['observedAt'])<=.06
    out['pair']=int(pair)
    out['gate']=int(pair and out['coverage']>=SETTINGS['minimumCoverage'] and all(out[n]>=SETTINGS['evidenceMatch'] for n in GROUP_NAMES))
    out['template_entry']=int(out['gate'] and out['score']>=THRESHOLD)
    out['combo_shape']=int(out['gate'] and out['score']>=max(.65,THRESHOLD-.05))
    for k in FIELDS: out[k]=f[k]['value'] if valid(k) else None
    for k in ('left','right'):
        h=raw[k]
        out[k+'_mask']=hex(h['xrJointPoseValidMask'])
        out[k+'_full']=int(h['xrJointPoseValidMask']==(1<<26)-1)
        out[k+'_provider']=h['xrProviderSampleState']
        out[k+'_version']=h['version']
        out[k+'_at']=h['observedAt']
    for k,v in raw_geometry(raw).items():
        out['residual_'+k]=abs(out[k]-v) if out[k] is not None else None
    return out
def q(values):
    values=[v for v in values if v is not None and math.isfinite(v)]
    return [round(float(v),5) for v in np.quantile(values,[0,.5,1])] if values else []
def table(target,data):
    with target.open('w',encoding='utf-8-sig',newline='') as stream:
        w=csv.DictWriter(stream,fieldnames=list(data[0]),delimiter='\t')
        w.writeheader(); w.writerows(data)
def run():
    summary=[]; all_rows=[]; source=[]; marks=[]; peaks={}
    scorer=REPO/'Assets/scripts/data/SealLab/SealProfile.cs'
    frozen_scorer=REPO/'Library/SealCalibration1128/TuningProject/Assets/Runtime/SealProfile.cs'
    formal_profile=REPO/'Assets/ScriptableObjects/手印识别配置/律印.asset'
    assert sha(PROFILE)==sha(formal_profile) and sha(scorer)==sha(frozen_scorer)
    cues=js(PRIVATE/'P01Review/phone/development-cues.json')
    assert all(v['trial']<=30 for v in cues)
    for wearer,session in SESSIONS.items():
        folder=PRIVATE/'Five'/session; events={}
        for e in rows(folder/'events.jsonl'):
            if e['trial']>30: break
            if e['target']!='律印' or e['phase']!='Hold': continue
            if wearer=='P01' and e['trial'] not in PHONE: continue
            if e['action'] in ['cue','phase-end']:
                events.setdefault((e['trial'],e['attempt']),{})[e['action']]=e
        for (trial,attempt),ev in events.items():
            assert 1<=trial<=30 and ev['cue']['round']<=2 and ev['cue']['split']=='development'
            e=ev['cue']; lo,hi=e['time'],ev['phase-end']['time']
            groups=[('ownHold',lo,hi,[])]
            if wearer=='P01':
                c=next(v for v in cues if v['trial']==trial and v['phase']=='Hold')
                clock=lambda t:c['localClockSec']+(t-c['phoneSeconds'])/SLOPE
                groups=[('externalConfirmed',clock(PHONE[trial][0]),clock(PHONE[trial][1]),[(s,clock(s)) for s in MARKS[trial]])]
            elif trial==12:
                groups.append(('leftRgbPartial',187.915,188.115,[]))
            elif trial==1 and attempt==2:
                groups.append(('leftRgbSingleMidpoint',62.34251-.017,62.34251+.017,[]))
            inputs=[folder/e[k] for k in ('file','featureFile')]
            assert all(p.parent==folder and p.is_file() for p in inputs)
            source.append({'wearer':wearer,'trial':trial,'attempt':attempt,'source':[{'name':q.name,'sha256':sha(q)} for q in inputs]})
            with inputs[0].open(encoding='utf-8-sig') as raw, inputs[1].open(encoding='utf-8-sig') as feat:
                selected=[process(a,b) for a,b in zip(map(json.loads,raw),map(json.loads,feat),strict=True) if lo-.07<=a['time']<=hi+.07]
            for kind,a,b,marked in groups:
                sampled=[row for row in selected if a<=row['t']<=b]
                tag=f'{wearer}-{trial}-a{attempt}-{kind}'
                assert sampled
                for row in sampled: all_rows.append({'window':tag,**row})
                rr={'window':tag,'trial':trial,'attempt':attempt,'lo':round(a,5),'hi':round(b,5),'rows':len(sampled)}
                for k in ['pair','left_full','right_full','gate','template_entry','combo_shape']:rr[k]=sum(r[k] for r in sampled)
                for n in GROUP_NAMES:rr[n+'_fail']=sum(r[n]<SETTINGS['evidenceMatch'] for r in sampled)
                for n in ['score','coverage',*FIELDS]:
                    rr[n+'_min_med_max']=q([r[n] for r in sampled])
                rr['uniqueLeft']=len({r['left_version'] for r in sampled});rr['uniqueRight']=len({r['right_version'] for r in sampled})
                for k in [k for k in sampled[0] if k.startswith('residual_')]:peaks[k]=max(peaks.get(k,0),max((r[k] for r in sampled if r[k] is not None and math.isfinite(r[k])),default=0))
                summary.append(rr)
                for phone,t in marked:
                    v=min(selected,key=lambda r:abs(r['t']-t))
                    marks.append({'window':tag,'phoneSec':phone,'expectedSessionSec':t,'nearestDeltaMs':1000*(v['t']-t),**v})
    assert all(v<3e-7 if 'Distance' in k else v<.04 for k,v in peaks.items()),peaks
    table(OUT/'windows.tsv',summary);table(OUT/'frames.tsv',all_rows);table(OUT/'external-stills.tsv',marks)
    references=[PRIVATE/'P01Review/phone/development-cues.json',PRIVATE/'P01Review/phone/visual/phone-visual-review.md',PRIVATE/'P01Review/phone/visual/paired-14.jpg',PRIVATE/'P01Review/phone/visual/paired-22.jpg',PRIVATE/'P02Review/visual/review.md',PRIVATE/'P02Review/visual/midpoints-index.json',PRIVATE/'P02Review/visual/sample-index.json',scorer,frozen_scorer,PROFILE,formal_profile]
    evidence={'inputs':source,'referenceHashes':{p.relative_to(REPO).as_posix():sha(p) for p in references},'geometryMaximumAbsoluteResidual':peaks,'windows':summary}
    (OUT/'evidence.json').write_text(json.dumps(evidence,indent=2,ensure_ascii=False),encoding='utf-8')
    for w in summary:print(w['window'],*[w[k] for k in ['rows','gate','combo_shape','template_entry','wrists_fail','left_index_fail','right_index_fail','pair_index_fail','score_min_med_max','uniqueLeft','uniqueRight']])
if __name__=='__main__':run()
