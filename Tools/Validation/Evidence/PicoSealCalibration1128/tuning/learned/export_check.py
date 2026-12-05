"""Export the float32 classifier and rejection distances, then compare causal streams."""
import argparse
import json
import os
import sys
import time
from pathlib import Path

os.environ["OPENBLAS_NUM_THREADS"]="1"
os.environ["OMP_NUM_THREADS"]="1"
from runtime import OUT, CLASSES, HENG, Network, Stream, Tracker, ClockFilter, geometry, run
sys.path.insert(0,str(OUT/"export-deps"))

import numpy as np
import onnx
import onnxruntime as ort
import torch
from torch import nn
from fixtures import frame
from prepare_dev import inputs, anonymous, save
from train import load_data


class Portable(nn.Module):
    def __init__(self,model,state):
        super().__init__()
        dims=[len(model["mean"])*2]+[len(l["b"]) for l in model["layers"]]
        self.net=nn.Sequential(nn.Linear(dims[0],dims[1]),nn.ReLU(),nn.Linear(dims[1],dims[2]))
        self.net.load_state_dict(torch.load(state,weights_only=True,map_location="cpu"))
        for name in ("mean","scale","centers","radii"):
            self.register_buffer(name,torch.tensor(model[name],dtype=torch.float32))

    def forward(self,x,valid):
        z=torch.clamp((x-self.mean)/self.scale,-5,5)*valid
        h=torch.cat([z,valid],dim=1)
        delta=z.unsqueeze(1)-self.centers
        squared=(delta*delta*valid.unsqueeze(1)).sum(dim=2)
        dist=torch.sqrt(squared/valid.sum(dim=1,keepdim=True).clamp(min=1))
        return self.net(h).softmax(1),dist/self.radii


def tensors(x):
    return [torch.from_numpy(a) for a in (np.nan_to_num(x),np.isfinite(x).astype("f"))]


def state_checks(policy):
    probs=np.eye(6,dtype="f")
    def replay(seq,mode="full"):
        st=Tracker(policy)
        ev=[]
        reasons=[]
        for i,k in enumerate(seq):
            now=i*.02
            stamp=0 if mode=="duplicate" else now
            obs=[(True,0 if mode=="duplicate" else i,stamp)]*2
            has=[mode!="lost",mode not in ("lost","left")]
            v=st.update(now,obs,has,probs[k],np.zeros(6))
            ev+=v["events"]
            reasons.append(v["reason"])
        return [e["key"] for e in ev],reasons
    assert replay([1]*24+[0]*12+[5]*24)[0]==[CLASSES[1],"",CLASSES[5]]
    assert replay([5]*24+[0]*12+[1]*24)[0]==[CLASSES[5],"",CLASSES[1]]
    assert replay([1]*40,"duplicate")[0]==[]
    assert replay([1]*40,"lost")[0]==[]
    assert replay([1]*40,"left")[0]==[]
    assert replay([HENG]*40,"left")[0]==[CLASSES[HENG]]
    for k in range(6):
        st=Tracker(policy)
        for i in range(20):
            v=st.update(i*.02,[(True,i,i*.02)]*2,[True,True],probs[k],np.full(6,2.))
            assert v["reason"]=="outside-support" and not v["events"]
    return ["correct and reversed score streams preserve edge order; no recipe evaluation",
            "duplicate observation cannot enter","both lost","right required for two-hand seals",
            "left-only Heng eligible","outside-support never mapped to NO_SEAL"]


def main(dest):
    model=json.loads((dest/"model.json").read_bytes())
    mod=Portable(model,dest/"reference-state.pt").eval()
    torch.onnx.export(mod,(torch.zeros(1,118),torch.ones(1,118)),str(dest/"model.onnx"),
                      input_names=["geometry","valid"],output_names=["scores","supportRatio"],
                      dynamic_axes={s:{0:"frames"} for s in ("geometry","valid","scores","supportRatio")},
                      opset_version=13,dynamo=False)
    onnx.checker.check_model(str(dest/"model.onnx"))
    opts=ort.SessionOptions()
    opts.intra_op_num_threads=opts.inter_op_num_threads=1
    session=ort.InferenceSession(str(dest/"model.onnx"),opts,providers=["CPUExecutionProvider"])
    def compare(x):
        ts=tensors(x)
        with torch.inference_mode():
            native=[v.numpy() for v in mod(*ts)]
        portable=session.run(None,dict(zip(("geometry","valid"),[v.numpy() for v in ts])))
        return native,portable
    policy=model["policy"]
    checks=state_checks(policy)
    errs=dict(torchVsOnnxScore=0.,torchVsOnnxSupport=0.,torchVsStreamingScore=0.)
    differences=frames=event_count=0
    times=[]
    data=load_data(dest)
    plan,_,_=inputs()
    for r,t in zip(data,plan):
        assert r["id"]==t["id"]
        if not r["frames"]:
            continue
        (probs,dist),(onnx_p,onnx_d)=compare(r["x"])
        errs["torchVsOnnxScore"]=max(errs["torchVsOnnxScore"],float(np.max(abs(probs-onnx_p))))
        errs["torchVsOnnxSupport"]=max(errs["torchVsOnnxSupport"],float(np.max(abs(dist-onnx_d))))
        before,after=Tracker(policy),Tracker(policy)
        runtime=Stream(model)
        i=0
        with Path(t["file"]).open("rb") as f:
            for line in f:
                if not line.strip():
                    continue
                row=json.loads(line)
                if not t["start"]<=row["time"]<t["end"]:
                    continue
                anon=anonymous(row,t["start"])
                tick=time.perf_counter_ns()
                actual=runtime.step(anon)
                if frames>=100:
                    times.append((time.perf_counter_ns()-tick)/1e6)
                tm,obs,p=r["t"][i],r["o"][i],r["p"][i]
                a=before.update(tm,obs,p.copy(),probs[i],dist[i])
                b=after.update(tm,obs,p.copy(),onnx_p[i],onnx_d[i])
                keys=("milliseconds","candidate","active","events","reason")
                differences+=int(any(a[k]!=b[k] or a[k]!=actual[k] for k in keys))
                errs["torchVsStreamingScore"]=max(errs["torchVsStreamingScore"],float(max(abs(probs[i]-actual["scores"]))))
                event_count+=len(a["events"])
                i+=1
                frames+=1
        assert i==r["frames"]
    synth={}
    for mode in ("normal","missing","left-only","empty"):
        stream=[frame(i,mode) for i in range(0 if mode=="empty" else 20)]
        results=[]
        run([json.dumps(f) for f in stream],model,results.append)
        clock=ClockFilter()
        before,after=Tracker(policy),Tracker(policy)
        for f,actual in zip(stream,results):
            tm,p,obs=clock.clean(f)
            x,has=geometry(p[None],[obs])
            (ts,td),(ps,pd)=compare(x)
            a=before.update(tm,obs,has[0].copy(),ts[0],td[0])
            b=after.update(tm,obs,has[0].copy(),ps[0],pd[0])
            assert np.allclose(ts,actual["scores"],atol=2e-6) and np.allclose(ts,ps,atol=2e-6)
            assert all(a[k]==b[k]==actual[k] for k in ("reason","active","candidate","events"))
        synth[mode]=dict(summary=results[-1],reasons=sorted({v["reason"] for v in results[:-1]}))
    st=Stream(model)
    a=frame(0);a["target"]="NO_SEAL"
    try:
        st.step(a)
    except ValueError:
        checks.append("unexpected metadata rejected")
    else:
        raise AssertionError("metadata accepted")
    filt=ClockFilter()
    filt.clean(frame(5))
    _,broken,obs=filt.clean(frame(4))
    assert not np.isfinite(broken).any() and not any(h[0] for h in obs)
    checks.append("regressive hand observations masked before geometry")
    assert differences==0 and max(errs.values())<1e-5
    params=sum(p.numel() for p in mod.net.parameters())
    save(dest/"export-check.json",dict(errors=errs,frames=frames,attempts=len(plan),
         streamStateOrEventDifferences=differences,transitionCount=event_count,synthetic=synth,
         stateChecks=checks,onnx=onnx.__version__,onnxruntime=ort.__version__,opset=13,
         parameters=params,parameterBytes=params*4,onnxBytes=(dest/"model.onnx").stat().st_size,
         runtimeMs=dict(platform="Windows desktop CPU; NumPy Stream.step, B=1, one BLAS thread; excludes JSON and IO",
                        warmup=100,n=len(times),p50=float(np.percentile(times,50)),p95=float(np.percentile(times,95)))))
    print(frames,"dev frames;",event_count,"transitions;",differences,"state/event differences;",errs)


if __name__=="__main__":
    p=argparse.ArgumentParser()
    p.add_argument("--replay",action="store_true")
    args=p.parse_args()
    dest=OUT/"replay" if args.replay else OUT
    if (dest/"model.lock.json").exists():
        raise SystemExit("frozen; use --replay")
    main(dest)
