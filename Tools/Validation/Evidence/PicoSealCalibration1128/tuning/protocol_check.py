"""Exercise ingestion + actual Unity matcher + trial metrics with fabricated journal/phase data (never part of a device score)."""
import json,sys
from pathlib import Path
from native import ROOT,REPO,write,index
def prepare():
    s=REPO/'Library/SealCalibration1128/ProtocolFixture'
    s.mkdir(parents=True,exist_ok=True)
    targets=['衡印','衡印','fist','natural-open','规印']
    splits=['development']*4+['holdout']
    entries=[dict(target=k,split=splits[j],round=1 if j<4 else 3,repetition=2 if j==0 else 1) for j,k in enumerate(targets)]
    write(s/'session.json',dict(platform='Android',package='com.narutovr.pico.sealcapture',device='synthetic-check-only',trials=entries))
    src=next((REPO/'Library/SealCalibration1128/Inputs').glob('hands-20261128-101012*.jsonl'))
    source=[json.loads(l) for l in src.read_text(encoding='utf-8-sig').splitlines()]
    events=[]
    for i in range(5):
        if i==3:continue # Scheduled, never shown
        k=splits[i]; goal=targets[i]; name=f'trial-{i}.jsonl'
        def event(action,time,phase,rows=0):
            events.append(dict(trial=i+1,round=entries[i]['round'],attempt=1,target=goal,split=k,action=action,phase=phase,time=time,file=name,rows=rows))
        event('trial-start',10,'Neutral')
        phases=('Neutral','Enter','Hold','Cover','Reveal','NearMiss','Exit') if i==0 else ('Neutral','Enter','Hold','Exit')
        for j,phase in enumerate(phases):event('cue',10+1.*j,phase)
        if i==4:
            # Absent C raw path deliberately trips index if development reads blind samples.
            event('trial-complete',14,'Exit');continue
        rows=[]
        if i!=1:
            for j in range(len(phases)*20):
                import copy
                f=copy.deepcopy(source[j]);phase=phases[j//20]
                f['source']='artificial-protocol-selftest';f['label']=phase;f['time']=10+j*.05+.01
                for side in ['left','right']:
                    h=f[side];h['observedAt']=f['time'];h['version']=j+1
                    if phase in ('Neutral','NearMiss','Exit') or i==2:
                        h.update(tracked=False,highConfidence=False,fresh=False,wristPosesValid=False)
                        h['jointValid']=[False]*26;h['fingerConfidence']=[False]*5
                    if phase=='Cover' and side=='left':
                        h['jointValid'][5]=False;h['highConfidence']=False;h['fingerConfidence'][0]=False
                rows.append(f)
        (s/name).write_text(''.join(json.dumps(f,ensure_ascii=False)+'\n' for f in rows),encoding='utf8')
        event('trial-complete' if i!=2 else 'aborted-pause',10+len(phases),'Exit',len(rows))
    (s/'events.jsonl').write_text(''.join(json.dumps(r,ensure_ascii=False)+'\n' for r in events),encoding='utf8')
    plan,meta=index([s],'development',['baseline','heng-hold110'],allow_fixture=True)
    assert len(plan['trials'])==3 and len(meta['unstarted'])==1
    write(ROOT/'fixture.json',plan);write(ROOT/'fixture.index.json',meta)
def verify():
    from metrics import score
    from native import read
    results=[json.loads(l) for l in (ROOT/'fixture.results.jsonl').read_text(encoding='utf-8-sig').splitlines()]
    metrics=score(read(ROOT/'fixture.json'),read(ROOT/'fixture.index.json'),results)
    q=metrics['variants']['baseline']['targets']
    assert q['衡印']['attempts']==2 and q['衡印']['hits']==1 and q['衡印']['misses']==1 and q['衡印']['zeroIntentFrames']==1
    assert q['fist']['attempts']==1 and q['fist']['noFreshLeftInIntent']==1 and q['fist']['wrongTrials']==0
    d=next(q for q in metrics['attempts'] if q['variant']=='baseline' and q['hit'])
    assert d['phaseHeng'][3]['partialLeft']==20 and d['duplicate']==0 and not d['nearMissEvents']
    assert len(metrics['unstarted'])==1 and metrics['incompleteDevelopment']
    write(ROOT/'fixture.checks.json',{'synthetic':True,'assertions':['C raw absent, not accessed','empty full trial counted as miss','aborted/no tracking distinguished','unpresented trial separate','20 masked left-thumb observations in Cover only','no repeated confirmation','incomplete development cannot freeze'],'trialsByTarget':q})
if __name__=='__main__':
    (prepare if sys.argv[1]=='prepare' else verify)()
