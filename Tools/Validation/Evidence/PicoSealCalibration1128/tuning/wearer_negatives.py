"""Score only observer-verified portions of external negative trials; never relabel the game's on-screen target."""
import argparse
from pathlib import Path
from collections import Counter
from native import read,write,sha
from wearer_quality import chunks
from occlusion import samples
import wearers as w
def intervals(receipt):
    out=[]
    for s in receipt['holdSegments']:
        if s.get('observationStatus')!='as-cued' or not s.get('eligibleNegative'):continue
        lo,hi=s['eligibleInterval']
        assert s['start']<=lo<hi<=s['end'] and s['observedAction']==s['intendedExternalAction']
        out.append((s,lo,hi))
    return out
def main():
    a=argparse.ArgumentParser();a.add_argument('stage',choices=['dev','held']);a.add_argument('reviewed',type=Path);a.add_argument('--wearer',choices=['P01','P02','P03'],required=True);x=a.parse_args()
    # Negative supplemental snippets have no independent A/B/C round; use P01/02 only in development and P03 only after freeze.
    lock=w.OUT/'selection.lock.json'
    if x.stage=='dev':
        w.require(x.wearer in ('P01','P02') and not lock.exists(),'development must precede freeze; P03 is sealed')
        variants=w.PRIOR+w.CANDIDATES
    else:
        w.require(x.wearer=='P03' and lock.exists() and not (w.OUT/'P03-used-for-development.json').exists(),'P03 holdout is sealed or invalidated')
        selection=read(lock);w.require(selection['sources']==w.identity() and sha(w.OUT/'dev.json')==selection['devSha'],'frozen model changed')
        variants=list(dict.fromkeys(w.PRIOR+[w.FORMAL,selection['selected']]))
    sid=x.reviewed.name.rsplit('-',1)[0];idx=w.PRIVATE/'Index'
    b=read(idx/(sid+'.json'));w.require(b['sessionId']==sid and b['role']=='negative' and b['wearer']==x.wearer,'wearer/session mismatch')
    w.require(x.reviewed.resolve().parent==(idx/'reviewed').resolve(),'use the checked observation receipt')
    r=read(x.reviewed);w.require((r['sessionId'],r['wearer'],r['externalPlanVersion'])==(sid,x.wearer,2),'unknown supplemental protocol')
    folder=w.PRIVATE/'Negative'/sid
    w.require(sha(folder/'session.json')==r['sessionSha256'] and sha(folder/'events.jsonl')==r['eventsSha256'],'source journal changed')
    tasks=intervals(r);plan={'variants':variants,'trials':[]};data={}
    for s,lo,hi in tasks:
        file=folder/s['raw'];w.require(file.resolve().parent==folder.resolve(),'foreign raw file')
        raw=w.rawrows(file)
        key=f"{sid}.{s['trial']}.{s['attempt']}"
        # Keep the lead-in to the reviewed hold so a pre-existing recognition is visible.
        start=min(raw[0]['time'],lo) if raw else lo
        t=dict(id=key,expected='none',split=x.stage,file=str(file),window=True,start=start,end=hi,enter=lo,hold=lo,cover=hi,reveal=hi,nearMiss=hi,exit=hi)
        plan['trials'].append(t);data[key]=(samples(raw,start),s,lo,hi,start,sha(file))
    w.OUT.mkdir(parents=True,exist_ok=True);out=w.OUT/(x.stage+'-negative-'+x.wearer+'-'+x.reviewed.stem+'.json')
    rr=w.run_engine(plan,out) if tasks else []
    records=[]
    for q in rr:
        rows,s,lo,hi,start,digest=data[q['trial']];a0=(lo-start)*1000;b0=(hi-start)*1000
        spans=chunks(rows,q['labTransitions'],a0,b0,start,False)
        records.append(dict(id=q['trial'],variant=q['variant'],label=s['observedAction'],source=sha(x.reviewed),rawSha=digest,
            prompted=s['originalScreenTarget'],observedIntervalSec=[lo,hi],totalMs=(hi-lo)*1000,
            pairObservableMs=sum(h-l for l,h,k in spans if k is not None),
            recognizedInReviewedInterval=[e for e in q['recognized'] if a0<=e['milliseconds']<b0],
            simulatedSkills=[e for e in q['skills'] if a0<=e['milliseconds']<b0],
            exposureBySealMs={k:sum(h-l for l,h,z in spans if z==k) for k in w.SEALS}))
    write(out.with_suffix('.metrics.json'),dict(wearer=x.wearer,eligibleTrials=len(tasks),allHolds=len(r['holdSegments']),
         status=dict(Counter(s.get('observationStatus','unknown') for s in r['holdSegments'])),rows=records))
if __name__=='__main__':main()
