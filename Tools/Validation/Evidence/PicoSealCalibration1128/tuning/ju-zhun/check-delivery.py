from pathlib import Path
import hashlib,json,re,sys
from datetime import datetime
D=Path(__file__).resolve().parent;T=D.parent;sys.path.insert(0,str(T))
from wearers import identity
from importlib.util import spec_from_file_location,module_from_spec
def read(p):return json.loads(p.read_text('utf-8-sig'))
spec=spec_from_file_location('publication',D/'publish-calibration.py')
pub=module_from_spec(spec);spec.loader.exec_module(pub)
rows=pub.check();receipt=read(D/'publication.json')
for k,v in receipt['profiles'].items():
    path=pub.folder/(k+'.asset');assert pub.sha(path)==v['after'] and pub.sha(path.with_suffix('.asset.meta'))==v['meta']
def load_lines(name):return [json.loads(s) for s in (D/name).read_text('utf-8-sig').splitlines()]
results=load_lines('gameplay-check.results.jsonl');labels=set(x['trial'] for x in results)
at=lambda v,i:next(x for x in results if x['variant']==v and x['trial']==i)
for name in labels:
    a=at('baseline',name);b=at('five-baseline',name)
    assert a['skills']==b['skills']
    if name not in ('ju-latest','zhun-latest'):
        for field in ('confirmed','recognized','ambiguous','labTransitions'):
            assert a[field]==b[field],(name,field)
    else:
        assert len(b['confirmed'])==len(b['recognized'])==1 and not b['skills']
links=re.findall(r'\]\(([^)]+)\)',(D/'初始标定与回放.md').read_text('utf8'))
assert all((D/p).is_file() for p in links)
old=read(T/'sources.json')['Assets\\Editor\\Compare.cs']['sha256']
assert old==pub.sha(D/'Compare-before-five.cs.txt') or old==pub.sha(T/'Compare.cs')
assert read(D/'wearer-checks.json')['synthetic']
manifest={'time':datetime.now().astimezone().isoformat(),'checkedFieldAndRunnerHashes':identity(),'gameplayTrialVariants':len(results),'recognizerTrialVariants':len(rows),'linksChecked':len(links),'sourceVerdict':'PICO headset, SteamVR PC field recordings; synthetic counters and held timing fixtures; no Android participant trial'} 
(D/'delivery-checks.json').write_text(json.dumps(manifest,ensure_ascii=False,indent=2),encoding='utf8')
print('Delivery verified:',len(rows),len(results),len(links))

