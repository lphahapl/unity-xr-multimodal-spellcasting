"""Synthetic exercise of the installed-v1 and proposed-v2 replay endpoints. No device I/O."""
import copy,json,sys
from native import ROOT,REPO,COMPARATOR,index,write,read
from metrics import score

DUR={'Neutral':.45,'Enter':.45,'Hold':.45,'Cover':.45,'Reveal':.45,'NearMiss':.45,'Exit':.45,
     'PreCover':.45,'CoveredEnter':.45,'CoveredHold':.45}
def build():
    contract=read(ROOT.parent/'capture/export-contract.json')
    assert contract['version']==2 and contract['expectedDefault']['trials']==33
    cold_phases=contract['addedTrial']['orderedPhases']
    directory=REPO/'Library/SealCalibration1128/ProtocolV2Fixture'
    directory.mkdir(parents=True,exist_ok=True)
    src=REPO/'Library/SealCalibration1128/Inputs'
    def first(stamp):return json.loads(next(src.glob('hands-'+stamp+'*.jsonl')).read_text(encoding='utf-8-sig').splitlines()[20])
    shape={k:first(v) for k,v in [('衡印','20261128-101012'),('规印','20261128-091651'),('律印','20261029-111525'),('relaxed','20261029-110658')]}
    entries=[];events=[]
    for rd in (1,2,3):
        for rep,target in [(rep,target) for rep in (1,2) for target in ('律印','规印','衡印','fist','natural-open')]+[(3,'衡印')]:
            cold=rep==3
            sustained=rep==2 and target=='衡印'
            kind='heng-covered-entry' if cold else 'standard'
            ph=cold_phases if cold else ['Neutral','Enter','Hold','Cover','Reveal','NearMiss','Exit'] if sustained else ['Neutral','Enter','Hold','Exit']
            tr=dict(round=rd,repetition=rep,target=target,trialKind=kind,split='holdout' if rd==3 else 'development')
            entries.append(tr); tid=len(entries); start=tid*10.; clock=start; rows=[]
            name=f'trial-{tid}.jsonl'
            def mark(action,t,phase):
                events.append(dict(tr,trial=tid,attempt=1,file=name,time=t,phase=phase,rows=len(rows),action=action))
            mark('trial-start',clock,'Neutral')
            for phase in ph:
                mark('cue',clock,phase)
                for j in range(9):
                    t=clock+.005+j*.05
                    want=phase in ('Enter','Hold','Cover','CoveredEnter','CoveredHold','Reveal')
                    f=copy.deepcopy(shape[target if target in shape and want else 'relaxed'])
                    f['source']='artificial-v2-selftest'; f['time']=t
                    for side in ['left','right']:
                        h=f[side];h['version']=tid*100+len(rows);h['observedAt']=t
                        h['xrProviderSampleState']=1
                        if phase in ('PreCover','CoveredEnter','CoveredHold','Cover'):
                            if side=='left':
                                joint=7 if rd==2 and cold else 5
                                h['jointValid'][joint]=False;h['fingerConfidence'][1 if joint==7 else 0]=False;h['highConfidence']=False
                            if rd==3 and cold and side=='right':
                                h.update(tracked=False,highConfidence=False,fresh=False,xrProviderSampleState=3);h['jointValid']=[False]*26
                        mask=sum(1<<i for i,v in enumerate(h['jointValid']) if v)
                        h['xrJointPoseValidMask']=mask;h['xrJointLayoutKnownMask']=h['xrJointInLayoutMask']=(1<<26)-1
                        h['xrJointTrackingState']=[34 if ok else 0 for ok in h['jointValid']] if h['xrProviderSampleState']==1 else []
                    rows.append(f)
                clock+=DUR[phase];mark('phase-end',clock-.001,phase)
            (directory/name).write_text(''.join(json.dumps(f,ensure_ascii=False,separators=(',',':'))+'\n' for f in rows),encoding='utf8')
            mark('trial-complete',clock,ph[-1])
    write(directory/'session.json',dict(platform='Android',device='synthetic-check-only',package='com.narutovr.pico.sealcapture',protocolVersion=2,trials=entries))
    (directory/'events.jsonl').write_text(''.join(json.dumps(e,ensure_ascii=False)+'\n' for e in events),encoding='utf8')
    for split in ['development','holdout']:
        plan,meta=index([directory],split,[COMPARATOR,'baseline','heng-hold110'],allow_fixture=True)
        assert len(plan['trials'])==(22 if split=='development' else 11) and not meta['unstarted']
        assert len({p['file'] for p in plan['trials']})==len(plan['trials'])
        write(ROOT/('fixture-v2-'+split+'.json'),plan);write(ROOT/('fixture-v2-'+split+'.index.json'),meta)
def check():
    validation={}
    for split in ['development','holdout']:
        base=ROOT/('fixture-v2-'+split+'.json')
        result=score(read(base),read(base.with_suffix('.index.json')),[json.loads(x) for x in base.with_suffix('.results.jsonl').read_text(encoding='utf-8-sig').splitlines()])
        groups=result['variants']['baseline']['hengByTask'];cold=groups['covered-onset']; keep=groups['visible-then-cover']
        assert COMPARATOR in result['variants'];assert COMPARATOR not in result.get('safe',[])
        if split=='development':
            assert cold['promptedAttempts']==2 and cold['primaryHits']==1 and cold['revealOnly']==1,cold
            assert cold['firstHitMaskAtConfirmation']=={'tip-missing':1},cold
            assert keep['continuationEligible']==2 and keep['continuationOutcomes']=={'retained-through-cover':2},keep
            assert groups['visible']['promptedAttempts']==2
            assert not result['incompleteDevelopment']
            assert result['variants'][COMPARATOR]['targets']['衡印']['hits']<result['variants']['baseline']['targets']['衡印']['hits']
        else:
            assert result['evaluationOnly'] and 'recommended' not in result
            assert cold['primaryHits']==1 and keep['continuationEligible']==1
            assert cold['observedCoverByHand']['right']=={'no-current-hand-observation':1},cold
        validation[split]=dict(rows=len(result['attempts']),groups=groups,comparison={v:result['variants'][v]['targets']['衡印'] for v in result['variants']})
    write(ROOT/'fixture-v2.checks.json',dict(synthetic=True,validation=validation))
if __name__=='__main__':
    (build if sys.argv[1]=='prepare' else check)()
