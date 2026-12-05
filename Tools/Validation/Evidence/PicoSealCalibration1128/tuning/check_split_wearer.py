"""Verify real R2 prefix counters and the split receipt contract. The child and its clocks are synthetic."""
import json,tempfile,copy
from pathlib import Path
from unittest.mock import patch
from native import ROOT,REPO,read,write,sha,index
import wearers
from wearer_segments import inspect_segment,tag,conditions,tracking_counts
from wearer_quality import aggregate
def dump_events(path,events):path.write_text('\n'.join(json.dumps(e,ensure_ascii=False) for e in events)+'\n',encoding='utf8')
def audit_parent():
    receipt=read(ROOT.parent/'capture/evidence/R3/p01-baseline.json')
    folder=REPO/receipt['snapshot']/receipt['sessionId']
    parts=inspect_segment(folder);assert parts['closed']=={1,2,3} and set(parts['starts'])=={(i,1) for i in range(1,5)}
    expected={x['file']:x['sha256'] for x in receipt['files']}
    p,m=index([folder],'development',['five-baseline'])
    data=[]
    for a in m['attempts']:
        assert a['ordinal']<=4 and a['round']==1
        tag(a,parts,folder.name,0);file=Path(a['rawFile']);assert sha(file)==expected[file.name]
        q=tracking_counts(wearers.rawrows(file),a['cueImages'])
        assert all(q['trial'][k]==sum(v[k] for v in q['phases'].values()) for k in ('rows','left','right','both'))
        data.append(dict(id=a['id'],trial=a['ordinal'],target=a['target'],attempt=a['attempt'],terminal=a['terminal'],condition=a['promptCondition'],tracking=q))
    assert [x['tracking']['trial']['rows'] for x in data]==[352,396,321,30]
    assert [x['tracking']['phases']['Exit']['both'] for x in data[:3]]==[81,81,81]
    assert data[3]['tracking']['phases']['Enter']['rows']==0
    return folder,data
def main():
    folder,real=audit_parent()
    private=REPO/'Library/SealCalibration1128';checklist=[]
    with tempfile.TemporaryDirectory(prefix='segmented-replay-check-',dir=private) as tmp:
        root=Path(tmp);sid=folder.name;cid='native-20000101-000000-12345678';idx=root/'Index';(idx/'receipts').mkdir(parents=True)
        old=root/'Five'/sid;child=root/'Five'/cid;old.mkdir(parents=True);child.mkdir()
        for f in ('session.json','events.jsonl'):(old/f).write_bytes((folder/f).read_bytes())
        oldheads=read(old/'session.json');newheads={**oldheads,'appVersion':'1.2.0','build':'synthetic-adapter-check','device':'synthetic-check-only'}
        write(child/'session.json',newheads)
        # Only physical clock and metadata are used. Deliberately omit all C frame files.
        ev=[]
        for n in range(4,46):
            spec=newheads['trials'][n-1];base=dict(trial=n,attempt=2 if n==4 else 1,**spec,file=f'trial-{n}.jsonl',rows=0)
            names=['Neutral','PreCover','CoveredEnter','CoveredHold','Reveal','Exit'] if spec['trialKind']=='heng-covered-entry' else (
                ['Neutral','Enter','Hold','Cover','Reveal','NearMiss','Exit'] if spec['target']=='衡印' and spec['repetition']==2 else ['Neutral','Enter','Hold','Exit'])
            seconds=(n-4)*10
            ev.append(dict(base,action='trial-start',time=seconds))
            for i,phase in enumerate(names):
                img=spec['target'] in wearers.SEALS and phase in ('Enter','Hold','CoveredEnter','CoveredHold','Reveal')
                ev.append(dict(base,action='cue',phase=phase,time=seconds+i+.1,guideKey='SealCaptureGuide/test' if img else '',guideVisible=img))
            ev.append(dict(base,action='trial-complete',time=seconds+len(names)+.1))
            if spec['split']=='development':(child/base['file']).write_text('',encoding='utf8')
        ev.append(dict(trial=0,attempt=0,action='session-complete',time=450));dump_events(child/'events.jsonl',ev)
        ticket=dict(wearer='P01',parentSessionId=sid,parentAppVersion='1.1.0',seed=oldheads['seed'],completed=3,firstTrial=4,previousAttempts=1,
                    parentManifestSha256=sha(old/'session.json'),parentEventsSha256=sha(old/'events.jsonl'))
        write(child/'segment.json',ticket)
        binding=dict(wearer='P01',role='five',sessionId=sid);write(idx/(sid+'.json'),binding)
        claims=[dict(sessionId=f.name,appVersion=version,completedTrials=ns,sessionSha256=sha(f/'session.json'),eventsSha256=sha(f/'events.jsonl')) for f,version,ns in [(old,'1.1.0',[1,2,3]),(child,'1.2.0',list(range(4,46)))]]
        receipt=dict(binding,parts=claims,segmentReceiptVersion=1,sessionEnded=True,all45Closed=True,completedTrials=list(range(1,46)))
        write(idx/'receipts'/(sid+'.json'),receipt)
        with patch.object(wearers,'PRIVATE',root):parts=wearers.get_five('P01')
        assert parts[0]['closed']=={1,2,3} and parts[1]['closed']==set(range(4,46));checklist.append('45 distinct closures in two source journals')
        _,m=index([child],'development',['five-baseline'],allow_fixture=True);assert len(m['attempts'])==27 and not list(child.glob('trial-45.jsonl'))
        assert m['attempts'][0]['attempt']==2
        a=tag(m['attempts'][0],parts[1],sid,1);assert dict(a['cues'])['Enter']<3 and a['promptImageAtEntry']=='hidden'
        positive=tag(next(a for a in m['attempts'] if a['target'] in wearers.SEALS),parts[1],sid,1);assert positive['promptImageAtEntry']=='shown'
        checklist+=['child clock starts again near zero; old clock kept','actual cue image on/off retained','no holdout frame files read']
        sample=dict(id=sid+'.4.1',target='natural-open',kind='standard',enterShown=True,logicalTrialId=sid+'.4',segmentOrder=0,trial=4,round=1,rep=1,attempt=1,physicalSessionId=sid,terminal='aborted-pause',promptCondition='R2 text',promptVersion='1.1.0',promptBuild='old',labFirstCorrect=False,firstFromCueMs=None,rawRows=30,wrongEvents=[],duplicateLab=0,hold=None,freshPassingToFirstMs=None,releaseMs=None,release='unknown')
        second=dict(sample,id=cid+'.4.2',attempt=2,segmentOrder=1,terminal='trial-complete',physicalSessionId=cid,promptCondition='R3 pictorial')
        stats=conditions([second,sample]);assert [(x['firstExposures'],x['retries'],x['completed']) for x in stats]==[(1,0,0),(0,1,1)]
        assert aggregate([sample,second])['natural-open']['firstAttempts']==1;checklist.append('interrupted Enter remains first exposure; no duplicate success')
        # Execute the full development aggregation with synthetic empty poses and two source clocks.
        # Keep all held trial files absent, so accidental reads would fail the test.
        prior_events=[json.loads(l) for l in (old/'events.jsonl').read_text('utf8').splitlines()]
        for e in prior_events:
            e.update(rows=0,leftValid=0,rightValid=0,bothValid=0)
            if e.get('file'):(old/e['file']).write_text('',encoding='utf8')
        dump_events(old/'events.jsonl',prior_events);ticket['parentEventsSha256']=sha(old/'events.jsonl');write(child/'segment.json',ticket)
        claims[0]['eventsSha256']=ticket['parentEventsSha256'];write(idx/'receipts'/(sid+'.json'),receipt)
        def empty_engine(plan,out):
            return [dict(trial=t['id'],variant=v,recognized=[],confirmed=[],skills=[],labTransitions=[],targetFirstPassingMs=-1)
                    for v in plan['variants'] for t in plan['trials']]
        def use_fixture(fs,split,variants):return index(fs,split,variants,allow_fixture=True)
        out=root/'Evaluation';out.mkdir()
        with patch.object(wearers,'PRIVATE',root),patch.object(wearers,'OUT',out),patch.object(wearers,'group_for',return_value={'P01':['development']}),patch.object(wearers,'run_engine',side_effect=empty_engine),patch.object(wearers,'index',side_effect=use_fixture):
            wearers.run('dev')
        summary=read(out/'dev.json')['P01'];scored=[x for x in summary['attempts'] if x['variant']=='five-baseline']
        assert len(scored)==31 and sum(x['terminal']=='trial-complete' for x in scored)==30 and sum(x['trial']==4 for x in scored)==2
        assert summary['unstarted']==[] and len(summary['sourceSegments'])==2 and len(set(x['logicalTrialId'] for x in scored))==30
        entry=[x for x in scored if x['trial']==4]
        assert [x['promptImageAtEntry'] for x in entry]==['text-only','hidden'] and [x['attempt'] for x in entry]==[1,2]
        checklist.append('full development path: 31 physical attempts, 30 logical slots, 2 clocks, 2 prompt conditions, 0 missing logical starts')
        for k,val in [('previousAttempts',0),('firstTrial',5),('parentEventsSha256','wrong'),('wearer','P02')]:
            write(child/'segment.json',dict(ticket,**{k:val}))
            with patch.object(wearers,'PRIVATE',root):
                try:wearers.get_five('P01')
                except ValueError:pass
                else:raise AssertionError(k)
        checklist.append('attempt reset, wrong ordinal, parent SHA or wearer rejected')
        sid2='native-20000101-010000-12345678';single=root/'Five'/sid2;single.mkdir()
        write(single/'session.json',newheads)
        simple=[dict(action=k,trial=n,attempt=1) for n in range(1,46) for k in ('trial-start','trial-complete')]+[dict(action='session-complete',trial=0,attempt=0)]
        dump_events(single/'events.jsonl',simple)
        b2=dict(sessionId=sid2,wearer='P02',role='five');write(idx/(sid2+'.json'),b2)
        write(idx/'receipts'/(sid2+'.json'),dict(b2,all45Closed=True,completedTrials=list(range(1,46)),sessionEnded=True,
              sessionSha256=sha(single/'session.json'),eventsSha256=sha(single/'events.jsonl')))
        with patch.object(wearers,'PRIVATE',root):assert len(wearers.get_five('P02'))==1
        checklist.append('standard R3 single-session identity stays supported')
    report={'realSourceSession':folder.name,'realPrefix':real,'replayedOrOpenedHoldoutFrames':0,'childData':'synthetic only','checks':checklist}
    write(ROOT/'split-session-checks.json',report);print(json.dumps([(r['trial'],r['tracking']['trial']) for r in real]),'PASS',len(checklist))
if __name__=='__main__':main()
