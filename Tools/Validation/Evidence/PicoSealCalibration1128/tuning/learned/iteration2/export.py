"""Export the numeric head. Geometry, causal filtering and hysteresis remain in candidate.py."""
import os
os.environ["OPENBLAS_NUM_THREADS"]="1"
import sys
import json
import time
from pathlib import Path
from experiment import DEST,OUT,CLASSES,load_data,transform,torch,nn,Network,write,sha,inputs,freeze,PIN
from candidate import Candidate
from cases import stream
from prepare_dev import anonymous
sys.path.insert(0,str(OUT/"export-deps"))
import onnx
import onnxruntime as ort
import numpy as np
from export_check import Portable,tensors

class Head(Portable):
    def __init__(self,m,state):
        nn.Module.__init__(self)
        layers=[]
        for i,layer in enumerate(m["layers"]):
            if i:layers.append(nn.ReLU())
            layers.append(nn.Linear(len(layer["w"][0]),len(layer["b"])))
        self.net=nn.Sequential(*layers)
        self.net.load_state_dict(torch.load(state,weights_only=True,map_location="cpu"))
        for name in ("mean","scale","centers","radii"):self.register_buffer(name,torch.tensor(m[name],dtype=torch.float32))

from fixtures import frame


def run():
    freeze.verify(PIN)
    m=json.loads((DEST/"qa-model.json").read_bytes())
    state={}
    for i,l in enumerate(m["layers"]):
        state[str(2*i)+".weight"]=torch.tensor(l["w"],dtype=torch.float32)
        state[str(2*i)+".bias"]=torch.tensor(l["b"],dtype=torch.float32)
    torch.save(state,DEST/"reference-state.pt")
    module=Head(m,DEST/"reference-state.pt").eval()
    dims=len(m["mean"])
    torch.onnx.export(module,(torch.zeros(1,dims),torch.ones(1,dims)),str(DEST/"model.onnx"),
        input_names=["geometry","valid"],output_names=["scores","supportRatio"],
        dynamic_axes={s:{0:"frames"} for s in ("geometry","valid","scores","supportRatio")},opset_version=13,dynamo=False)
    onnx.checker.check_model(str(DEST/"model.onnx"))
    cfg=ort.SessionOptions();cfg.intra_op_num_threads=cfg.inter_op_num_threads=1
    sess=ort.InferenceSession(str(DEST/"model.onnx"),cfg,providers=["CPUExecutionProvider"])
    net=Network(m);maxp=maxd=0;dif=0;total=0;checked=0;count=0;times=[]
    plan,_,_=inputs()
    hashes=json.loads((OUT/"development-inputs.json").read_bytes())["raw"]
    for r,t in zip(load_data(),plan):
        rr=transform(r,m["kind"]);x=rr["x"]
        if not len(x):continue
        p,d=net.predict(x)
        po,do=sess.run(None,dict(geometry=np.nan_to_num(x),valid=np.isfinite(x).astype("f")))
        maxp=max(maxp,float(abs(p-po).max()));maxd=max(maxd,float(abs(d-do).max()))
        a=stream(rr,p,d,m["policy"]);b=stream(rr,po,do,m["policy"])
        keys=("reason","candidate","active","events","milliseconds")
        dif+=sum(any(u[k]!=v[k] for k in keys) for u,v in zip(a,b))
        total+=len(x);count+=sum(len(u["events"]) for u in a)
        if r["trial"] in (6,29):
            path=Path(t["file"]);assert sha(path)==hashes[path.relative_to(freeze.REPO).as_posix()]
            st=Candidate(m)
            with path.open("rb") as f: raw=[row for line in f if line.strip() for row in [json.loads(line)] if t["start"]<=row["time"]<t["end"]]
            assert len(raw)==len(a)
            for u,row in zip(a,raw):
                anon=anonymous(row,t["start"])
                tic=time.perf_counter_ns();v=st.step(anon);times.append((time.perf_counter_ns()-tic)/1e6)
                maxp=max(maxp,float(np.max(abs(np.array(u["scores"])-v["scores"]))))
                dif+=int(any(u[k]!=v[k] for k in keys));checked+=1
    for mode in ("normal","missing","left-only"):
        st=Candidate(m)
        seq=[st.step(frame(i,mode)) for i in range(20)]
        if mode=="missing":assert all(a["reason"]=="unobserved" and not a["events"] for a in seq)
    assert dif==0 and max(maxp,maxd)<1e-5
    write("export.json",dict(n=total,rawCliKernelFrames=checked,stateDifferences=dif,edges=count,
        maximumScoreDifference=maxp,maximumSupportDifference=maxd,parameters=sum(p.numel() for p in module.net.parameters()),
        netBytes=(DEST/"model.onnx").stat().st_size,modelSha=sha(DEST/"qa-model.json"),onnxSha=sha(DEST/"model.onnx"),
        version=dict(python=sys.version,torch=torch.__version__,numpy=np.__version__,onnx=onnx.__version__,ort=ort.__version__),
        desktopPrewarmedPythonB1=dict(warmupDiscarded=100,n=len(times)-100,p50Ms=float(np.median(times[100:])),
        p95Ms=float(np.percentile(times[100:],95)),scope="NumPy Step incl geometry, causal history and hysteresis; excludes JSON parse")))
    print("Verified",total,"numeric rows and",checked,"raw frames;",dif,"decision differences")
if __name__=="__main__":
    from experiment import require_unfrozen
    require_unfrozen()
    run()
