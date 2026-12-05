"""Prepare whole attempted trials from the native capture protocol. No ADB or Unity project control."""
import argparse,hashlib,json
from pathlib import Path
from occlusion import samples
COMPARATOR='r41-templates'
ROOT=Path(__file__).resolve().parent
REPO=ROOT.parents[4]
VARIANTS=['baseline','heng-hold110','heng-entry78','heng-shape']
def read(p):return json.loads(p.read_text(encoding='utf-8-sig'))
def sha(p):return hashlib.sha256(p.read_bytes()).hexdigest()
def write(p,x):p.write_text(json.dumps(x,indent=2,ensure_ascii=False),encoding='utf8')
def index(sessions,split,selected,allow_fixture=False):
    trials=[]; meta=[]; files={}; unstarted=[]; completedMissing=[]; sessionsUsed={}
    for s in sessions:
        s=s.resolve()
        if not s.is_relative_to(REPO):raise ValueError('Input must reside under PICO project')
        info=read(s/'session.json')
        if info['platform']!='Android' or info['package']!='com.narutovr.pico.sealcapture':raise ValueError('Not an Android capture')
        if info['device']=='synthetic-check-only' and not allow_fixture:raise ValueError('Artificial session is not native participant data')
        version=int(info.get('protocolVersion',1))
        if version not in (1,2):raise ValueError('Unknown protocol '+str(version))
        identity=s.name
        if identity in sessionsUsed:raise ValueError('Duplicate session '+identity)
        sessionsUsed[identity]={'sessionSha256':sha(s/'session.json'),'protocol':version,'build':info.get('build','')}
        ev=[json.loads(l) for l in (s/'events.jsonl').read_text(encoding='utf-8-sig').splitlines() if l.strip()]
        for ordinal,expected in enumerate(info['trials'],1):
            if expected['split']!=split:continue
            assert expected['round'] in ([1,2] if split=='development' else [3])
            kind=expected.get('trialKind','standard')
            if kind not in ('standard','heng-covered-entry') or version==1 and kind!='standard':raise ValueError('Unknown trialKind')
            cold=kind=='heng-covered-entry'
            if cold and (expected['target']!='衡印' or expected['repetition']!=3):raise ValueError('Invalid covered entry plan')
            group=[r for r in ev if r['trial']==ordinal and r['action']=='trial-start']
            if not group:unstarted.append([identity,ordinal,expected['target'],kind,expected['round']])
            if not any(r['action']=='trial-complete' and r['trial']==ordinal for r in ev):
                completedMissing.append([identity,ordinal,expected['round'],expected['target'],kind])
            for first in group:
                attempt=first['attempt']; prefix=f'{identity}.{ordinal}.{attempt}'
                rows=[r for r in ev if r['trial']==ordinal and r['attempt']==attempt]
                assert all(r.get('trialKind','standard')==kind and r['target']==expected['target'] and r['split']==split for r in rows)
                finish=[r for r in rows if r['action']=='trial-complete' or r['action'].startswith('aborted-')]
                if len(finish)>1: raise ValueError('multiple terminal events '+prefix)
                finish=finish[0] if finish else None
                cue_events=[r for r in rows if r['action']=='cue']
                phase_names=[r['phase'] for r in cue_events]
                sustain=not cold and expected['target']=='衡印' and expected['repetition']==2
                schedule=(['Neutral','PreCover','CoveredEnter','CoveredHold','Reveal','Exit'] if cold else
                    ['Neutral','Enter','Hold','Cover','Reveal','NearMiss','Exit'] if sustain else ['Neutral','Enter','Hold','Exit'])
                if phase_names!=schedule[:len(phase_names)]:raise ValueError('Unexpected cue sequence '+prefix)
                if finish and finish['action']=='trial-complete' and phase_names!=schedule:raise ValueError('Completed trial missing a cue '+prefix)
                cues={r['phase']:r['time'] for r in cue_events}
                file=(s/first['file']).resolve()
                if file.parent!=s or not file.is_file():raise ValueError('Missing raw file '+prefix)
                rows_raw=[json.loads(l) for l in file.read_text(encoding='utf-8-sig').splitlines() if l.strip()]
                start=cues.get('Neutral',first['time'])
                end=finish['time'] if finish else max(rows[-1]['time'],rows_raw[-1]['time']+.000001 if rows_raw else first['time'])
                entry='CoveredEnter' if cold else 'Enter'; hold_name='CoveredHold' if cold else 'Hold'
                enter=cues.get(entry,end);hold=cues.get(hold_name,end);leave=cues.get('Exit',end)
                cover=cues.get('Reveal',leave) if cold else cues.get('Cover',leave);reveal=cues.get('Reveal',leave);nm=cues.get('NearMiss',leave)
                assert start<=enter<=hold<=cover<=reveal<=nm<=leave<=end
                if finish and len(rows_raw)!=finish['rows']:raise ValueError('raw count disagrees with journal '+prefix)
                if any('SteamVR' in row.get('source','') for row in rows_raw):raise ValueError('SteamVR data in Android session')
                if any(b['time']<=a['time'] for a,b in zip(rows_raw,rows_raw[1:])):raise ValueError('Nonmonotonic frames '+prefix)
                target=expected['target']
                trials.append(dict(id=prefix,expected='none' if target in ('natural-open','fist') else target,
                  split=split,trialKind=kind,file=str(file) if rows_raw else '',window=True,start=start,end=end,enter=enter,hold=hold,cover=cover,reveal=reveal,nearMiss=nm,exit=leave))
                files[str(file)]=sha(file)
                meta.append(dict(id=prefix,protocolVersion=version,rawFile=str(file),target=target,trialKind=kind,
                    archetype='covered-onset' if cold else 'visible-then-cover' if sustain else 'visible',
                    cues=list(cues.items()),jointObservationRows=samples(rows_raw,start),attempt=attempt,ordinal=ordinal,session=identity,
                    round=expected['round'],repetition=expected['repetition'],terminal=finish['action'] if finish else 'incomplete',
                    rawRows=len(rows_raw),enterShown=entry in cues,holdShown=hold_name in cues))
    if len({t['id'] for t in trials})!=len(trials):raise ValueError('Duplicate trial IDs')
    return {'variants':selected,'trials':trials},{'attempts':meta,'unstarted':unstarted,'files':files,'sessions':sessionsUsed,'noCompletedAttempt':completedMissing}
def artifacts():
    return {p:sha(ROOT/p) for p in ['Compare.cs','sources.json','frozen-profiles/identity.json','native.py','metrics.py','occlusion.py','native-development.json','native-development.index.json','native-development.results.jsonl','native-development.metrics.json']}
def main():
    a=argparse.ArgumentParser()
    a.add_argument('mode',choices=['development','freeze','holdout','verify-plan'])
    a.add_argument('--session',action='append',type=Path)
    a.add_argument('--chosen',choices=VARIANTS)
    a.add_argument('--plan',choices=['native-development','native-holdout'])
    args=a.parse_args(); lock=ROOT/'native-selection.lock.json'
    if args.mode=='verify-plan':
        if not args.plan:raise SystemExit('--plan required')
        f=ROOT/(args.plan+'.json'); data=read(f); index_data=read(f.with_suffix('.index.json'))
        for raw,digest in index_data['files'].items():
            if sha(Path(raw))!=digest:raise SystemExit('Input changed: '+raw)
        if args.plan=='native-holdout':
            frozen=read(lock)
            if artifacts()!=frozen['trainingFiles'] or data['variants']!=list(dict.fromkeys([COMPARATOR,'baseline',frozen['variant']])):raise SystemExit('Frozen development contract changed')
            receipt=read(ROOT/'native-holdout.replay-lock.json')
            if sha(f)!=receipt['plan'] or sha(f.with_suffix('.index.json'))!=receipt['index']:raise SystemExit('Held-out input plan changed')
        return
    if args.mode=='freeze':
        if lock.exists():raise SystemExit('Selection already frozen; use a new version for a new experiment')
        if not args.chosen:raise SystemExit('--chosen required')
        metrics=read(ROOT/'native-development.metrics.json')
        if metrics['recommended']!=args.chosen:raise SystemExit('Preregistered selection differs from --chosen')
        if metrics['incompleteDevelopment']:raise SystemExit('A/B incomplete for target and both intent negatives')
        write(lock,{'variant':args.chosen,'trainingFiles':artifacts()});return
    if not args.session:raise SystemExit('--session required')
    if args.mode=='holdout':
        frozen=read(lock)
        if artifacts()!=frozen['trainingFiles']:raise SystemExit('Development or code changed after freeze')
        selected=list(dict.fromkeys([COMPARATOR,'baseline',frozen['variant']]))
    else:
        if lock.exists():raise SystemExit('Development frozen')
        selected=[COMPARATOR,*VARIANTS]
    out=ROOT/('native-'+args.mode+'.json')
    if args.mode=='holdout' and out.exists():raise SystemExit('C plan already sealed; rerun the existing plan')
    if args.mode=='holdout':
        training=read(ROOT/'native-development.index.json')['sessions']
        requested={s.resolve().name:sha(s/'session.json') for s in args.session}
        if requested!={k:v['sessionSha256'] for k,v in training.items()}:raise SystemExit('C must use the same preregistered sessions as A/B')
        for folder in args.session:
            info=read(folder/'session.json')
            events=[json.loads(l) for l in (folder/'events.jsonl').read_text(encoding='utf-8-sig').splitlines() if l.strip()]
            finished={e['trial'] for e in events if e['action']=='trial-complete'}
            need={i for i,t in enumerate(info['trials'],1) if t['split']=='holdout'}
            if not need or not need<=finished:raise SystemExit('C incomplete; raw holdout files remain unopened')
    p,m=index(args.session,args.mode,selected)
    write(out,p);write(out.with_suffix('.index.json'),m)
    if args.mode=='holdout':write(ROOT/'native-holdout.replay-lock.json',{'plan':sha(out),'index':sha(out.with_suffix('.index.json'))})
    print(f'{len(p["trials"])} attempts, {len(m["unstarted"])} unstarted; {out}')
if __name__=='__main__':main()
