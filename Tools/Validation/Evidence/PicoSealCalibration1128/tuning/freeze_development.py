"""Apply the published development-only acceptance rule and bind the evidence paths for independent replay."""
from collections import defaultdict
from pathlib import Path
from native import read,sha,write
from wearers import FORMAL,CANDIDATES,ROOT,OUT,PROJ,REPO,SEALS,rawrows

def changed(v):
    if v==FORMAL:return set()
    s=set()
    if any(k in v for k in ('lv-','paired-','wrist-')):s.add('律印')
    if any(k in v for k in ('heng','paired-')):s.add('衡印')
    if 'trio' in v:s.update(('矩印','规印','准印'))
    if 'gui' in v:s.add('规印')
    if 'zhun' in v:s.add('准印')
    if 'ju' in v:s.add('矩印')
    return s

def keylist(row,k):return [e['key'] for e in row[k]]
def run():
    sums=read(OUT/'development-comparison.json');rows=read(OUT/'development-attempts.json')
    refplan=read(OUT/'development-references.json')
    refs=rawrows(OUT/'development-references.results.jsonl')
    assert len(refs)==len(refplan['trials'])*len(CANDIDATES)
    baseline={r['trial']:r for r in refs if r['variant']==FORMAL}
    verdict={}
    for variant in CANDIDATES:
        reasons=[]; safety=[];gain={};refdiff=[]
        for who,data in sums.items():
            old=data[FORMAL];new=data[variant]
            if variant not in data:raise ValueError('unrun candidate')
            b={x['id']:x for x in rows[who] if x['variant']==FORMAL}
            c={x['id']:x for x in rows[who] if x['variant']==variant}
            assert set(b)==set(c)
            for key,q in c.items():
                base=b[key]
                if q['target'] in ('fist','natural-open'):
                    if any(q[k] for k in ('wrong','skills','activeAtCue')) or q['hold']['wrong']:
                        safety.append(who+' '+key+' natural negative')
                else:
                    extra=set(q['hold']['wrong'])-set(base['hold']['wrong'])
                    if extra:safety.append(who+' '+key+' new wrong active hold '+str(sorted(extra)))
                    if q['closed'] and len(q['wrong'])>len(base['wrong']):safety.append(who+' '+key+' new wrong event')
                    if not {v['key'] for v in q['skills']}<=({v['key'] for v in base['skills']}|({'buff.zi'} if q['target']=='规印' else set())):
                        safety.append(who+' '+key+' newly incorrect gameplay skill')
                if q['target'] not in changed(variant) and base['hold']['stable'] and not q['hold']['stable']:
                    reasons.append(who+' '+key+' previously stable unaffected seal lost')
            for a in new['human']:
                if a['target']=='NO_SEAL' and a['wrong']:safety.append(who+' '+a['id']+' labeled negative')
                elif a['target'] is not None and a['kind']=='verified_seal_positive':
                    prev=next(x for x in old['human'] if x['id']==a['id'])
                    if set(a['wrong'])-set(prev['wrong']):safety.append(who+' '+a['id']+' labeled positive wrong')
            gain[who]={'stableHolds':0,'targetMs':0,'repeatDelta':0}
            for n in SEALS:
                a=new['seals'][n]['closed'];base=old['seals'][n]['closed']
                ds=a['holdFullyStable']-base['holdFullyStable'];dt=a['holdTargetMs']-base['holdTargetMs'];dr=a['repeatEvents']-base['repeatEvents']
                gain[who]['stableHolds']+=ds;gain[who]['targetMs']+=round(dt,1);gain[who]['repeatDelta']+=dr
                if n in changed(variant):
                    if dr>0:reasons.append(f'{who} {n} repeat +{dr}')
                    if ds<1 and dt<1000:reasons.append(f'{who} {n} insufficient stability gain ({ds}, {dt:.0f}ms)')
            if gain[who]['targetMs']<-.1 or gain[who]['stableHolds']<0:reasons.append(who+' total stable loss')
        refrows=[r for r in refs if r['variant']==variant]
        for r in refrows:
            tid=r['trial'];base=baseline[tid];expected=r['expected']
            changes={k:[keylist(base,k),keylist(r,k)] for k in ('recognized','confirmed','skills') if keylist(base,k)!=keylist(r,k)}
            if changes:refdiff.append(dict(trial=tid,changes=changes))
            if tid.startswith('unlabelled'):continue
            if expected=='none':
                if any(keylist(r,k) for k in ('recognized','skills')):safety.append('reference negative '+tid)
            elif keylist(base,'recognized') or tid.startswith('synthetic-') or tid in ('correct-order-in-window','dragon-mouth-gate-injected'):
                if changes:safety.append('legacy positive or order '+tid)
            elif changes and (any(x!=expected for x in keylist(r,'recognized')) or len(keylist(r,'recognized'))>1):
                safety.append('reference new wrong/repeated '+tid)
        verdict[variant]=dict(eligible=not reasons and not safety,gain=gain,reasons=reasons,safety=safety,referenceDifferences=refdiff)
    good=[v for v,q in verdict.items() if q['eligible']]
    def rank(v):
        q=verdict[v];return (sum(d['stableHolds'] for d in q['gain'].values()),
                            sum(d['targetMs'] for d in q['gain'].values()),-sum(d['repeatDelta'] for d in q['gain'].values()),-len(changed(v)))
    chosen=max(good,key=rank) if good else FORMAL
    failures=sorted((v for v in verdict if not verdict[v]['eligible']),key=lambda v:(len(verdict[v]['safety']),len(verdict[v]['reasons']),tuple(-x for x in rank(v))))
    write(OUT/'decision.json',dict(selected=chosen,allGatesPassed=verdict[chosen]['eligible'],ranking='more fully stable holds, then time in target, fewer added repeated edges, fewer modified seals',byVariant=verdict,bestRejected=failures[0] if failures else None))
    paths={ROOT/'development-cohort.json',ROOT/'field-shapes.json',ROOT/'artificial_poses.py',ROOT/'gui-ju-zhun-dev-audit/candidate.json',ROOT/'gui-ju-zhun-dev-audit/paired-candidates.json',ROOT/'gui-ju-zhun-dev-audit/candidate.py',ROOT/'gui-ju-zhun-dev-audit/paired_candidates.py',OUT/'initial-baseline.json',OUT/'initial-baseline.results.jsonl'}
    for s in SEALS:
        p=REPO/'Assets/ScriptableObjects/手印识别配置'/(s+'.asset'); copy=PROJ/'Assets'/('MergedCalibration' if s in ('矩印','准印') else 'CurrentProfiles')/(s+'.asset')
        assert sha(p)==sha(copy);paths.add(p)
    for local,entry in read(ROOT/'sources.json').items():
        if local.startswith(('Assets\\Runtime\\','Assets\\Recipes\\')) and not local.endswith('.meta'):
            if entry.get('generated'):
                paths.add(PROJ/local)
                continue
            real=Path(entry['source']);localfile=PROJ/local
            if real.is_file() and localfile.is_file() and real!=localfile:
                assert sha(real)==sha(localfile),local;paths.add(real)
    for t in refplan['trials']:
        for k in ('file','following'):
            if t.get(k):paths.add(Path(t[k]))
    for raw in read(OUT/'dev-inputs.json'):
        paths.add(Path(raw).with_suffix('.features.jsonl'))
    for n in ('development-comparison.json','development-attempts.json','P01-P02-human-labels.json','dev-P01.json','dev-P02.json','development-references.json'):
        paths.add(OUT/n)
    paths.add(PROJ/'ProjectSettings/ProjectVersion.txt')
    paths.add(PROJ/'ProjectSettings/EditorBuildSettings.asset')
    write(OUT/'development-sources.json',{str(p):sha(p) for p in sorted(paths)})
    print('Selected',chosen,'eligible',good,'next rejected',failures[:3])

if __name__=='__main__':run()
