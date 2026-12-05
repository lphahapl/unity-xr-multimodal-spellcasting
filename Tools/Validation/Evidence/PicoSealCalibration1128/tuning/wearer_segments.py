"""Link physical capture clocks only by the signed field metadata and scheduled trial identifiers."""
import json
from collections import Counter
from pathlib import Path
from native import read,sha
from wearer_quality import SEALS
VERSIONS={'1.1.0':'R2 text','1.2.0':'R3 pictorial','1.3.0':'R4 pictorial + RGB'}
PLAN_KEYS=('round','repetition','target','trialKind','split')
def require(ok,msg):
    if not ok:raise ValueError(msg)
def inspect_segment(folder):
    info=read(folder/'session.json')
    require(info['platform']=='Android' and info['package']=='com.narutovr.pico.sealcapture' and info['protocolVersion']==2,'wrong capture protocol')
    require(info['appVersion'] in VERSIONS and info['requested']==list(SEALS) and len(info['trials'])==45,'unrecognized version or cue plan')
    journal=[json.loads(s) for s in (folder/'events.jsonl').read_text('utf-8-sig').splitlines() if s.strip()]
    starts=Counter((e['trial'],e['attempt']) for e in journal if e['action']=='trial-start')
    finished=[e['trial'] for e in journal if e['action']=='trial-complete']
    closed=Counter(finished)
    require(all(n==1 for n in starts.values()) and all(n==1 for n in closed.values()),'duplicate raw start or logical completion')
    for e in journal:
        if e['action']!='trial-complete' and not e['action'].startswith('aborted-'):continue
        require((e['trial'],e['attempt']) in starts,'terminal event without a physical start')
    pictures={}
    for e in journal:
        if e['action']!='cue':continue
        key=(e['trial'],e['attempt'],e['phase'])
        require(key not in pictures,'duplicate cue in an attempt')
        shown=e.get('guideVisible');asset=e.get('guideKey')
        pictures[key]={'status':'text-only' if info['appVersion']=='1.1.0' else 'shown' if shown is True and asset else 'hidden' if shown is False and asset=='' else 'unknown','asset':asset,'time':e['time'],'rowOffset':e['rows']}
    return dict(folder=folder,info=info,starts=starts,closed=set(closed),pictures=pictures,ended=any(e['action']=='session-complete' for e in journal))
def check_chain(wearer,folders,need_closed=True):
    require(len(folders) in (1,2) and len({f.name for f in folders})==len(folders),'expected one valid root and at most one upgrade segment')
    parts=[inspect_segment(f) for f in folders];root=parts[0];first=root['info']
    require(not (root['folder']/'segment.json').exists(),'orphan continuation')
    if len(parts)==2:
        child=parts[1];second=child['info'];j=read(child['folder']/'segment.json')
        require(j['wearer']==wearer and j['parentSessionId']==root['folder'].name and j['parentAppVersion']==first['appVersion']=='1.1.0' and second['appVersion']=='1.2.0','continuation parent/wearer or version differs')
        require(j['parentManifestSha256']==sha(root['folder']/'session.json') and j['parentEventsSha256']==sha(root['folder']/'events.jsonl'),'parent SHA changed')
        require(first['seed']==second['seed']==j['seed'] and all(tuple(a[k] for k in PLAN_KEYS)==tuple(b[k] for k in PLAN_KEYS) for a,b in zip(first['trials'],second['trials'])),'original cue schedule changed')
        n=j['firstTrial'];prior=j['previousAttempts']
        require(1<=n<=45 and j['completed']==n-1 and root['closed']==set(range(1,n)),'old completion prefix differs')
        require(all(t<=n for t,a in root['starts']) and prior==max((a for t,a in root['starts'] if t==n),default=0),'previous attempt differs')
        require(all(t>=n for t,a in child['starts']) and (not child['starts'] or min(child['starts'])==(n,prior+1)),'restart skipped, repeated a completed trial or reset attempt')
        require(not root['closed']&child['closed'] and not root['starts'].keys()&child['starts'].keys(),'duplicate completion or attempt across physical clocks')
    closed=set().union(*(part['closed'] for part in parts))
    if need_closed:require(closed==set(range(1,46)) and parts[-1]['ended'],'missing logical trial closures')
    return parts
def tag(a,part,root,order):
    session=part['folder'].name;info=part['info']
    a.update(physicalSessionId=session,logicalSessionId=root,logicalTrialId=root+'.'+str(a['ordinal']),segmentOrder=order,
             promptBuild=info['build'],promptVersion=info['appVersion'],promptCondition=VERSIONS[info['appVersion']])
    photos={phase:part['pictures'][a['ordinal'],a['attempt'],phase] for phase,_ in a['cues']}
    entry='CoveredEnter' if a['trialKind']=='heng-covered-entry' else 'Enter'
    a['cueImages']=photos
    a['promptImageAtEntry']=photos.get(entry,{}).get('status','no-entry-cue')
    return a
def conditions(rows):
    """First exposure is global to each logical trial. A new UI on retry does not reset exposure."""
    by_id={}
    for r in rows:
        require(r['id'] not in by_id,'duplicate physical attempt for variant')
        by_id[r['id']]=r
    ordered=sorted(rows,key=lambda r:(r['trial'],r.get('segmentOrder',0),r['attempt']))
    seen=set();completed=set();groups={};prior_exposures=Counter()
    for r in ordered:
        if not r['enterShown']:continue
        trial=r['logicalTrialId'];cond=r['promptCondition'];first=trial not in seen;seen.add(trial)
        key=(cond,r.get('promptImageAtEntry','unknown'),r['round'],r['target'],r['kind'])
        scope=groups.setdefault(key,dict(firstExposures=0,retries=0,completed=0,firstPositiveCorrect=0,firstPositiveMisses=0,
                                        firstCueToCorrectMs=[],retryCueToCorrectMs=[],attempts=[]))
        if r['terminal']=='trial-complete':
            require(trial not in completed,'logical completion counted twice');completed.add(trial);scope['completed']+=1
        scope['firstExposures' if first else 'retries']+=1
        if first and r['target'] in SEALS:scope['firstPositiveCorrect' if r['labFirstCorrect'] else 'firstPositiveMisses']+=1
        ms=r['firstFromCueMs']
        if ms is not None:scope['firstCueToCorrectMs' if first else 'retryCueToCorrectMs'].append(ms)
        action=(r['target'],r['kind']);previous=prior_exposures[action];prior_exposures[action]+=1
        scope['attempts'].append(dict(previousPromptsForActionInThisSelection=previous,source=r['physicalSessionId'],trial=r['trial'],attempt=r['attempt'],terminal=r['terminal'],
                                     logicalTrialId=trial,firstExposure=first,promptImageAtEntry=r.get('promptImageAtEntry','unknown'),
                                     cueToFirstCorrectMs=ms,rep=r['rep'],sourceBuild=r['promptBuild']))
    return [dict(condition=c,entryImage=i,round=n,target=t,kind=k,**v) for (c,i,n,t,k),v in groups.items()]


def tracking_counts(raw,cues):
    """Rows is cumulative. Each phase's row offsets slice the original trial stream."""
    phases=list(cues)
    counts={}
    def count(rows):
        total=len(rows);left=right=both=0
        for f in rows:
            def current(hand):return hand['connected'] and hand['tracked'] and hand['fresh'] and 0<=f['time']-hand['observedAt']<=.12
            l=current(f['left']);r=current(f['right']);left+=l;right+=r;both+=l and r
        return dict(rows=total,left=left,right=right,both=both)
    for i,k in enumerate(phases):
        start=cues[k]['rowOffset'];end=cues[phases[i+1]]['rowOffset'] if i+1<len(phases) else len(raw)
        require(0<=start<=end<=len(raw),'cue offsets outside recorded trial')
        counts[k]=count(raw[start:end])
    return dict(trial=count(raw),phases=counts)
