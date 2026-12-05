"""Artificial quality/holdout regressions. No participant input or device is used."""
import copy,json,sys
from pathlib import Path
from unittest.mock import patch
import wearers
from native import ROOT,REPO,read,write,index
from occlusion import samples
from motion import measure
from wearer_quality import quality
def main():
    d=ROOT/'ju-zhun'
    base=next(x for x in read(d/'cal-inputs.json')['inputs'] if x['id']=='ju-latest')
    template=json.loads(Path(base['file']).open(encoding='utf-8-sig').readline())
    def obs(t,v,delta=0):
        r=copy.deepcopy(template);r['time']=t
        for side in ('left','right'):
            r[side]['version']=v;r[side]['observedAt']=t
            for j in (5,10,15,20,25):r[side]['joints'][j]['position']['y']+=delta
        return r
    raw=[obs(i/50,i) for i in range(226)]
    t=dict(id='fixture.1.1',expected='矩印',start=0,enter=.5,hold=1.,exit=3.4,end=4.5,cover=3.4,reveal=3.4,nearMiss=3.4)
    a=dict(id=t['id'],target='矩印',trialKind='standard',repetition=1,round=1,ordinal=1,attempt=1,enterShown=True,terminal='trial-complete',
           cues=[('Neutral',0),('Enter',.5),('Hold',1.),('Exit',3.4)],jointObservationRows=samples(raw,0))
    def edges(seq):return [dict(milliseconds=ms,key=k) for ms,k in seq]
    def run(seq,rs=raw,first=505):
        x=edges(seq);r=dict(variant='five-baseline',labTransitions=x,recognized=[q for q in x if q['key']],confirmed=[],skills=[],targetFirstPassingMs=first)
        return quality(t,dict(a,jointObservationRows=samples(rs,0)),r,rs)
    ok=run([(600,'矩印'),(3520,'')])
    assert ok['hold']['pass'] and ok['hold']['stableFraction']==1 and ok['releaseMs']==120 and ok['freshPassingToFirstMs']==95
    loss=run([(600,'矩印'),(1800,''),(1970,'矩印'),(3520,'')])
    assert loss['hold']['lossMs']==[170] and loss['hold']['losses150']==1 and loss['hold']['returnsAfterObservedLoss']==1 and loss['duplicateLab']==1
    wrong=run([(550,'规印'),(600,'矩印'),(3520,'')]);assert not wrong['labFirstCorrect'] and wrong['wrongEvents']
    gap=run([(600,'矩印'),(3520,'')],[f for f in raw if not 1.4<=f['time']<=1.8])
    assert gap['hold']['unknownMs']>150 and not gap['hold']['pass'] and gap['hold']['losses150']==0
    blank=run([],[],-1);assert not blank['labFirstCorrect'] and blank['hold']['observableMs']==0 and blank['release']=='unobservable-at-exit'
    assert run([(600,'矩印')])['release']=='right-censored'
    def oscillate(dt):
        return [obs(i*dt,i,(i*dt%1.)*.02) for i in range(int(.9/dt))]
    m1=measure(oscillate(.02));m2=measure(oscillate(.04))
    p1=m1['sides']['left'];p2=m2['sides']['left']
    assert abs(p1['localTipPalmWidthsPerSecond']['p50']-p2['localTipPalmWidthsPerSecond']['p50'])<.002
    assert p2['localTipStepPalmWidths']['p50']>1.9*p1['localTipStepPalmWidths']['p50'] and len(p1['perTipDeviationFromMedianPalmWidths'])==5
    assert wearers.group_for('dev')=={'P01':['development'],'P02':['development']}
    assert wearers.group_for('held')=={'P01':['holdout'],'P02':['holdout'],'P03':['development','holdout']}
    class NoHeld(Exception):pass
    # A blocked held replay must never inspect raw data.
    with patch.object(wearers,'OUT',REPO/'Library/SealCalibration1128/BlindVerification/nonexistent-test-dir'),patch.object(wearers,'get_five',side_effect=NoHeld()):
        try:wearers.run('held')
        except ValueError as e:assert 'freeze' in str(e)
        else:raise AssertionError('unsealed holdout admitted')
    from wearer_negatives import intervals
    seg=dict(start=3,end=4,observationStatus="as-cued",eligibleNegative=True,eligibleInterval=[3.1,3.9],observedAction="separated-fists",intendedExternalAction="separated-fists")
    assert len(intervals(dict(holdSegments=[seg,dict(seg,observationStatus="unknown"),dict(seg,eligibleNegative=False)])))==1
    receipt={'synthetic':True,'constant':ok['hold'],'singleDrop':loss['hold'],'unknown':gap['hold'],'releaseMs':ok['releaseMs'],
             'empty':blank['hold'],'sampleRatesComparable':True,'blindRouting':True}
    fixture=REPO/'Library/SealCalibration1128/ProtocolV2Fixture'
    p,m=index([fixture],'development',['baseline','five-baseline'],allow_fixture=True)
    keep=[q for q in p['trials'] if q['expected']=='衡印'][:3]
    for q in keep:q['measureTarget']=True
    p['trials']=keep
    out=ROOT/'ju-zhun/quality-fixture.json'
    rr=wearers.run_engine(p,out)
    measured=wearers.score_person(p,[x for x in m['attempts'] if x['id'] in {t['id'] for t in keep}],rr)
    assert len(measured['attempts'])==6 and any(q['freshPassingToFirstMs'] is not None for q in measured['attempts'])
    receipt['runtimeTrialVariants']=len(rr);receipt['runtimeRowsWithFreshDelay']=sum(q['freshPassingToFirstMs'] is not None for q in measured['attempts'])
    write(ROOT/'ju-zhun/wearer-checks.json',receipt)
    print('PASS synthetic duration, release, gaps, jitter, blind routing and real-engine fixture')
if __name__=='__main__':main()
