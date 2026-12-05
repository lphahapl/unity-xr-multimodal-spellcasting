"""Build small synthetic counterexamples from already-used adult development/reference hands."""
import json
from pathlib import Path
import numpy as np
from scipy.spatial.transform import Rotation
from native import read,sha
from wearers import OUT, ROOT

def generate():
    dest=OUT/'artificial-pose-checks'
    dest.mkdir(exist_ok=True)
    source={t['id']:Path(t['file']) for t in read(ROOT/'ju-zhun/gameplay-check.json')['trials'] if t['id'] in ('ju-latest','zhun-latest')}
    trials=[]
    for target,p in source.items():
        name='矩印' if target=='ju-latest' else '准印'
        # Fixed central 48 original observations; replay preserves reported cadence.
        original=p.read_text(encoding='utf-8-sig').splitlines()
        center=len(original)//2; seed=original[center-24:center+24]
        ops=('unchanged','separate7cm','walk-separated','yaw90','one-hand') if name=='矩印' else ('unchanged','reverse-depth','reverse-depth-yaw','parallel-index','yaw90','one-hand')
        for op in ops:
            output=dest/(target+'-'+op+'.jsonl')
            with output.open('w',encoding='utf-8',newline='\n') as f:
                for line in seed:
                    r=json.loads(line); hands=[r[s] for s in ('left','right')]
                    def xyz(v):return np.array([v[k] for k in 'xyz'])
                    wrists=[xyz(h['joints'][1]['position']) for h in hands]
                    mid=sum(wrists)/2; d=wrists[1]-wrists[0]
                    def translate(h,delta):
                        for j in h['joints']:
                            j['position']=dict(zip('xyz',xyz(j['position'])+delta))
                    def rotate(h,pivot,q):
                        for j in h['joints']:
                            j['position']=dict(zip('xyz',q.apply(xyz(j['position'])-pivot)+pivot))
                            rot=Rotation.from_quat([j['rotation'][k] for k in 'xyzw'])
                            j['rotation']=dict(zip('xyzw',(q*rot).as_quat()))
                    if op in ('separate7cm','walk-separated'):
                        translate(hands[1],d/np.linalg.norm(d)*(.07 if op=='separate7cm' else .22))
                        if op=='walk-separated':
                            for h in hands:translate(h,np.array([0,0,.15*np.sin(r['time']*3)]))
                    if op.startswith('reverse-depth'):
                        for side,h in enumerate(hands):translate(h,np.array([0.,0.,d[2]*(1 if side==0 else -1)]))
                    if op in ('yaw90','reverse-depth-yaw'):
                        for h in hands:rotate(h,mid,Rotation.from_euler('y',90,degrees=True))
                    if op=='parallel-index':
                        axes=[xyz(h['joints'][10]['position'])-xyz(h['joints'][7]['position']) for h in hands]
                        a,b=(v/np.linalg.norm(v) for v in axes)
                        q=Rotation.from_quat([*np.cross(b,a),1+np.dot(a,b)])
                        rotate(hands[1],wrists[1],q)
                    if op=='one-hand':
                        h=hands[1];h.update(tracked=False,fresh=False,highConfidence=False,wristPosesValid=False,jointValid=[False]*26,fingerConfidence=[False]*5,xrProviderSampleState=3,xrJointTrackingState=[],xrJointPoseValidMask=0)
                    f.write(json.dumps(r,ensure_ascii=False,separators=(',',':'))+'\n')
            expected=name if op in ('unchanged','yaw90') else 'none'
            trials.append(dict(id='synthetic-'+target+'-'+op,split='simulated-geometry',file=str(output),expected=expected))
    return trials
