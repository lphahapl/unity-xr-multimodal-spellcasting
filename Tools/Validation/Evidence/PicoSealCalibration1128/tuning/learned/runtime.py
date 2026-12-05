"""Causal upstream recognizer. numpy only. One Stream per physical attempt."""
import json
import math
from pathlib import Path

import numpy as np

CLASSES = ["NO_SEAL", "律印", "规印", "衡印", "矩印", "准印"]
HENG = 3
HANDS = ("left", "right")
FIELDS = {"connected", "tracked", "fresh", "version", "observedAt", "joints", "jointValid"}
ROOTS = [3, 7, 12, 17, 22]
TIPS = [5, 10, 15, 20, 25]
TTL = .120
SKEW = .060
OUT = Path(__file__).resolve().parents[6] / "Library/SealCalibration1128/LearnedExperiment"


def decode(frame):
    if set(frame) != {"time", *HANDS}:
        raise ValueError("anonymous frame keys")
    now = frame["time"]
    if not math.isfinite(now) or now < 0:
        raise ValueError("attempt-relative seconds required")
    positions, observations = [], []
    for side in HANDS:
        h = frame[side]
        if set(h) != FIELDS or len(h["joints"]) != 26 or len(h["jointValid"]) != 26:
            raise ValueError("anonymous hand schema")
        if any(type(b) is not bool for b in [h["connected"], h["tracked"], h["fresh"], *h["jointValid"]]):
            raise ValueError("boolean tracking flags required")
        stamp, version = h["observedAt"], h["version"]
        if not math.isfinite(stamp) or type(version) is not int:
            raise ValueError("invalid observation")
        current = h["connected"] and h["tracked"] and h["fresh"] and 0 <= now-stamp <= TTL
        p = np.full((26, 3), np.nan, np.float32)
        for i, j in enumerate(h["joints"]):
            if set(j) != {"position"} or set(j["position"]) != {"x", "y", "z"}:
                raise ValueError("only joint.position.xyz is accepted")
            if current and h["jointValid"][i]:
                xyz = [j["position"][k] for k in "xyz"]
                if all(math.isfinite(v) for v in xyz):
                    p[i] = xyz
        positions.append(p)
        observations.append((current, version, stamp))
    return now, np.stack(positions), observations


class ClockFilter:
    """Ignore a malformed hand before it can affect either hand features."""
    def __init__(self):
        self.versions = [None, None]
        self.stamps = [-math.inf, -math.inf]

    def clean(self, frame):
        now, positions, observations = decode(frame)
        for i, (current, version, stamp) in enumerate(observations):
            if not current:
                continue
            inconsistent = (stamp == self.stamps[i]) != (version == self.versions[i])
            if stamp < self.stamps[i] or inconsistent:
                positions[i] = np.nan
                observations[i] = (False, version, stamp)
            else:
                self.versions[i], self.stamps[i] = version, stamp
        return now, positions, observations


def unit(v):
    length = np.linalg.norm(v, axis=-1, keepdims=True)
    return v / np.where(length > 1e-6, length, np.nan)


def geometry(p, observations):
    """Vectorized over independent frames; no reductions over the time axis."""
    n = len(p)
    features, axes, sizes, present = [], [], [], []
    for side in range(2):
        q = p[:, side]
        width = q[:, 7] - q[:, 22]
        scale = np.linalg.norm(width, axis=-1)
        scale = np.where((scale > .015) & (scale < .18), scale, np.nan)
        x = unit(width)
        z = unit(np.cross(x, (q[:, 7]+q[:, 22])*.5-q[:, 1]))
        y = np.cross(z, x)
        basis = np.stack([x, y, z], axis=-1)
        sizes.append(scale)
        axes.append(basis)
        tips, roots = q[:, TIPS], q[:, ROOTS]
        span = tips - roots
        local = lambda v: (v @ basis) / scale[:, None, None]
        features.extend([local(span), unit(q[:, [4,8,13,18,23]]-roots) @ basis,
                         np.linalg.norm(tips-q[:, 1:2], axis=-1)/scale[:, None],
                         np.linalg.norm(tips[:, 1:]-tips[:, :1], axis=-1)/scale[:, None],
                         np.linalg.norm(span, axis=-1)/scale[:, None]])
        present.append(np.isfinite(basis).all(axis=(1,2)) & (np.isfinite(q[:, TIPS, 0]).sum(1)>=2))
    pair_ok = np.array([bool(l[0] and r[0] and abs(l[2]-r[2])<=SKEW) for l,r in observations])
    scale = (sizes[0]+sizes[1])*.5
    delta = p[:,1,[1,0,5,10,15,20,25]] - p[:,0,[1,0,5,10,15,20,25]]
    pair = np.concatenate([(delta @ axes[0] / scale[:,None,None]).reshape(n,-1),
                           (axes[0].transpose(0,2,1) @ axes[1]).reshape(n,-1)], axis=1)
    pair[~pair_ok] = np.nan
    features.append(pair)
    return np.concatenate([a.reshape(n,-1) for a in features],axis=1), np.stack(present,axis=1)


class Network:
    def __init__(self, model):
        self.model = model
        self.mean = np.asarray(model["mean"], np.float32)
        self.scale = np.asarray(model["scale"], np.float32)
        self.layers = [(np.asarray(v["w"], np.float32), np.asarray(v["b"], np.float32))
                       for v in model["layers"]]
        self.centers = np.asarray(model["centers"],np.float32)
        self.radii = np.asarray(model["radii"],np.float32)

    def predict(self, x):
        mask = np.isfinite(x)
        z = np.where(mask, np.clip((x-self.mean)/self.scale,-5,5), 0)
        h = np.concatenate([z, mask.astype(np.float32)],axis=1)
        for index,(w,b) in enumerate(self.layers):
            h = h @ w.T + b
            if index+1 < len(self.layers):
                h = np.maximum(0,h)
        prob = np.exp(h-h.max(axis=1,keepdims=True))
        prob /= prob.sum(axis=1,keepdims=True)
        dist = np.sqrt((((z[:,None,:]-self.centers)**2)*mask[:,None,:]).sum(axis=2)
                       /np.maximum(mask.sum(axis=1,keepdims=True),1))
        return prob, dist/self.radii


class Tracker:
    def __init__(self, policy):
        self.policy = policy
        self.now = None
        self.used = [-math.inf,-math.inf]
        self.pending = self.active = 0
        self.began = self.loss = None

    def update(self, now, obs, present, prob, distance):
        if self.now is not None and now < self.now:
            raise ValueError("frame order")
        gap = self.now is not None and now-self.now > TTL
        self.now = now
        events = []
        def event(key):
            events.append({"key": CLASSES[key] if key else "", "milliseconds":round(now*1000,1)})
        def available(c):
            return present[0] and (c==HENG or (present[1] and abs(obs[0][2]-obs[1][2])<=SKEW))
        if self.active and (gap or not available(self.active)):
            event(0)
            self.active = 0
            self.loss = None
        best = int(np.argmax(prob))
        margin = float(prob[best]-np.partition(prob,-2)[-2])
        threshold = self.policy["exitP"] if best and self.active==best else self.policy["enterP"]
        if not available(best):
            reason = "unobserved"
        elif distance[best] > self.policy["radiusFactor"]:
            reason = "outside-support"
        elif prob[best] < threshold or margin < self.policy["margin"]:
            reason = "ambiguous"
        elif not best:
            reason = "no-seal"
        else:
            reason = "pass"
        candidate = best if reason=="pass" else 0
        if self.active and candidate!=self.active:
            if self.loss is None:
                self.loss = now
            if now-self.loss >= self.policy["exitS"]:
                event(0)
                self.active = 0
        else:
            self.loss = None
        if gap or not candidate or candidate!=self.pending:
            self.began = None
            self.used = [-math.inf,-math.inf]
        self.pending = candidate
        if candidate:
            hands = (0,) if candidate==HENG else (0,1)
            if all(obs[i][2]>self.used[i] for i in hands):
                stamp = min(obs[i][2] for i in hands)
                if self.began is None or any(obs[i][2]-self.used[i]>TTL for i in hands):
                    self.began = stamp
                for i in hands:
                    self.used[i]=obs[i][2]
                if not self.active and stamp-self.began >= self.policy["enterS"]:
                    self.active = candidate
                    self.loss = None
                    event(candidate)
        return dict(milliseconds=round(now*1000,1), scores=prob.tolist(), reason=reason,
                    candidate=CLASSES[candidate] if candidate else "", active=CLASSES[self.active] if self.active else "",
                    events=events)


class Stream:
    def __init__(self, model):
        self.clock = ClockFilter()
        self.net = Network(model)
        self.tracker = Tracker(model["policy"])

    def step(self, frame):
        now,p,obs = self.clock.clean(frame)
        x, present = geometry(p[None], [obs])
        prob, dist = self.net.predict(x)
        return self.tracker.update(now, obs, present[0], prob[0], dist[0])


def run(lines, model, emit):
    stream = Stream(model)
    changes, count = [], 0
    for line in lines:
        result = stream.step(json.loads(line))
        emit(dict(type="frame", **result))
        changes.extend(result["events"])
        count += 1
    emit(dict(type="attempt", frames=count, labTransitions=changes,
              recognized=[e for e in changes if e["key"]], skillGate="unavailable"))


if __name__=="__main__":
    import argparse
    import sys
    parser = argparse.ArgumentParser(description="One anonymous JSONL attempt on stdin, UTF-8 JSONL on stdout")
    parser.add_argument("--model",type=Path,default=OUT/"model.json")
    args = parser.parse_args()
    run(sys.stdin.buffer,json.loads(args.model.read_bytes()),lambda r:print(json.dumps(r,allow_nan=False)))
