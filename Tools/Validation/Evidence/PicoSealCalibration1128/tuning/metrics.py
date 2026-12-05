"""Trial-level native metrics. Prompt-to-confirm includes the user's reaction and hand formation."""
from collections import defaultdict
from statistics import median
import json,sys
from pathlib import Path
from native import COMPARATOR,read,write,ROOT
from occlusion import phase_metrics
H,G='衡印','规印'
def score(plan,idx,output):
    trials={t['id']:t for t in plan['trials']}; attempts={r['id']:r for r in idx['attempts']}
    if len(output)!=len(trials)*len(plan['variants']) or len({(r['trial'],r['variant']) for r in output})!=len(output):
        raise ValueError('Missing or duplicate variant/attempt')
    detailed=[]; aggregate={}
    for r in output:
        t=trials[r['trial']]; a=attempts[t['id']]
        enter=(t['enter']-t['start'])*1000; hold=(t['hold']-t['start'])*1000; end=(t['nearMiss']-t['start'])*1000; leave=(t['exit']-t['start'])*1000
        # Rounded Unity event timestamps have a 0.05 ms half-unit.
        ev=[e for e in r['confirmed'] if enter-.051<=e['milliseconds']<end-.051]
        pre=[e['key'] for e in r['confirmed'] if e['milliseconds']<enter-.051]
        target=t['expected']; episode=phase_metrics(r,t,a)
        primary=episode['primaryEndMs']
        all_correct=[e['milliseconds'] for e in ev if e['key']==target]
        correct=[ms for ms in all_correct if ms<primary-.051]
        if a['archetype']!='visible' and '衡印' in pre:correct=[]
        
        false=[e['key'] for e in ev if e['key']!=target]
        def onset(key):
            v=[e['milliseconds'] for e in r[key] if e['key']==target and enter-.051<=e['milliseconds']<primary-.051]
            return round(v[0]-enter,1) if v else None
        vals=[p['firstPassingMs'] for p in r['heng'][1:3] if p['firstPassingMs']>=0]
        nearEvents=[e['key'] for e in r['confirmed'] if end-.051<=e['milliseconds']<leave-.051]
        nearStateMs=0
        # Count measured display-state exposure only while a usable left sample remains current.
        # Timers in the original game use the underlying observedAt rather than the playback row time.
        transitions=iter(r['labTransitions']);pending=next(transitions,None);state=''
        observations=a['jointObservationRows']
        for j,row in enumerate(observations):
            ms=row[0]
            while pending is not None and pending['milliseconds']<=ms+.051:
                state=pending['key'];pending=next(transitions,None)
            if state!=H or row[1]<0:continue
            obs_expiry=(row[3]-t['start'])*1000+120.
            next_ms=observations[j+1][0] if j+1<len(observations) else ms
            nearStateMs+=max(0,min(leave,obs_expiry,next_ms)-max(end,ms))
        detailed.append(dict(id=t['id'],variant=r['variant'],round=a['round'],trial=a['ordinal'],rep=a['repetition'],
            terminal=a['terminal'],attempt=a['attempt'],target=a['target'],trialKind=a['trialKind'],occlusion=episode,enterShown=a['enterShown'],
            frames=r['frames'],freshLeft=r['left'],freshPair=r['pair'],right=r['right'],
            intentFrames=sum(p['frames'] for p in r['heng'][1:3]),intentFreshLeft=sum(p['freshLeft'] for p in r['heng'][1:3]),
            hit=bool(correct),wrong=false,nearMissEvents=nearEvents,nearMissHengStateMs=round(nearStateMs,1),duplicate=max(0,len(all_correct)-1),premature=pre,
            feedbackMs=onset('confirmed') if correct else None,labMs=onset('recognized'),
            crossedBeforeHold=bool(correct and correct[0]<hold),
            firstHengPassingFromCueMs=round(min(vals)-enter,1) if vals else None,
            waitingAfterFirstPassMs=round(correct[0]-min(vals),1) if target==H and correct and vals else None,
            skills=r['skills'],phaseHeng=r['heng']))
    for variant in plan['variants']:
        eligible=[q for q in detailed if q['variant']==variant and q['enterShown']]
        from collections import Counter
        challenges={}
        for kind in ('visible','visible-then-cover','covered-onset'):
            group=[q for q in eligible if q['target']==H and q['occlusion']['archetype']==kind]
            occ=[q['occlusion'] for q in group]
            den=[q for q in occ if q.get('continuationEligible')]
            challenges[kind]={'promptedAttempts':len(group),'completedAttempts':sum(q['terminal']=='trial-complete' for q in group),
                'primaryHits':sum(q['hit'] for q in group),'primaryMisses':sum(not q['hit'] for q in group),
                'outcomes':dict(Counter(x['classification'] for x in occ)),
                'firstHitMaskAtConfirmation':dict(Counter((x['measuredHandsAtFirstConfirmation'] or {}).get('left','no-sample') for x in occ if x['initialConfirmedMs'] is not None)),
                'observedCoverByHand':{side:dict(Counter(q.get('observedDuringCover',{}).get(side,'no-cover-prompt') for q in occ)) for side in ('left','right')},
                'continuationEligible':len(den),'continuationOutcomes':dict(Counter(x.get('continuation') for x in den)),
                'revealOnly':sum(x['classification']=='first-after-reveal' for x in occ)}
        counts={}
        for label in sorted({q['target'] for q in eligible}):
            x=[q for q in eligible if q['target']==label]
            times=[q['feedbackMs'] for q in x if q['hit']]
            counts[label]={'attempts':len(x),'completed':sum(q['terminal']=='trial-complete' for q in x),
                'hits':len(times),'misses':len(x)-len(times) if label not in ('natural-open','fist') else None,
                'wrongTrials':sum(bool(q['wrong']) for q in x),'duplicate':sum(q['duplicate'] for q in x),
                'zeroIntentFrames':sum(not q['intentFrames'] for q in x),'noFreshLeftInIntent':sum(not q['intentFreshLeft'] for q in x),
                'latenciesMs':times,'medianMs':median(times) if times else None}
        aggregate[variant]={'targets':counts,'hengByTask':challenges,'otherTrialsWithHeng':sum(H in q['wrong'] for q in eligible if q['target']!=H),
            'nearMissObservedHengMs':sum(q['nearMissHengStateMs'] for q in eligible),'nearMissNewHeng':sum(H in q['nearMissEvents'] for q in eligible),'neutralTrialsWithHeng':sum(H in q['premature'] for q in detailed if q['variant']==variant),
            'hengTrialsWithWrongSeal':sum(bool(q['wrong']) for q in eligible if q['target']==H),
            'allSkills':{k:sum(e['key']==k for q in eligible for e in q['skills']) for k in sorted({e['key'] for q in eligible for e in q['skills']})}}
    complete=all({q['rep'] for q in detailed if q['variant']=='baseline' and q['trialKind']=='standard' and q['target']==name and q['round']==roundno and q['terminal']=='trial-complete'}=={1,2}
        for name in (H,G,'律印','natural-open','fist') for roundno in (1,2))
    complete=complete and not idx['noCompletedAttempt']
    if any(t['split']=='holdout' for t in plan['trials']):
        return {'variants':aggregate,'attempts':detailed,'unstarted':idx['unstarted'],'evaluationOnly':True}
    def rank(v):
        info=aggregate[v];h=info['targets'].get(H,{}); g=info['targets'].get(G,{})
        return (info['otherTrialsWithHeng']+info['neutralTrialsWithHeng']+info['nearMissNewHeng'],info['hengTrialsWithWrongSeal'],
            -g.get('hits',0),-h.get('hits',0),h.get('duplicate',0),h['medianMs'] if h.get('medianMs') is not None else 1e30)
    # Same data/clock for paired variants. A new option must not lose a previously correct attempt
    # or introduce an erroneous/duplicated event on any attempt (including the neutral cue).
    base={q['id']:q for q in detailed if q['variant']=='baseline'}
    safe=['baseline']
    from collections import Counter
    for v in plan['variants']:
        if v in ('baseline',COMPARATOR):continue
        safe_v=True
        for q in detailed:
            if q['variant']!=v:continue
            prev=base[q['id']]
            if (prev['occlusion'].get('continuation')=='retained-through-cover' and q['occlusion'].get('continuation')!='retained-through-cover') or (prev['hit'] and not q['hit']) or Counter(q['wrong'])-Counter(prev['wrong']) or Counter(q['premature'])-Counter(prev['premature']) or Counter(q['nearMissEvents'])-Counter(prev['nearMissEvents']) or q['nearMissHengStateMs']>prev['nearMissHengStateMs']+.051 or q['duplicate']>prev['duplicate']:
                safe_v=False;break
        if safe_v:safe.append(v)
    chosen=min(safe,key=rank)
    if rank(chosen)[:-1]==rank('baseline')[:-1] and rank('baseline')[-1]-rank(chosen)[-1]<25:
        chosen='baseline'
    return {'variants':aggregate,'attempts':detailed,'unstarted':idx['unstarted'],'incompleteDevelopment':not complete,
            'safe':safe,'recommended':chosen}
def main():
    [name]=sys.argv[1:];p=ROOT/(name+'.json')
    r=score(read(p),read(p.with_suffix('.index.json')),[json.loads(l) for l in p.with_suffix('.results.jsonl').read_text(encoding='utf-8-sig').splitlines()])
    write(p.with_suffix('.metrics.json'),r);print(r.get('recommended','frozen holdout evaluation'),len(r['attempts']))
if __name__=='__main__':main()
