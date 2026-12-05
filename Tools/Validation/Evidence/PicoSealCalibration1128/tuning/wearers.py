"""Three-wearer replay. Only receipts bind a wearer to a session. Never open P03 during development."""
import argparse,json,hashlib,subprocess
from pathlib import Path
from collections import defaultdict
from datetime import datetime
from statistics import median
import numpy as np
from native import ROOT,REPO,read,write,sha,index
from motion import fresh,point
from occlusion import phase_metrics
from wearer_quality import quality,aggregate,SEALS
from wearer_segments import check_chain,tag,conditions,tracking_counts
import re
PRIVATE=REPO/'Library/SealCalibration1128/ThreeWearers'
OUT=PRIVATE/'Evaluation';PROJ=REPO/'Library/SealCalibration1128/TuningProject'
UNITY=Path('D:/unity_hub/6000.3.10f1/Editor/Unity.exe')
FORMAL='five-baseline'; PRIOR=['r41-templates','baseline']
CANDIDATES=[FORMAL,'five-heng-hold110','five-heng-entry78','five-heng-shape',
            'five-lv-geometry','five-heng-local','five-paired-geometry','five-paired-hysteresis',
            'five-lv-wrist','five-wrist-heng-local','five-lv-proximal',
            'five-heng-local-fallback','five-wrist-heng-fallback',
            'five-field-gui','five-field-ju','five-field-zhun','five-field-trio',
            'five-field-trio-heng','five-field-trio-wrist-heng','five-field-trio-wrist-heng-missing',
            'five-field-gui-heng-missing']
def identity():
    files=[ROOT/n for n in ['Compare.cs','native.py','motion.py','wearer_quality.py','wearers.py','wearer_segments.py','wearer_negatives.py','occlusion.py','sources.json','ju-zhun/publication.json']]
    files+=[PROJ/'Assets/Editor/Compare.cs',PROJ/'Packages/manifest.json']
    for name in SEALS+('绳印',):
        files.extend(PROJ/'Assets'/folder/(name+'.asset') for folder in ['CurrentProfiles','R41Profiles'])
    files.extend(PROJ/'Assets/MergedCalibration'/(n+'.asset') for n in ['矩印','准印'])
    files.extend(p for p in (PROJ/'Assets/Runtime').glob('*.cs'))
    files.extend((PROJ/'Assets/Recipes').glob('*.asset'))
    files.extend((PROJ/'Assets/Plugins').glob('*.dll'))
    manifest=ROOT.parent/'capture/evidence/R2/replay-templates/templates.json'
    contract=read(ROOT.parent/'capture/evidence/R2/five-replay-version.json')
    require(sha(manifest)==contract['templateManifestSha256'],'field template manifest changed')
    for row in read(manifest)['files']:
        archived=manifest.parent/row['path'];require(sha(archived)==row['sha256'],'field template archive drift')
        if row['role']=='template':
            name=row['seal'];folder='MergedCalibration' if name in ('矩印','准印') else 'CurrentProfiles'
            require(sha(PROJ/'Assets'/folder/(name+'.asset'))==row['sha256'],'field and replay profiles differ for '+name)
    files.append(manifest)
    return {str(p.relative_to(REPO)):sha(p) for p in files}
def require(cond,msg):
    if not cond:raise ValueError(msg)
def group_for(stage):
    return {'dev':{'P01':['development'],'P02':['development']},
            'held-pair':{'P01':['holdout'],'P02':['holdout']},
            'held-p03':{'P03':['development','holdout']},
            'held':{'P01':['holdout'],'P02':['holdout'],'P03':['development','holdout']}}[stage]
def run_engine(plan,out):
    import os
    env=dict(os.environ,PICO_COMPARE_PLAN=str(out))
    require(read(PROJ/'Packages/manifest.json')=={'dependencies':{}} and not list(PROJ.glob('Assets/**/*Loader*.asset')),'unexpected XR loader/package')
    require(sha(ROOT/'Compare.cs')==sha(PROJ/'Assets/Editor/Compare.cs'),'isolated runner drift')
    write(out,plan)
    log=out.with_suffix('.unity.log')
    subprocess.run([str(UNITY),'-batchmode','-nographics','-noUpm','-buildTarget','StandaloneWindows64','-job-worker-count','2',
        '-projectPath',str(PROJ),'-executeMethod','Compare.Run','-logFile',str(log)],env=env,check=True)
    require('XR displays running=0' in log.read_text('utf-8-sig',errors='replace'),'missing XR completion assertion')
    return [json.loads(s) for s in out.with_suffix('.results.jsonl').read_text('utf-8-sig').splitlines()]
def get_five(wearer):
    # Read only pre-recording identity bindings here; do not open anyone else's receipt or raw files.
    idx=PRIVATE/'Index'
    pinned=read(ROOT/'development-cohort.json') if PRIVATE==REPO/'Library/SealCalibration1128/ThreeWearers' else {}
    candidates=[idx/(pinned[wearer]+'.json')] if wearer in pinned else idx.glob('native-*.json')
    bindings=[p for p in candidates if p.is_file() and (lambda x:(x['wearer'],x['role'])==(wearer,'five'))(read(p))]
    require(len(bindings)==1,f'{wearer} needs exactly one five-seal identity binding')
    b=read(bindings[0]);sid=b['sessionId'];require(bindings[0].stem==sid,'binding id mismatch')
    rec=read(idx/'receipts'/(sid+'.json'))
    require((rec['wearer'],rec['sessionId'],rec['role'])==(wearer,sid,'five') and rec['all45Closed'] and rec['sessionEnded'],'incomplete or mismatched capture receipt')
    mixed='parts' in rec
    if mixed:require(rec['segmentReceiptVersion']==1 and len(rec['parts'])==2,'unknown split receipt')
    claims=rec['parts'] if mixed else [rec]
    require(claims[0]['sessionId']==sid and rec['completedTrials']==list(range(1,46)),'logical root or completion list mismatch')
    for item in claims:
        require(re.fullmatch(r'native-\d{8}-\d{6}-[a-f0-9]{8}',item['sessionId']),'bad physical session ID')
    folders=[PRIVATE/'Five'/c['sessionId'] for c in claims]
    parts=check_chain(wearer,folders)
    for c,part in zip(claims,parts):
        folder=part['folder']
        require(c['sessionSha256']==sha(folder/'session.json') and c['eventsSha256']==sha(folder/'events.jsonl'),'journal drift')
        require(part['closed']==set(c['completedTrials']),'completed trials disagree with receipt')
        if mixed:require(c['appVersion']==part['info']['appVersion'],'version mismatch')
    return parts
def rawrows(p):
    return [json.loads(s) for s in Path(p).read_text('utf-8-sig').splitlines() if s.strip()]
def score_person(plan,meta,output):
    trials={x['id']:x for x in plan['trials']}; idx={x['id']:x for x in meta}
    require(len(output)==len(trials)*len(plan['variants'])==len({(r['trial'],r['variant']) for r in output}),'result shape mismatch')
    widths={side:[] for side in ('left','right')}
    for a in meta:
        for f in rawrows(a['rawFile']):
            for side,v in widths.items():
                h=f[side]
                if fresh(h,f['time']) and h['jointValid'][7] and h['jointValid'][22]:
                    v.append(float(np.linalg.norm(point(h,7)-point(h,22))))
    widths={k:median(v) for k,v in widths.items() if v}
    out=[];memo={}
    for r in output:
        t=trials[r['trial']];a=idx[r['trial']]
        first=t['id'] not in memo
        raw=rawrows(a['rawFile']) if first else []
        q=quality(t,a,r,raw,widths)
        if first:
            memo[t['id']]=dict(motion=q['motion'],rawRows=len(raw))
            if 'cueImages' in a:memo[t['id']]['tracking']=tracking_counts(raw,a['cueImages'])
        q.update(memo[t['id']])
        if 'logicalTrialId' in a:
            q.update({k:a[k] for k in ('physicalSessionId','logicalSessionId','logicalTrialId','segmentOrder','promptBuild','promptVersion','promptCondition','cueImages','promptImageAtEntry')})
        if a['target']=='衡印':q['coverChallenge']=phase_metrics(r,t,a)
        out.append(q)
    return {'perVariant':{v:aggregate([q for q in out if q['variant']==v]) for v in plan['variants']},
            'widthReferenceMeters':widths,'attempts':out}
def run(stage,check_only=False):
    identity()
    lock=OUT/'selection.lock.json'
    held=stage!='dev'
    if stage=='dev':require(not lock.exists(),'development already frozen');variants=PRIOR+CANDIDATES
    else:
        require(lock.exists(),'freeze before held data'); frozen=read(lock)
        require(not (OUT/'P03-used-for-development.json').exists(),'P03 exposed to tuning; a new blind wearer is required')
        require(frozen['sources']==identity() and frozen['devSha']==sha(OUT/'dev.json'),'training/code changed')
        for path,digest in frozen['devInputs'].items():require(sha(Path(path))==digest,'prior trial drift')
        for path,digest in frozen['decisionEvidence'].items():require(sha(Path(path))==digest,'decision rule or supporting evidence changed')
        variants=list(dict.fromkeys(PRIOR+[FORMAL,frozen['selected']]))
    out={};source={};structural={};seen=set()
    if held:
        for path,digest in frozen['devJournals'].items():require(sha(Path(path))==digest,'a developer session identity, cue journal or receipt changed')
    if check_only:
        require(held,'check-only is reserved for the independent holdout routes')
        print('Frozen inputs verified. Eligible wearer/split map only:',group_for(stage));return
    if held and (OUT/(stage+'.json')).exists():
        receipt=read(OUT/(stage+'-evaluation.json'))
        require(receipt['lock']==sha(lock) and receipt['results']==sha(OUT/(stage+'.json')),'prior holdout receipt changed')
        require(all(sha(Path(p))==v for p,v in read(OUT/(stage+'-inputs.json')).items()),'held inputs changed')
        print("Existing held results verified. Reuse the archived report.");return
    if held:seen.update(v for p,v in frozen['devInputs'].items() if Path(p).stat().st_size>0)
    for wearer,splits in group_for(stage).items():
        parts=get_five(wearer);root=parts[0]['folder'].name;plan={'variants':variants,'trials':[]};attempts=[];unstarted=[]
        artifacts=[PRIVATE/'Index'/(root+'.json'),PRIVATE/'Index/receipts'/(root+'.json')]
        for part in parts:
            folder=part['folder'];artifacts.extend([folder/'session.json',folder/'events.jsonl'])
            if (folder/'segment.json').exists():artifacts.append(folder/'segment.json')
        structural.update({str(f):sha(f) for f in artifacts})
        for split in splits:
            p,m=index([part['folder'] for part in parts],split,variants)
            part_index={part['folder'].name:(i,part) for i,part in enumerate(parts)}
            for a in m['attempts']:
                order,part=part_index[a['session']];tag(a,part,root,order)
            for path,digest in m['files'].items():
                if Path(path).stat().st_size>0:
                    require(digest not in seen,'duplicate nonempty raw recording across splits or wearers');seen.add(digest)
                source[path]=digest
            for t in p['trials']:t['measureTarget']=True
            plan['trials']+=p['trials'];attempts+=m['attempts'];unstarted+=m['unstarted']
        results=run_engine(plan,OUT/(stage+'-'+wearer+'.json'))
        out[wearer]=score_person(plan,attempts,results);out[wearer]['unstarted']=unstarted
        out[wearer]['sourceSession']=root
        out[wearer]['sourceSegments']=[dict(id=part['folder'].name,version=part['info']['appVersion']) for part in parts]
        scored=out[wearer]['attempts']
        out[wearer]['byPrompt']={v:conditions([q for q in scored if q['variant']==v]) for v in variants}
        presented={q['trial'] for q in scored}
        out[wearer]['unstarted']=[(root,i,t['target'],t['trialKind'],t['round']) for i,t in enumerate(parts[0]['info']['trials'],1) if t['split'] in splits and i not in presented]
    write(OUT/(stage+'.json'),out);write(OUT/(stage+'-inputs.json'),source);write(OUT/(stage+'-journals.json'),structural)
    if held:
        earlier=read(OUT/'dev.json');all_people={}
        for pid,v in out.items():
            all_people[pid]={}
            for variant in variants:
                current=[a for a in v['attempts'] if a['variant']==variant]
                learned=[a for a in earlier.get(pid,{}).get('attempts',[]) if a['variant']==variant]
                assert not {a['id'] for a in learned}&{a['id'] for a in current}
                all_people[pid][variant]={'allObserved':aggregate(learned+current),'independentOnly':aggregate(current),'byPrompt':conditions(learned+current),'independentByPrompt':conditions(current)}
        write(OUT/(stage+'-people-and-held-only.json'),all_people)
        write(OUT/(stage+'-evaluation.json'),dict(lock=sha(lock),results=sha(OUT/(stage+'.json')),cohort=group_for(stage)))
def main():
    parser=argparse.ArgumentParser();parser.add_argument('action',choices=['dev','freeze','held','held-pair','held-p03','p03-used-for-development'])
    parser.add_argument('--check-only',action='store_true')
    parser.add_argument('--chosen',choices=CANDIDATES);parser.add_argument('--reason')
    args=parser.parse_args();OUT.mkdir(parents=True,exist_ok=True);lock=OUT/'selection.lock.json'
    if args.action=='freeze':
        require(not lock.exists() and args.chosen and args.reason,'provide a choice and reason before any holdout access')
        dev=read(OUT/'dev.json');require(set(dev)=={'P01','P02'} and all(len({(x['round'],x['trial']) for x in v['attempts'] if x['terminal']=='trial-complete'})==30 for v in dev.values()),'two complete development rounds per wearer required')
        decision=read(OUT/'decision.json')
        require(decision['selected']==args.chosen and decision['allGatesPassed'],'selection differs from recorded gates')
        paths=[ROOT/n for n in ('development-acceptance.json','development_decision.py','development_references.py','freeze_development.py')]
        paths.extend(OUT/n for n in ('decision.json','development-attempts.json','development-comparison.json','P01-P02-human-labels.json','development-references.json','development-references.results.jsonl','dev-P01.results.jsonl','dev-P02.results.jsonl','development-sources.json'))
        decision_files={str(p):sha(p) for p in paths}
        decision_files.update(read(OUT/'development-sources.json'))
        require(all(sha(Path(p))==v for p,v in decision_files.items()),'source changed since development replay')
        write(lock,dict(selected=args.chosen,reason=args.reason,time=datetime.now().astimezone().isoformat(),sources=identity(),devSha=sha(OUT/'dev.json'),devInputs=read(OUT/'dev-inputs.json'),devJournals=read(OUT/'dev-journals.json'),decisionEvidence=decision_files))
    elif args.action=='p03-used-for-development':
        require(args.reason and lock.exists(),'frozen experiment and reason required')
        write(OUT/'P03-used-for-development.json',dict(reason=args.reason,requireNewBlindWearer=True))
    else:run(args.action,args.check_only)
if __name__=='__main__':main()
