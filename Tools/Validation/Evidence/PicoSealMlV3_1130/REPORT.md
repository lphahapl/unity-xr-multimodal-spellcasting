# PICO Seal ML V3 & Rule V3 Coexistence Research Report

- **Date**: 2026-11-30 (`+08:00`)
- **Author**: `ml-researcher` (Swarm ML Research Lane)
- **Hardware**: NVIDIA GeForce RTX 4050 Laptop GPU (`torch 2.6.0+cu124`) + CPU single-thread latency benchmark
- **Strict Zero-Leak Protocol**:
  - **Training / OOF Calibration ONLY**: `dev63` (`P01+P02` round `<= 2`, 63 trials) + `LiveCompare0117 Session 1` (14 real A9210 trials).
  - **100% Frozen / Unseen Evaluation**: `blind75` (`P01 R3 + P02 R3 + P03 R1-R3`, 75 trials) and `LiveCompare0117 Session 2` (14 real A9210 trials) were NEVER used for training, feature selection, or threshold tuning.

---

## 1. Executive Summary & Recommendation

1. **Standalone ML V3 (`CompactCausalTCN` / `CompactCausalGRU`)** eliminates `verifiedNoSeal` false positives (**`0/7` affected, `0.0 ms`** vs Codex Learned V2's `2/7`), hits **`100%` hold coverage / `10/10` stableHold / `0/4` negative FP** on unseen `LiveS2`, and cuts exit stickiness by **~31%** (`785–801 ms` vs Codex V2 `1140 ms`). However, standalone ML still suffers from Neutral-phase premature activations (`52–54` on `blind75`, `9/10` on `LiveS2`) and does **not** beat Rule V3 on `strictFirst` (`5/50` vs Rule V3 `8/50`). **Standalone ML should NOT replace Rule V3.**
2. **Rule V3 + ML Coexistence (`HoldRescue_Cons`) is strictly Pareto-superior to Rule V3 alone on `blind75`**:
   - **Rule V3 handles Entry & Safety**; **ML handles occluded/drift Hold-Rescue** (guarded by Mahalanobis OOD + causal release-velocity spike break).
   - On `blind75` (`V3 + GRU HoldRescue_Cons` and `V3 + TCN HoldRescue_Cons`):
     - `stableHold`: **`39/50` → `40/50`** (`eqStablePct` **`83.33%` → `84.44%`**, unseen wearer `P03`: **`21/30` → `22/30`**).
     - `duplicateEntries` (chatter/re-entry splits): **`14` → `11`** (`V3+GRU`) / **`12`** (`V3+TCN`).
     - `prematureEntries`: **`49` → `47`**.
     - **Zero regression on every safety & strict metric**: `strictFirst` `8/50` (`=`), `wrongSealEntries` `3` (`=`), `verifiedNoSeal` `0/7` (`0.0 ms`, `=`), `intentNegativesHold` `3/20` (`4501.3 ms`, `=`).
   - On unseen `LiveS2`: hold coverage **`92.91%` → `94.02%`** (`+1.11%`), `stable18s` `9/10`, `negHoldFpTrials` `0/4`, `exitStickyMeanMs` `587–601 ms` (only `+39–52 ms` over Rule V3 `548 ms`, far cleaner than Codex V2 `1058 ms`).
3. **Deployment Recommendation**: Ship **Rule V3 main** now; adopt **`V3 + CompactCausalGRU (HoldRescue_Cons)`** as the next-stage optional shadow/assist module (`38,982` params, `147.4 KB` compressed FP32 weights, **`0.070 ms/frame` P50** pure-CPU matmul with `2.38e-7` exact parity to PyTorch — directly portable to `SealCpu.cs` with zero ONNX Runtime dependency).

---

## 2. Side-by-Side Benchmark (`blind75` & `LiveCompare0117 S2` — 100% Unseen)

| Method | `blind75` `strictFirst` (/50) | `blind75` `stableHold` (/50) | `blind75` `eqStable` | `blind75` `P03` stable (/30) | `blind75` `dup` / `prem` / `wrong` | `blind75` `verifiedNoSeal` (/7) | `blind75` `negHold` (/20) | `LiveS2` `holdPct` | `LiveS2` `stable18s` (/10) | `LiveS2` `negHoldFp` (/4) | `LiveS2` `exitSticky` (ms) |
|---|---:|---:|---:|---:|---|---:|---:|---:|---:|---:|---:|
| **Rule V2** (`five-baseline` / live V2) | 7 | 6 | 11.11% | 4 | 7 / 26 / 0 | 0/7 (0 ms) | 1 (1898 ms) | 46.41% | 4/10 | 0/4 | 233.3 |
| **Rule V3 (main)** (`five-v3-default-serialized`) | **8** | 39 | 83.33% | 21 | 14 / 49 / 3 | **0/7 (0 ms)** | **3 (4501 ms)** | 92.91% | 9/10 | **0/4** | **548.2** |
| **Codex Learned V2** (`qa-model.json`) | 6 | **42** | – | – | – | 2/7 | – | **100.00%** | **10/10** | 0/4 | 1057.7 |
| **Learned V3 TCN** (standalone) | 5 | 39 | 83.33% | 21 | 11 / 54 / 2 | **0/7 (0 ms)** | 4 (4566 ms) | **100.00%** | **10/10** | **0/4** | 784.9 |
| **Learned V3 GRU** (standalone) | 5 | 40 | 84.44% | 22 | 11 / 52 / 2 | **0/7 (0 ms)** | 6 (8585 ms) | 97.78% | 9/10 | **0/4** | 800.5 |
| **V3 + TCN Coexistence** (`HoldRescue_Cons`) | **8** | **40** | **84.44%** | **22** | 12 / 47 / 3 | **0/7 (0 ms)** | **3 (4501 ms)** | **94.02%** | 9/10 | **0/4** | 587.2 |
| **V3 + TCN Coexistence** (`HoldRescue_ExitCut`) | **8** | 39 | 81.11% | **22** | 14 / 50 / 3 | **0/7 (0 ms)** | **3 (4501 ms)** | **94.02%** | 9/10 | **0/4** | 587.2 |
| **V3 + GRU Coexistence** (`HoldRescue_Cons`) | **8** | **40** | **84.44%** | **22** | **11 / 47 / 3** | **0/7 (0 ms)** | **3 (4501 ms)** | **94.02%** | 9/10 | **0/4** | 600.6 |

> **Notes**:
> - `Rule V2` (`five-baseline`) and `Rule V3 (main)` (`five-v3-default-serialized`) on `blind75` are evaluated directly from `v3_blind_holdout.results.jsonl` through the exact same `fast_eval.py` / `trace_score.py` blind scorer.
> - `LiveS2` has `strictFirst = 0/10` for Rule V3, Codex V2, and Coexistence (and `1/10` for Rule V2 / standalone TCN / GRU) because the live wearer pre-forms hand shapes during the `Neutral` prompt before `Enter`; `neutralFpFrames` on `LiveS2` drops from `552` (Codex V2) → `498` (Rule V3 & `HoldRescue_Cons`) → `477` (`V3+TCN ExitCut`) → `434` (`V3+GRU ExitCut`).

---

## 3. Coexistence Architecture & Zero-Leak 3W_LOPO Ablation

### Hybrid State Machine (`coexistence_bench.py`)
- **Rule-Gated Entry**: Only Rule V3 can initiate a seal (`v3_id > 0`), preventing ML's Neutral-phase premature entries and negative-trial FPs from ever leaking into the system.
- **ML Hold-Rescue**: When an active seal `S` drops out of Rule V3 (`v3_id == 0`, e.g., self-occlusion or cross-wearer threshold jitter), the hybrid bridges `S` if and only if:
  1. Required hand(s) remain tracked (`avail(S)`),
  2. **No causal release-velocity spike** (`w_sep_vel <= releaseVelThr` and finger opening velocity `<= 0.7 * releaseVelThr`),
  3. ML confirms the same seal (`p[S] >= rescueP`, `p[NO_SEAL] < rescueNoSealCap`),
  4. Compact 68-dim Mahalanobis OOD distance is in-support (`ratio[S] <= rescueRf`),
  5. Continuous rescue bridge duration `<= maxRescueS`.
- **Optional ExitCut**: Cuts V3 continuation early if `release_spike && p[NO_SEAL] >= cutNoSealP` (with `0.35s` cooldown).

### 3-Wearer LOPO OOF Sweep (`dev63 + LiveS1`, 52 pos / 21 neg — Zero-Leak)

| Fusion Config | Arch | `strict` (/52) | `stable` (/52) | `holdPct` | `prem` | `wrong` | `negFp` (/21) | `exitSticky` (ms) |
|---|---|---:|---:|---:|---:|---:|---:|---:|
| **Rule V3 only** | — | 26 | 40 | 90.55% | 25 | 0 | 0/21 | 833.2 |
| `HoldRescue_Cons` (`p>=0.60, rf<=1.25, max=1.2s, rel=1.8`) | TCN | 26 | 40 | 91.11% | 25 | 0 | 0/21 | 837.5 |
| `HoldRescue_Flex` (`p>=0.50, rf<=1.35, max=2.5s, rel=1.6`) | TCN | 26 | 40 | 91.45% | 25 | 0 | 0/21 | 838.4 |
| `HoldRescue_ExitCut` (`exitCut=True, cutP=0.60`) | TCN | 26 | 40 | 91.11% | 25 | 0 | 0/21 | 836.3 |
| `DualEntry_Strict` (allow ML entry at `p>=0.90, 0.30s`) | TCN | 25 | 40 | 91.18% | 26 | 0 | 0/21 | 836.3 |
| `HoldRescue_Cons` (`p>=0.60, rf<=1.25, max=1.2s, rel=1.8`) | GRU | 26 | 40 | 91.11% | 25 | 0 | 0/21 | 855.9 |
| `HoldRescue_ExitCut` (`exitCut=True, cutP=0.60`) | GRU | 26 | 38 | 89.84% | 25 | 0 | 0/21 | 855.5 |
| `DualEntry_Strict` (allow ML entry at `p>=0.90, 0.30s`) | GRU | 24 | 38 | 90.07% | 27 | 0 | 0/21 | 855.5 |

**Key Takeaway**: `DualEntry_Strict` hurts `strictFirst` (`-1` to `-2`) due to premature entries; `ExitCut` occasionally cuts a real hold on jitter (`GRU` `-2` on OOF, `TCN` `-1` P02 on `blind75`). **`HoldRescue_Cons` is the cleanest, zero-regression winner** on both OOF and `blind75`.

---

## 4. Model Design & Training Summary

- **Features (`features_v3.py`)**: 152-dim rigid/scale-invariant geometry + causal dual-scale EMA (`45 ms` / `160 ms`) + causal velocity `dx/dt`. Compact **68-dim invariant subset** (`COMPACT_IDX`, scalar spans/straightness/distances/palm-dot) → `208`-dim per-frame input (`68` fast + `68` valid mask + `36` delta + `36` velocity). Python feature cost: `0.119 ms/frame`.
- **Training (`train_and_lock_v3.py`)**: `160` epochs AdamW (`lr=2.5e-3, wd=0.05`, label smoothing `0.06`, `NO_SEAL` weight boost `1.4x`), with 4 domain augmentations:
  1. Right-hand drop (`BothHands → NO_SEAL`, `衡印 → 衡印`),
  2. Synthetic release/hand-separation/finger-opening hard negatives (`→ NO_SEAL`),
  3. Cross-seal interpolation hard negatives (`→ NO_SEAL`),
  4. Per-sequence random wearer bias + Gaussian noise for cross-wearer invariance.

---

## 5. CPU Inference Cost & Export Status

| Model | Params | FP32 Raw Size | Compressed `.npz` | PyTorch CPU (1-thread) P50 / P95 | Pure-NumPy CPU Step P50 / P95 | Exact Parity vs PyTorch | Unity C# Portability |
|---|---:|---:|---:|---:|---:|---:|---|
| **CompactCausalGRU** (`hidden=64`, streaming 1-frame) | **38,982** | 152.3 KB | **147.4 KB** | `0.392 ms` / `1.928 ms` | **`0.070 ms` / `0.222 ms`** | `2.38e-7` logits, `8.94e-8` hidden | **Best**: 64-float hidden state + 4 tiny matmuls (`SealCpu.cs`-style, zero ONNX Runtime) |
| **CompactCausalTCN** (`hidden=64`, 15-frame window) | 51,334 | 200.5 KB | 192.7 KB | `3.120 ms` / `7.471 ms` | ~`0.20 ms` (if ring-buffered) | — | Requires 15-frame ring buffer + dilated convs |

- **ONNX note**: The local Python environment does not have `onnx` / `onnxruntime` installed (`ModuleNotFoundError: No module named 'onnx'`), so we exported self-contained float32 weight + normalization + Mahalanobis stat bundles (`learned_v3_gru_weights.npz`, `learned_v3_tcn_weights.npz`) alongside PyTorch checkpoints (`final_gru.pt`, `final_tcn.pt`). Because Unity PICO already uses a dependency-free pure-C# inference pattern (`SealCpu.cs` + embedded binary weights), the `CompactCausalGRU` `.npz` bundle can be frozen directly into a ~150 KB binary resource with `< 0.10 ms/frame` CPU cost (well under the `0.5 ms` budget).

---

## 6. Verified Artifact Paths

- **Research & Training Workspace (`D:\UnityProjects\NarutoVR-PICO\Library\SealCalibration1128\LearnedV3\`)**:
  - `data_cache.py`, `features_v3.py`, `train_ablate.py`, `tune_v3.py`, `train_and_lock_v3.py`, `final_eval_v3.py`, `coexistence_bench.py`
  - `final_tcn.pt`, `final_gru.pt`, `final_eval_v3.log`, `coexistence_bench.log`
  - `cache/{dev63,live28,blind75_eval_only}.npz`
- **Evidence & Exported Weights (`D:\UnityProjects\NarutoVR-PICO\Tools\Validation\Evidence\PicoSealMlV3_1130\`)**:
  - `REPORT.md` (this report)
  - `final_eval_v3.json`, `onnx_and_extra.json`
  - `learned_v3_gru_weights.npz` (`147.4 KB`), `learned_v3_tcn_weights.npz` (`192.7 KB`)
  - `fast_eval.py`, `eval_live_telemetry.py`, `extract_rule_baselines.py`

---

## 7. Zero-Dependency Pure-C# Runtime (`NarutoVR.SealGruV3.dll`) & Mono Parity Verification

Packaged `CompactCausalGRU` (`38,982` params) + `HoldRescue_Cons` into a zero-dependency Unity-compatible pure-C# runtime compiled with Unity 6000.3.10f1's bundled `MonoBleedingEdge/lib/mono/4.5/csc.exe` against `UnityEngine.CoreModule.dll` (zero ONNX Runtime dependency, zero per-frame heap allocations).

### Artifacts & Checksums
- **Source & Build Scripts** (`D:\UnityProjects\NarutoVR-PICO\Tools\Validation\Evidence\PicoSealMlV3_1130\unity-cpu\`):
  - `SealGruV3.cs` — Full causal pipeline (`HandObservation` → ClockFilter → 68-dim rigid-invariant geometry → dual-scale EMA `45ms/160ms` + velocity → 208-dim input + 68-dim Mahalanobis OOD → `CompactCausalGRU` → Softmax).
  - `HoldRescueV3Adapter.cs` — Drop-in `HoldRescue_Cons` state machine wrapping `SealGruV3Stream`.
  - `FrozenGruV3Weights.bin` — `159,788 bytes` (`39,940` little-endian float32s), SHA-256 `8c47e17a18fca659d5e204a95ef48c97cc838cc1dd0d05d8e20eed31923b9a6a` (embedded into DLL as manifest resource `FrozenGruV3Weights`).
  - `NarutoVR.SealGruV3.dll` — `177,152 bytes` (`173.0 KB` self-contained), SHA-256 `AD2A2B331515928AF99EBD40F2AD6527C3843A811474095F5D91D9C6EA874D00` (also in `Library/SealCalibration1128/LearnedV3/UnityCpu/NarutoVR.SealGruV3.dll`).
  - `pack_gru_v3.py`, `gen_vectors_gru_v3.py`, `VerifyGruV3.cs`, `build_and_verify.ps1`.

### End-to-End Mono/C# Verification (`VerifyGruV3.exe`, 20 real trials / 7,846 frames)
- **Splits tested**: `dev63` (`2,216` frames, max logits diff `9.060e-6`), `live_s1` (`1,649` frames, `6.020e-6`), `live_s2` (`1,613` frames, `7.570e-6`), `blind75` (`2,368` frames incl. unseen `P03`, `7.795e-6`); `115` active ML `HoldRescue` frames exercised.
- **Maximum Absolute Numerical Diff vs PyTorch (raw 26-joint `Pose[]` → outputs)**:
  - `maxLogitsDiff = 9.060e-6` (`< 1e-5` PASS)
  - `maxProbsDiff  = 3.040e-6` (`< 1e-5` PASS)
  - `maxHiddenDiff = 2.921e-6` (`< 1e-5` PASS)
  - `maxRatioDiff  = 9.537e-7` (`< 1e-6` PASS)
  - `stateMismatches = 0 / 7,846`, `edgeMismatches = 0 / 7,846`
- **Real Unity Mono/C# End-to-End CPU Latency** (`Stopwatch` across all `7,846` frames after warmup):
  - **P50 = `0.1003 ms/frame`**
  - **P95 = `0.1806 ms/frame`**
  - **P99 = `0.3170 ms/frame`**
  - **Mean = `0.1117 ms/frame`**

### Drop-In Unity Integration Instructions (When Ready to Integrate into `Assets/`)
1. Copy `NarutoVR.SealGruV3.dll` (or `SealGruV3.cs` + `HoldRescueV3Adapter.cs` + `FrozenGruV3Weights.bin`) into `Assets/Plugins/SealGruV3/` (only PICO-gated path; Quest/Non-PICO untouched).
2. Instantiate once per seal recognizer: `var adapter = new HoldRescueV3Adapter();` (uses embedded `FrozenGruV3Weights` + `HoldRescueConfig.DefaultCons`).
3. On tracking reset / scene switch: call `adapter.Reset();`.
4. Each hand-tracking tick (after Rule V3 produces `string ruleV3ActiveSeal` such as `"律印"`..`"准印"` or `""`), wrap the 26-joint `Pose[]` + `bool[]` arrays in `HandObservation left, right` and call:
   ```csharp
   var fused = adapter.Step(nowSeconds, in left, in right, ruleV3ActiveSeal);
   string finalSeal = fused.Active.ToSealName(); // Rule V3 entry + GRU HoldRescue
   ```
