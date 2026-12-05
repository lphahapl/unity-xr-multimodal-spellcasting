"""Per-attempt observations and distinct onset, continuation and recovery endpoints."""
from bisect import bisect_right
from collections import Counter

H='衡印'
TIPS=(5,10,15,20,25)
# Projection of the application's recorded joint-valid mask; a camera occluder is not directly measured.
def samples(raw,start):
    out=[]
    for f in raw:
        row=[round((f['time']-start)*1000,3)]
        for side in ('left','right'):
            h=f[side]
            age=f['time']-h['observedAt']
            current=h['connected'] and h['tracked'] and h['fresh'] and 0<=age<=.12
            bits=sum((1<<j) for j,ok in enumerate(h['jointValid']) if ok) if current else -1
            row.extend((bits,h['version'],h['observedAt']))
        for side in ('left','right'):
            h=f[side]
            state=h.get('xrProviderSampleState',-1)
            flags=h.get('xrJointTrackingState',[])
            hi=sum(1<<j for j,flag in enumerate(flags) if flag&32) if state==1 and len(flags)==26 else -1
            row.extend((state,h.get('xrJointPoseValidMask',-1),hi,h.get('xrJointLayoutKnownMask',-1),h.get('xrJointInLayoutMask',-1)))
        out.append(row)
    return out

def _quality(rows,start,end):
    selected=[r for r in rows if start<=r[0]<end]
    stats={}
    for k,side in [(1,'left'),(4,'right')]:
        seen=set(); misses=Counter(); unavailable=partial=0
        for row in selected:
            bits,ver,stamp=row[k:k+3]
            if bits<0:
                unavailable+=1
                continue
            if (ver,stamp) in seen:continue
            seen.add((ver,stamp))
            missing=[tip for tip in TIPS if not bits & 1<<tip]
            partial+=bool(missing)
            misses.update(j for j in range(26) if not bits & 1<<j)
        off=7 if side=='left' else 12
        states=Counter(r[off] if len(r)>off else -1 for r in selected)
        direct=[r for r in selected if len(r)>off+4 and r[off]==1 and r[off+1]>=0]
        reported={str(j):sum(bool(r[off+2]&1<<j) for r in direct if r[off+2]>=0) for j in TIPS}
        stats[side]=dict(providerStateRows=dict(states),providerFreshRows=len(direct),highFidelityTipRows=reported if direct else {},
            currentDistinct=len(seen),noCurrentRows=unavailable,tipLossObservations=partial,
            missingByJoint=dict(misses),observedTipLoss=bool(partial))
    return dict(rows=len(selected),**stats)

def phase_metrics(result,trial,index_row):
    """All time boundaries are journal cue times. Feedback events use the same app clock."""
    origin=trial['start']
    ms=lambda t:(t-origin)*1000
    start,enter,cover,reveal,end,leave=map(ms,(origin,trial['enter'],trial['cover'],trial['reveal'],trial['nearMiss'],trial['exit']))
    rows=index_row['jointObservationRows'];times=[r[0] for r in rows]
    phases=index_row['cues']
    limits={k:(ms(t),ms(phases[i+1][1]) if i+1<len(phases) else ms(trial['end'])) for i,(k,t) in enumerate(phases)}
    quality={k:_quality(rows,a,b) for k,(a,b) in limits.items()}
    archetype=index_row['archetype']
    stop= reveal if archetype=='covered-onset' else cover if archetype=='visible-then-cover' else end
    events=[e for e in result['confirmed'] if e['key']==H]
    def inside(lo,hi):return [e['milliseconds'] for e in events if lo-.051<=e['milliseconds']<hi-.051]
    early=inside(start,enter); initial=inside(enter,stop)
    late=inside(reveal,end) if 'Reveal' in limits else []
    transitions=result['labTransitions']
    def state_before(at):
        earlier=[e for e in transitions if e['milliseconds']<at-.051]
        return earlier[-1]['key'] if earlier else ''
    def sample_at(stamp):
        j=bisect_right(times,stamp+.051)-1
        if j<0 or stamp-times[j]>120.05:return None
        r=rows[j]
        return {side:('no-current-hand' if r[k]<0 else 'tip-missing' if any(not r[k] & 1<<tip for tip in TIPS) else 'tips-valid')
            for k,side in [(1,'left'),(4,'right')]}
    if not index_row['enterShown']:classification='entry-cue-not-shown'
    elif early:classification='confirmed-before-entry-cue'
    elif initial:classification='confirmed-before-reveal' if archetype=='covered-onset' else 'confirmed-before-cover' if archetype=='visible-then-cover' else 'visible-confirmed'
    elif archetype=='visible-then-cover' and inside(cover,reveal):classification='first-during-cover'
    elif late:classification='first-after-reveal'
    else:classification='miss'
    onset_ms=initial[0] if initial and not early else None
    result_fields=dict(archetype=archetype,intendedCover=archetype in ('covered-onset','visible-then-cover'),
        phaseQuality=quality,classification=classification,measuredHandsAtFirstConfirmation=sample_at(onset_ms) if onset_ms is not None else None,
        initialConfirmedMs=onset_ms,afterRevealFirstMs=(late[0]-reveal) if classification=='first-after-reveal' else None,
        coverFirstMs=(inside(cover,reveal)[0]-cover) if classification=='first-during-cover' else None,
        primaryStartMs=enter,primaryEndMs=stop)
    if archetype in ('visible-then-cover','covered-onset'):
        challenge=('Cover',) if archetype=='visible-then-cover' else ('PreCover','CoveredEnter','CoveredHold')
        before_phase='Hold' if archetype=='visible-then-cover' else 'Neutral'
        baseline=quality.get(before_phase,{})
        changes={}
        for side in ('left','right'):
            phases=[quality[k][side] for k in challenge if k in quality]
            some=any(phase['observedTipLoss'] for phase in phases)
            prev=baseline.get(side,{})
            if not sum(phase['currentDistinct'] for phase in phases): status='no-current-hand-observation'
            elif some and prev.get('currentDistinct') and not prev.get('observedTipLoss'):status='clear-then-tip-loss'
            elif some:status='tip-loss-observed-baseline-also-missing-or-unknown'
            else:status='no-tip-loss-on-observed-samples'
            changes[side]=status
        result_fields['observedDuringCover']=changes
    if archetype=='visible-then-cover':
        before=[r for r in rows if r[0]<cover and r[1]>=0]
        eligible=bool(initial and state_before(cover)==H and before and cover-before[-1][0]<=120.05)
        while_covered=[r for r in rows if cover<=r[0]<reveal]
        # Absence of an exit message during a gap does not establish continuation.
        timeline=[cover]+[r[0] for r in while_covered]+[reveal]
        observable=bool(while_covered and all(r[1]>=0 and r[0]-1000*(r[3]-origin)<=120.05 for r in while_covered) and
            all(b-a<=120.05 for a,b in zip(timeline,timeline[1:])))
        drop=any(e['key']!=H and cover-.051<=e['milliseconds']<reveal-.051 for e in transitions)
        if not eligible:verdict='not-established-before-cover'
        elif drop:verdict='lost-while-covered'
        elif 'Reveal' not in limits or not observable:verdict='incomplete-observations'
        else:verdict='retained-through-cover'
        result_fields.update(continuationEligible=eligible,continuation=verdict,reconfirmedDuringCover=len(inside(cover,reveal)))
    return result_fields
