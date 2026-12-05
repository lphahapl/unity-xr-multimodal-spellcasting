"""Check rule and gameplay regressions without declaring masked or desktop captures device trials."""
import json,hashlib
from pathlib import Path
root=Path(__file__).resolve().parent
def rows(p):return [json.loads(l) for l in (root/p).read_text(encoding='utf-8-sig').splitlines()]
raw=rows('offline.results.jsonl')
r={(o['trial'],o['variant']):o for o in raw}
plan=json.loads((root/'offline.json').read_text(encoding='utf8'))
assert len(r)==len(raw)==len(plan['trials'])*len(plan['variants'])
summary={}
def keys(o,k):return [a['key'] for a in o[k]]
for v in plan['variants']:
    def one(i):return r[(i,v)]
    for i,seal,sk in [('gui','规印',['buff.zi']),('heng','衡印',[]),('lv','律印',[])]:
        o=one(i);assert keys(o,'confirmed')==[seal] and keys(o,'skills')==sk,(i,v,o)
    for i in ['old-gui','no-tracking','gui-reject-pinky-spread','gui-reject-left-pinky-tip','gui-reject-right-offset-65','gui-reject-no-right','stale-lv','heng-left-index-root']:
        o=one(i);assert keys(o,'confirmed')==[] and keys(o,'skills')==[],(i,v,o)
    for i in ['heng-left-thumb-tip','heng-no-right','heng-left-index-tip','heng-left-pinky-missing']:
        assert keys(one(i),'confirmed')==['衡印'] and not one(i)['skills']
    for i,skills in [('correct-order-in-window',['breath.burst']),('correct-order-expired',['buff.zi']),('wrong-order',['buff.zi']),('fireball',['fireball']),('dragon-no-mouth',[]),('dragon-mouth-gate-injected',['breath.stream'])]:
        assert keys(one(i),'skills')==skills,(v,i,one(i)['skills'])
    summary[v]={i:{'confirmations':one(i)['confirmed'],'skillRequests':one(i)['skills']} for i in
        ['lv','gui','heng','gui-right-offset-18','heng-left-index-root','correct-order-in-window','correct-order-expired']}
for v in ['heng-hold110','heng-entry78','heng-shape']:
    for t in [t for t in plan['trials'] if t['split']=='unlabelled-survey']:
        assert keys(r[(t['id'],v)],'confirmed')==keys(r[(t['id'],'baseline')],'confirmed')
q={a['trial']:a for a in rows('quest-reference.results.jsonl')}
assert q['lv']['recognized']==['律印'] and not q['gui']['recognized'] and not q['heng']['recognized'] and '规印' in q['old-gui']['recognized']
for log in ['offline.unity.log','quest-reference.unity.log','fixture.unity.log']:
    assert 'XR displays running=0' in (root/log).read_text(encoding='utf8',errors='replace')
files=['Compare.cs','QuestReference.cs','native.py','metrics.py','protocol_check.py','prepare.py','run.ps1','make_offline.py','verify_offline.py','sources.json','quest-sources.json','data-provenance.json','offline.results.jsonl','quest-reference.results.jsonl','fixture.checks.json']
out={'caseCount':len(plan['trials']),'configurationCount':len(plan['variants']),'rows':len(raw),'nativeParticipants':0,
    'summary':summary,'questSameFilesLab':q,'sha256':{f:hashlib.sha256((root/f).read_bytes()).hexdigest() for f in files}}
(root/'offline-summary.json').write_text(json.dumps(out,ensure_ascii=False,indent=2),encoding='utf8')
print('PASS',len(raw),'PICO replay rows;',len(q),'real Quest profile comparison rows; no live XR')
