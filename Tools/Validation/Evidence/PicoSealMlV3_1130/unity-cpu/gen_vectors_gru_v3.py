"""Generate binary PyTorch reference vectors across dev63, LiveCompare0117, and blind75 for VerifyGruV3.exe."""
import json
import struct
import sys
from pathlib import Path
import numpy as np
import torch
import torch.nn.functional as F

REPO = Path(r"D:\UnityProjects\NarutoVR-PICO")
LEARNED = REPO / "Library/SealCalibration1128/LearnedV3"
CACHE = LEARNED / "cache"
EV = REPO / "Tools/Validation/Evidence/PicoSealMlV3_1130"
V3_DEV_DIR = REPO / "Library/SealCalibration1128/RuleV3Development"
V3_BLIND_JSONL = Path(r"C:\Users\鲁迅\.gemini\antigravity\brain\0977fc25-f5cd-4e4e-9b04-e46b5d0426ca\scratch\v3_blind_holdout.results.jsonl")
OUT_VEC = LEARNED / "UnityCpu/gru-v3-vectors.bin"

sys.path.insert(0, str(LEARNED))
sys.path.insert(0, str(EV))

import features_v3 as fv3
import tune_v3 as tv3
import coexistence_bench as cb

CLASSES = fv3.CLASSES
CFG_CONS = dict(rescueP=0.60, rescueRf=1.25, rescueNoSealCap=0.40, maxRescueS=1.20, releaseVelThr=1.8, exitCut=False)


def run_gru_step_by_step(model, F_tr):
    """Run CompactCausalGRU frame-by-frame to capture exact hidden states & logits."""
    n = len(F_tr)
    logits_out = np.zeros((n, 6), dtype=np.float32)
    hidden_out = np.zeros((n, 64), dtype=np.float32)
    h = torch.zeros(1, 1, 64, dtype=torch.float32)
    with torch.no_grad():
        for i in range(n):
            x = torch.from_numpy(F_tr[i]).view(1, 1, 208)
            lg, h = model(x, h)
            logits_out[i] = lg.view(-1).numpy()
            hidden_out[i] = h.view(-1).numpy()
    probs_out = F.softmax(torch.from_numpy(logits_out), dim=-1).numpy().astype(np.float32)
    return logits_out, probs_out, hidden_out


def select_trials():
    selected = []

    # 1. dev63: 6 trials (all 5 seals + 1 negative)
    dev_npz = np.load(CACHE / "dev63.npz")
    dev_meta = json.loads((CACHE / "dev63_meta.json").read_text("utf8"))
    v3_dev = cb.load_v3_transitions_map(
        [V3_DEV_DIR / "v3-dev-P01.results.jsonl", V3_DEV_DIR / "v3-dev-P02.results.jsonl"],
        "five-v3-default-serialized",
    )
    seen = set()
    for m in dev_meta:
        key = m["expected"]
        if key not in seen:
            seen.add(key)
            idx = str(m["idx"])
            t_rel = dev_npz[f"{idx}_times_rel"]
            v3_ids = cb.transitions_to_frame_states(t_rel, v3_dev.get(m["id"], []))
            selected.append(("dev63", m["id"], dev_npz, idx, v3_ids))
        if len(seen) >= 6:
            break

    # 2. LiveCompare0117: 4 trials from S1 + 4 trials from S2
    live_npz = np.load(CACHE / "live28.npz", allow_pickle=True)
    live_meta = json.loads((CACHE / "live28_meta.json").read_text("utf8"))
    for s_idx in (0, 1):
        sub = [m for m in live_meta if m["session_idx"] == s_idx]
        for pick in (0, 2, 5, 6):  # seals + natural-open + fist
            m = sub[pick]
            idx = str(m["idx"])
            v3_ids = cb.rec_strings_to_ids(live_npz[f"{idx}_v3_rec"])
            selected.append((f"live_s{s_idx+1}", f"s{s_idx+1}.{m['trial']}.{m['target']}", live_npz, idx, v3_ids))

    # 3. blind75: 6 trials (2 P01, 2 P02, 2 P03 unseen wearer)
    b_npz = np.load(CACHE / "blind75_eval_only.npz")
    b_meta = json.loads((CACHE / "blind75_meta_eval_only.json").read_text("utf8"))
    v3_blind = cb.load_v3_transitions_map([V3_BLIND_JSONL], "five-v3-default-serialized")
    per_p = {"P01": 0, "P02": 0, "P03": 0}
    for a in b_meta:
        p = a["participant"]
        if p in per_p and per_p[p] < 2 and a["target"] in fv3.SEALS:
            per_p[p] += 1
            idx = str(a["idx"])
            t_rel = b_npz[f"{idx}_times_rel"]
            v3_ids = cb.transitions_to_frame_states(t_rel, v3_blind.get(a["sampleId"], []))
            selected.append(("blind75", a["sampleId"], b_npz, idx, v3_ids))
    return selected


def main():
    ckpt = torch.load(LEARNED / "final_gru.pt", map_location="cpu", weights_only=False)
    model = tv3.CompactCausalGRU(in_dim=208, hidden=64, dropout=0.0)
    model.load_state_dict(ckpt["state"])
    model.eval()
    mean, scale = ckpt["mean"], ckpt["scale"]
    centers, inv_vars, radii = ckpt["centers"], ckpt["inv_vars"], ckpt["radii"]

    trials = select_trials()
    OUT_VEC.parent.mkdir(parents=True, exist_ok=True)
    buf = bytearray()
    buf.extend(b"GVEC")
    buf.extend(struct.pack("<ii", 1, len(trials)))

    total_frames = 0
    for split, tid, npz, idx, v3_ids in trials:
        t_rel = npz[f"{idx}_times_rel"].astype(np.float64)
        pos = npz[f"{idx}_pos"].astype(np.float32)
        valid = npz[f"{idx}_valid"].astype(np.uint8)
        flags = npz[f"{idx}_flags"].astype(np.uint8)
        versions = npz[f"{idx}_versions"].astype(np.int32)
        stamps = npz[f"{idx}_stamps_rel"].astype(np.float64)

        feat = fv3.transform_trial_sequence(t_rel, pos, valid.astype(bool), flags.astype(bool), versions, stamps)
        F_tr = tv3.make_compact_seq_features(feat["x_fast"], feat["x_delta"], feat["dx_dt"], mean, scale)
        logits, probs, hidden = run_gru_step_by_step(model, F_tr)
        ratios = tv3.mahalanobis_ratio_compact(feat["x_fast"], mean, scale, centers, inv_vars, radii).astype(np.float32)
        states, edges = cb.run_coexistence_on_trial(
            t_rel, feat["present"], feat["pair_ok"], feat["dx_dt"], v3_ids, probs, ratios, CFG_CONS
        )
        edge_at = {}
        for tm, k in edges:
            edge_at[round(float(tm), 9)] = CLASSES.index(k) if k in CLASSES else 0

        name_bytes = f"{split}:{tid}".encode("utf8")
        n = len(t_rel)
        total_frames += n
        buf.extend(struct.pack("<ii", len(name_bytes), n))
        buf.extend(name_bytes)
        for i in range(n):
            buf.extend(struct.pack("<d", float(t_rel[i])))
            for s in range(2):
                buf.extend(struct.pack("<BBBid", int(flags[i, s, 0]), int(flags[i, s, 1]), int(flags[i, s, 2]), int(versions[i, s]), float(stamps[i, s])))
                buf.extend(valid[i, s].tobytes())
                buf.extend(np.ascontiguousarray(pos[i, s], dtype="<f4").tobytes())
            st_id = CLASSES.index(states[i]) if states[i] in CLASSES else 0
            has_edge = 1 if round(float(t_rel[i]), 9) in edge_at else 0
            edge_id = edge_at.get(round(float(t_rel[i]), 9), 0)
            buf.extend(struct.pack("<iiii", int(v3_ids[i]), st_id, has_edge, edge_id))
            buf.extend(np.ascontiguousarray(logits[i], dtype="<f4").tobytes())
            buf.extend(np.ascontiguousarray(probs[i], dtype="<f4").tobytes())
            buf.extend(np.ascontiguousarray(ratios[i], dtype="<f4").tobytes())
            buf.extend(np.ascontiguousarray(hidden[i], dtype="<f4").tobytes())

    OUT_VEC.write_bytes(buf)
    print(f"Wrote {OUT_VEC}: {len(trials)} trials, {total_frames} frames, {len(buf)/1024/1024:.2f} MB")


if __name__ == "__main__":
    main()
