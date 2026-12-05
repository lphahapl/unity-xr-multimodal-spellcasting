"""Stable hold, release and jitter metrics on the original trial clock. Gaps are unknown."""
from bisect import bisect_right
from collections import Counter
from statistics import median
from motion import measure
SEALS=('律印','规印','衡印','矩印','准印')
def percentile_summary(v):
    return dict(n=len(v),medianMs=round(median(v),1) if v else None,maxMs=round(max(v),1) if v else None,valuesMs=v)
def chunks(rows, transitions, a,b,origin,left_only):
    """Partition a cue using recognition edges and the freshness interval of actual measurements."""
    if b<=a:return []
    times=[r[0] for r in rows];edges=[e['milliseconds'] for e in transitions]
    points={a,b}
    for t in times+edges:
        if a<t<b:points.add(t)
    required=(1,) if left_only else (1,4)
    for row in rows:
        if row[0]>b or row[0]<a-121:continue
        for k in required:
            expiry=(row[k+2]-origin)*1000+120
            if a<expiry<b:points.add(expiry)
    result=[]
    p=sorted(points)
    for lo,hi in zip(p,p[1:]):
        mid=(lo+hi)*.5;i=bisect_right(times,mid)-1;j=bisect_right(edges,mid)-1
        row=rows[i] if i>=0 else None
        ok=row is not None and all(row[k]>=0 and row[k]&(1<<1) and -.001<=mid-(row[k+2]-origin)*1000<=120 for k in required)
        if ok and not left_only:ok=abs(row[3]-row[6])<=.06
        label=(transitions[j]['key'] if j>=0 else '') if ok else None
        if result and result[-1][2]==label:result[-1][1]=hi
        else:result.append([lo,hi,label])
    return result
def summarize_hold(spans,target,established):
    observed=sum(hi-lo for lo,hi,k in spans if k is not None);total=sum(hi-lo for lo,hi,_ in spans)
    correct=sum(hi-lo for lo,hi,k in spans if k==target)
    losses=[];armed=established;elapsed=0;regains=0
    for lo,hi,k in spans:
        if k is None:
            if elapsed:losses.append(elapsed)
            armed=False;elapsed=0;continue
        if k==target:
            if elapsed:losses.append(elapsed);regains+=1
            armed=True;elapsed=0
        elif armed:elapsed+=hi-lo
    if elapsed:losses.append(elapsed)
    return dict(totalMs=round(total,1),observableMs=round(observed,1),unknownMs=round(total-observed,1),
        targetMs=round(correct,1),stableFraction=round(correct/total,5) if total else None,
        stableObservableFraction=round(correct/observed,5) if observed else None,
        establishedAtStart=established,lossMs=[round(n,1) for n in losses],
        losses150=sum(x>=150-1e-6 for x in losses),returnsAfterObservedLoss=regains,
        otherRecognized=sorted({k for _,_,k in spans if k and k!=target}))
def quality(t,a,r,raw,widths=None):
    origin=t['start'];ms=lambda x:(x-origin)*1000
    rows=a['jointObservationRows'];edges=r['labTransitions'];target=t['expected'];single=target=='衡印'
    cues=dict(a['cues']);clock=lambda x:ms(cues[x])
    normal=a['trialKind']=='standard';positive=target in SEALS
    enter=ms(t['enter']);exit_ms=ms(t['exit']);end=ms(t['end']);hold=ms(t['hold'])
    cap=min(ms(t['cover']),ms(t['exit'])) # First ordinary hold ends at Cover or Exit.
    if not normal:cap=ms(t['reveal'])
    initial=[e for e in r['recognized'] if enter-.051<=e['milliseconds']<cap-.051]
    early=[e for e in r['recognized'] if e['milliseconds']<enter-.051]
    first=initial[0] if initial else {}
    first_ok=positive and first.get('key')==target and not early
    first_ms=first.get('milliseconds') if first_ok else None
    target_ms=r.get('targetFirstPassingMs',-1)
    scope='Hold' if normal else 'CoveredHold'
    phases=[k for k,_ in a['cues']]
    window=None;movement=None
    if scope in phases:
        i=phases.index(scope);bound=clock(phases[i+1]) if i+1<len(phases) else end
        lo=hold+300;hi=min(hold+2100,bound)
        if hi>lo:
            spans=chunks(rows,edges,lo,hi,origin,single)
            before=chunks(rows,edges,lo-.01,lo,origin,single)
            established=bool(before and before[-1][2]==target)
            window=summarize_hold(spans,target,established)
            window['fullWindow']=hi-lo>=1799.95
            prev=None;crossings=0
            for edge in r.get('targetThresholdEdges',[]):
                if edge['milliseconds']>=hi:break
                if edge['milliseconds']>=lo and prev in ('above','below') and edge['key'] in ('above','below') and edge['key']!=prev:crossings+=1
                prev=edge['key']
            window['observedScoreThresholdCrossings']=crossings
            window['newTargetEdges']=sum(e['key']==target and lo<=e['milliseconds']<hi for e in edges)
            window['pass']=bool(positive and window['fullWindow'] and established and window['unknownMs']<=.051 and
                not window['losses150'] and not window['otherRecognized'] and not window['newTargetEdges'])
            movement=measure([f for f in raw if lo<=ms(f['time'])<hi],widths)
            movement.pop('quietWindows',None)
    exit_time=None;release='no-exit-cue'
    if 'Exit' in phases and positive:
        at_exit=chunks(rows,edges,exit_ms-.01,exit_ms,origin,single)
        spans=chunks(rows,edges,exit_ms,end,origin,single)
        if not at_exit or at_exit[-1][2] is None:release='unobservable-at-exit'
        elif at_exit[-1][2]!=target:release='already-inactive-at-exit'
        else:
            release='right-censored';off_start=None
            for lo,hi,k in spans:
                if k is None:release='interval-censored-by-tracking';break
                if k==target:off_start=None
                elif off_start is None:off_start=lo
                if off_start is not None and hi-off_start>=149.95:
                    release='observed';exit_time=round(max(0,off_start-exit_ms),1);break
    feedback=[e for e in r['confirmed'] if enter-.051<=e['milliseconds']<cap-.051]
    return dict(id=t['id'],target=a['target'],variant=r['variant'],round=a['round'],rep=a['repetition'],trial=a['ordinal'],attempt=a['attempt'],
        terminal=a['terminal'],kind=a['trialKind'],enterShown=a['enterShown'],rawRows=len(raw),labFirstCorrect=first_ok,
        labFirst=first or None,premature=early,wrongEvents=[e for e in initial if e['key']!=target],
        duplicateLab=max(0,sum(e['key']==target for e in initial)-1),gameFeedback=feedback,simulatedSkills=r['skills'],
        firstFromCueMs=round(first_ms-enter,1) if first_ok else None,
        freshPassingToFirstMs=round(max(0,first_ms-target_ms),1) if first_ok and 0<=target_ms<=first_ms+.051 else None,
        hold=window,release=release,releaseMs=exit_time,motion=movement)
def aggregate(rows):
    result={}
    for name in sorted({x['target'] for x in rows}):
        eligible=[x for x in rows if x['target']==name and x['kind']=='standard' and x['enterShown']]
        first_attempt={}
        for x in sorted(eligible,key=lambda y:y['attempt']):
            first_attempt.setdefault(x.get('logicalTrialId',x['id'].rsplit('.',1)[0]),x)
        q=list(first_attempt.values())
        result[name]=dict(promptedAttempts=len(eligible),firstAttempts=len(q),firstCorrect=sum(x['labFirstCorrect'] for x in q),
            firstCorrectByTrial=[(x['trial'],x['round'],x['labFirstCorrect']) for x in q],
            zeroRows=sum(x['rawRows']==0 for x in eligible),incorrectTrials=sum(bool(x['wrongEvents']) for x in eligible),
            duplicateEvents=sum(x['duplicateLab'] for x in eligible),holdPass=sum(bool((x['hold'] or {}).get('pass')) for x in q),
            unknownOrShortHolds=sum(x['hold'] is None or not x['hold']['fullWindow'] or x['hold']['unknownMs']>.051 for x in q),
            freshToConfirm=percentile_summary([x['freshPassingToFirstMs'] for x in q if x['freshPassingToFirstMs'] is not None]),
            releaseLatency=percentile_summary([x['releaseMs'] for x in q if x['releaseMs'] is not None]),releaseStatus=dict(Counter(x['release'] for x in q)))
    return result
