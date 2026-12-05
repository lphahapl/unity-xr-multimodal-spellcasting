"""Exercise lock, C isolation and file integrity with the synthetic 33-trial fixture only."""
import json,shutil,sys
from pathlib import Path
from unittest.mock import patch
import native
from metrics import score

live=native.ROOT
stage=native.REPO/'Library/SealCalibration1128/BlindVerification'
stage.mkdir(parents=True,exist_ok=True)
session=native.REPO/'Library/SealCalibration1128/ProtocolV2Fixture'
checks=[]
for file in ('Compare.cs','sources.json','native.py','metrics.py','occlusion.py','frozen-profiles/identity.json'):
    dst=stage/file; dst.parent.mkdir(exist_ok=True,parents=True); shutil.copyfile(live/file,dst)
for name in ('native-selection.lock.json','native-holdout.json','native-holdout.replay-lock.json','native-holdout.index.json'):
    (stage/name).unlink(missing_ok=True)
def run(args):
    with patch.object(sys,'argv',['native.py',*args]):native.main()
def rejects(args,needle):
    try:run(args)
    except (SystemExit,ValueError,FileNotFoundError) as e:
        if needle and needle not in str(e): raise
        checks.append(needle or 'requires-frozen-selection')
    else:raise AssertionError('Expected rejection')
read=native.read
write=native.write
original=native.index
def index_fixture(sessions,split,variants):return original(sessions,split,variants,allow_fixture=True)
with patch.object(native,'ROOT',stage):
    rejects(['holdout','--session',str(session)],'')
    # Parse the journal and force the read() of any C raw file to fail during A/B preparation.
    forbidden={t['file'] for t in read(live/'fixture-v2-holdout.json')['trials']}
    real_read=Path.read_text
    def guarded(path,*args,**kw):
        if str(path.resolve()) in forbidden:raise AssertionError('Read held-out raw during tuning')
        return real_read(path,*args,**kw)
    with patch.object(Path,'read_text',guarded):
        p,m=original([session],'development',native.VARIANTS,allow_fixture=True)
    assert len(p['trials'])==22;checks.append('A/B reads zero held-out raw files')
    # Use the actual subset of tested variants and actual Unity outputs from fixture-v2.
    for suf in ('.json','.index.json','.results.jsonl'):
        shutil.copyfile(live/('fixture-v2-development'+suf),stage/('native-development'+suf))
    results=[json.loads(l) for l in (stage/'native-development.results.jsonl').read_text(encoding='utf-8-sig').splitlines()]
    report=score(read(stage/'native-development.json'),read(stage/'native-development.index.json'),results)
    write(stage/'native-development.metrics.json',report)
    run(['freeze','--chosen',report['recommended']]);checks.append('A/B choice frozen')
    rejects(['freeze','--chosen',report['recommended']],'already frozen')
    with patch.object(native,'index',index_fixture):run(['holdout','--session',str(session)])
    hp=read(stage/'native-holdout.json');assert len(hp['trials'])==11
    assert hp['variants']==list(dict.fromkeys([native.COMPARATOR,'baseline',report['recommended']]))
    checks.append('C contains R4.1 templates, current baseline and locked choice only')
    run(['verify-plan','--plan','native-holdout'])
    hp['trials'].pop();write(stage/'native-holdout.json',hp)
    rejects(['verify-plan','--plan','native-holdout'],'input plan changed')
    with (stage/'Compare.cs').open('a',encoding='utf8') as f:f.write('// test-only drift')
    rejects(['verify-plan','--plan','native-holdout'],'Frozen development contract changed')
write(live/'blind-checks.json',{'synthetic':True,'checks':checks})
