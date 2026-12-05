"""Freeze low-motion fitting windows and define replay-only counterexamples."""
import sys,json,hashlib
from pathlib import Path
d=Path(__file__).resolve().parent
sys.path.insert(0,str(d.parent))
from motion import measure
plan=json.loads((d/'inputs.json').read_text('utf8'))
inputs=plan['inputs']; summary={}
for key in ('ju','zhun'):
    original=next(x for x in inputs if x['id']==key+'-latest')
    raw=Path(original['file']); lines=raw.read_text('utf-8-sig').splitlines(); rows=[json.loads(x) for x in lines]
    first,last=rows[0]['time'],rows[-1]['time']
    windows=[[max(a,first+.20),min(b,last-.20)] for a,b in measure(rows)['quietWindows']]
    windows=[(a,b) for a,b in windows if b-a>=.25]
    selected=[i for i,r in enumerate(rows) if any(a<=r['time']<=b for a,b in windows)]
    fit=raw.with_name(key+'-stable-fit.jsonl');fit.write_text('\n'.join(lines[i] for i in selected)+'\n',encoding='utf8')
    inputs.append(dict(original,id=key+'-fit',file=str(fit)))
    summary[key]={'sourceSha':hashlib.sha256(raw.read_bytes()).hexdigest(),'fitSha':hashlib.sha256(fit.read_bytes()).hexdigest(),
        'total':len(rows),'fit':len(selected),'windowsSecFromStart':[[round(a-first,4),round(b-first,4)] for a,b in windows],
        'totalWindowSec':round(sum(b-a for a,b in windows),4)}
    ops=['yaw90','yaw-130','lose-one','lose-pinky','parallel']+(['separate7','separate12','walk-fist'] if key=='ju' else ['left-only-open','reverse-z-yaw','neutral-palms'])
    for op in ops:inputs.append(dict(original,id=key+'-'+op,alter=op))
for n,v in [('cal-inputs.json',plan),('stable-selection.json',summary)]: (d/n).write_text(json.dumps(v,ensure_ascii=False,indent=2),encoding='utf8')
print(summary)
