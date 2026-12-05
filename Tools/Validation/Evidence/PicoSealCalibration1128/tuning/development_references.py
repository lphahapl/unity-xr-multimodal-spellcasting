from wearers import CANDIDATES, FORMAL, OUT, ROOT, run_engine
from native import read
if __name__=='__main__':
    import sys
    assert not (OUT/'selection.lock.json').exists()
    p=read(ROOT/'offline.json')
    p['trials'] += [t for t in read(ROOT/'ju-zhun/gameplay-check.json')['trials'] if t['id'] in ('ju-latest','zhun-latest')]
    p['variants']=sys.argv[1:] or CANDIDATES
    for t in p['trials']:
        assert 'ThreeWearers' not in t.get('file','') and 'ThreeWearers' not in t.get('following','')
    # Artificial deletion of a tracked joint on the same completed negative. These are stress tests only.
    import json
    from wearers import get_five
    for wearer in ('P01','P02'):
        for part in get_five(wearer):
            folder=part['folder']
            events=[json.loads(s) for s in (folder/'events.jsonl').read_text('utf-8-sig').splitlines() if s.strip()]
            for e in events:
                if e['action']!='trial-complete' or e['round']!=1 or e['target'] not in ('fist','natural-open'):continue
                cue=next(r for r in events if (r['trial'],r['attempt'],r['action'],r['phase'])==(e['trial'],e['attempt'],'cue','Enter'))
                end=next(r for r in events if (r['trial'],r['attempt'],r['action'],r['phase'])==(e['trial'],e['attempt'],'phase-end','Hold'))
                for mod in ('left-thumb-tip','left-index-root','no-right'):
                    p['trials'].append(dict(id=f"artificial-{wearer}-{e['trial']}-{mod}",split='development-masked',
                        file=str(folder/e['file']),expected='none',modification=mod,window=True,start=cue['time'],
                        enter=cue['time'],hold=cue['time'],cover=end['time'],reveal=end['time'],nearMiss=end['time'],exit=end['time'],end=end['time']))
    from artificial_poses import generate
    p['trials']+=generate()
    run_engine(p,OUT/'development-references.json')
