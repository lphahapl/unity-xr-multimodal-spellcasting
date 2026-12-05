"""Compare whole development attempts and independently marked observation windows on the same clock."""
import argparse
from collections import Counter
from statistics import median
from native import read, write, sha
from wearers import CANDIDATES, FORMAL, OUT, ROOT, SEALS, get_five, index, rawrows
from wearer_quality import chunks

def add(values, fn):
    return sum(fn(x) for x in values)

def distribution(values):
    vals=sorted(v for v in values if v is not None)
    return dict(n=len(vals), medianMs=round(median(vals),1) if vals else None, valuesMs=vals)

def hold_stats(spans,target,initial):
    seen=initial==target
    wrong={k for lo,hi,k in spans if k and k!=target}
    off=0
    lost=[]
    returns=0
    for lo,hi,k in spans:
        if k is None:
            if off:lost.append(off)
            off=0;seen=False
        elif k==target:
            if off:
                lost.append(off)
                returns+=off>=149.999
            seen=True;off=0
        elif seen:off+=hi-lo
    if off:lost.append(off)
    correct=sum(hi-lo for lo,hi,k in spans if k==target)
    unknown=sum(hi-lo for lo,hi,k in spans if k is None)
    return dict(targetMs=round(correct,1),unknownMs=round(unknown,1),wrong=sorted(wrong),
                losses150=sum(s>=149.999 for s in lost),returns150=returns,
                stable=initial==target and sum(hi-lo for lo,hi,_ in spans)>=1799.9 and unknown<.051 and all(k==target for _,_,k in spans))

def annotated(labels, meta, t, r):
    events=r['labTransitions'];obs=meta['jointObservationRows'];origin=t['start'];out=[]
    for lbl in labels:
        if lbl['extent']=='point' and lbl['evidenceKind']=='coarse_consistent':
            when=(lbl['sessionStartSeconds']-origin)*1000
            active=next((q['key'] for q in reversed(events) if q['milliseconds']<=when),'')
            out.append(dict(id=lbl['id'],target=None,kind='coarse-point',atMs=round(when,1),
                            active=active,durationMs=0,wrong=[]))
            continue
        if lbl['extent']!='reviewed_window' or lbl['expectedSeal'] is None:continue
        target=lbl['expectedSeal'];lo=(lbl['sessionStartSeconds']-origin)*1000;hi=(lbl['sessionEndSeconds']-origin)*1000
        assert hi>lo and -1<lo<hi<(t['end']-origin)*1000+1
        per={};seen=set()
        for name in SEALS:
            spans=chunks(obs,events,lo,hi,origin,name=='衡印')
            per[name]=round(sum(b-a for a,b,k in spans if k==name),1)
            if per[name]>0:seen.add(name)
        out.append(dict(id=lbl['id'],target=target,kind=lbl['evidenceKind'],durationMs=round(hi-lo,1),exposureMs=per,
                        observedMs=round(sum(b-a for a,b,k in chunks(obs,events,lo,hi,origin,target=='衡印') if k is not None),1),
                        wrong=sorted(seen-{target})))
    return out

def summarize(rows):
    pos=sorted((x for x in rows if x['kind']=='standard'),key=lambda x:(x['trial'],x['attempt']))
    first={};closed=[]
    for x in pos:
        first.setdefault(x['trial'],x)
        if x['closed']:closed.append(x)
    first=list(first.values())
    def count(q):
        return dict(n=len(q),strictFirst=add(q,lambda x:x['strict']),anyInWindow=add(q,lambda x:x['any']),
                    startedEarly=add(q,lambda x:x['early']),presentAtEntry=add(q,lambda x:x['presentAtEntry']),
                    wrongTrials=sum(bool(x['wrong']) for x in q),wrongEvents=add(q,lambda x:len(x['wrong'])),
                    repeatEvents=add(q,lambda x:x['repeat']),holdFullyStable=add(q,lambda x:x['hold']['stable']),
                    holdTargetMs=round(add(q,lambda x:x['hold']['targetMs']),1),holdUnknownMs=round(add(q,lambda x:x['hold']['unknownMs']),1),
                    holdWrongTrials=add(q,lambda x:bool(x['hold']['wrong'])),holdLoss150=add(q,lambda x:x['hold']['losses150']),
                    holdReturn150=add(q,lambda x:x['hold']['returns150']),cueLatency=distribution(x['cueMs'] for x in q),
                    firstPassToConfirmed=distribution(x['passMs'] for x in q),observedRelease=distribution(x['releaseMs'] for x in q))
    return dict(first=count(first),closed=count(closed),attempts=count(pos))

def make():
    labels=read(OUT/'P01-P02-human-labels.json')
    assert sha(OUT/'P01-P02-human-labels.json')=='1bc408138214f541086fa9582a215618c7c5907b9eb02a0322d09d33742d238e'
    from wearers import PRIOR
    variants=PRIOR+CANDIDATES
    aggregate={}; detail={}
    for who in ('P01','P02'):
        parts=get_five(who);folders=[v['folder'] for v in parts];_,m=index(folders,'development',variants)
        per_id={a['id']:a for a in m['attempts']}
        trials={t['id']:t for t in read(OUT/('dev-'+who+'.json'))['trials']}
        results=rawrows((OUT/('dev-'+who+'.json')).with_suffix('.results.jsonl'))
        if (OUT/('extra-'+who+'.results.jsonl')).exists(): results+=rawrows(OUT/('extra-'+who+'.results.jsonl'))
        assert len(results)==len({(r['trial'],r['variant']) for r in results})
        allrows=[]
        for r in results:
            rid=r['trial'];t=trials[rid];a=per_id[rid];assert a['round']<=2
            o=t['start'];ms=lambda p:(t[p]-o)*1000
            ent=ms('enter'); end=ms('reveal' if a['trialKind']=='heng-covered-entry' else 'cover')
            target=t['expected'];left=target=='衡印';trans=r['labTransitions'];obs=a['jointObservationRows']
            def ranges(x,y):return chunks(obs,trans,x,y,o,left)
            def initial(x):
                prev=ranges(x-.01,x)
                return prev[0][2] if prev else None
            early=[e for e in r['recognized'] if e['milliseconds']<ent-.051]
            on=[e for e in r['recognized'] if ent-.051<=e['milliseconds']<end-.051]
            last_label=next((e['key'] for e in reversed(trans) if e['milliseconds']<ent),'')
            at_cue=chunks(obs,trans,ent,ent+.001,o,last_label=='衡印') if last_label else []
            active_at_cue=last_label if any(k==last_label for _,_,k in at_cue) else ''
            lo=ms('hold')+300;hi=min(end,ms('hold')+2100)
            hold=hold_stats(ranges(lo,hi),target,initial(lo))
            tr=[e for e in on if e['key']==target]
            strict=bool(on and on[0]['key']==target and not early)
            act=bool(tr or initial(ent)==target or hold['targetMs'])
            lat=round(on[0]['milliseconds']-ent,1) if strict else None
            passed=r.get('targetFirstPassingMs',-1)
            pdelay=round(on[0]['milliseconds']-passed,1) if strict and 0<=passed<=on[0]['milliseconds'] else None
            ex=ms('exit'); release=None
            if target in SEALS and initial(ex)==target:
                off=None
                for b,c,k in ranges(ex,ms('end')):
                    if k is None:break
                    if k==target:off=None
                    elif off is None:off=b
                    if off is not None and c-off>=149.95:release=round(off-ex,1);break
            labs=[j for j in labels['annotations'] if (j['session'],j['trial'],j['attempt'])==(a['session'],a['ordinal'],a['attempt'])]
            allrows.append(dict(id=rid,wearer=who,variant=r['variant'],trial=a['ordinal'],attempt=a['attempt'],round=a['round'],target=a['target'],kind=a['trialKind'],closed=a['terminal']=='trial-complete',
               strict=strict,any=act,early=bool(early),presentAtEntry=initial(ent)==target,activeAtCue=active_at_cue,wrong=[e for e in on if e['key']!=target],
               repeat=max(0,len(tr)-1),hold=hold,passMs=pdelay,cueMs=lat,releaseMs=release,
               skills=[e for e in r['skills'] if ent-.051<=e['milliseconds']<end-.051],human=annotated(labs,a,t,r)))
        actual=sorted({q['variant'] for q in allrows})
        detail[who]=allrows;aggregate[who]={}
        for v in actual:
            rows=[q for q in allrows if q['variant']==v]
            refs=[a for q in rows for a in q['human']]
            neg=[q for q in rows if q['target'] in ('natural-open','fist')]
            aggregate[who][v]=dict(seals={s:summarize([q for q in rows if q['target']==s]) for s in SEALS},
                negativeAttempts=[dict(trial=q['trial'],attempt=q['attempt'],target=q['target'],closed=q['closed'],wrong=len(q['wrong']),skills=q['skills'],activeInStableHold=q['hold']['wrong']) for q in neg],
                covered=[{k:q[k] for k in ('trial','attempt','strict','any','hold','repeat','cueMs','passMs')} for q in rows if q['kind']=='heng-covered-entry'],
                human=refs)
    return aggregate,detail

if __name__=='__main__':
    aggregate,detail=make()
    write(OUT/'development-comparison.json',aggregate)
    write(OUT/'development-attempts.json',detail)
