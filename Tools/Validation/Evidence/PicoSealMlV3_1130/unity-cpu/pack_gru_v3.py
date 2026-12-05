"""Pack learned_v3_gru_weights.npz into FrozenGruV3Weights.bin for zero-dependency C# SealGruV3.cs."""
import hashlib
import struct
from pathlib import Path
import numpy as np

REPO = Path(r"D:\UnityProjects\NarutoVR-PICO")
EV = REPO / "Tools/Validation/Evidence/PicoSealMlV3_1130"
NPZ_PATH = EV / "learned_v3_gru_weights.npz"
OUT_BIN = EV / "unity-cpu/FrozenGruV3Weights.bin"
LIB_BIN = REPO / "Library/SealCalibration1128/LearnedV3/UnityCpu/FrozenGruV3Weights.bin"

ORDER = [
    ("stat_mean", (68,)),
    ("stat_scale", (68,)),
    ("stat_centers", (6, 68)),
    ("stat_inv_vars", (6, 68)),
    ("stat_radii", (6,)),
    ("w_proj.0.weight", (64, 208)),
    ("w_proj.0.bias", (64,)),
    ("w_proj.1.weight", (64,)),
    ("w_proj.1.bias", (64,)),
    ("w_gru.weight_ih_l0", (192, 64)),
    ("w_gru.bias_ih_l0", (192,)),
    ("w_gru.weight_hh_l0", (192, 64)),
    ("w_gru.bias_hh_l0", (192,)),
    ("w_norm.weight", (64,)),
    ("w_norm.bias", (64,)),
    ("w_head.weight", (6, 64)),
    ("w_head.bias", (6,)),
]


def main():
    d = np.load(NPZ_PATH)
    buf = bytearray()
    # Header: magic(4) + version(i32) + d_comp(i32) + d_vel(i32) + in_dim(i32) + hidden(i32) + classes(i32)
    buf.extend(b"SGRU")
    buf.extend(struct.pack("<iiiiii", 1, 68, 36, 208, 64, 6))
    total_floats = 0
    for key, shape in ORDER:
        arr = np.ascontiguousarray(d[key], dtype="<f4")
        assert arr.shape == shape, f"{key}: expected {shape}, got {arr.shape}"
        assert np.isfinite(arr).all(), f"{key}: non-finite values"
        buf.extend(arr.tobytes())
        total_floats += arr.size

    OUT_BIN.parent.mkdir(parents=True, exist_ok=True)
    LIB_BIN.parent.mkdir(parents=True, exist_ok=True)
    OUT_BIN.write_bytes(buf)
    LIB_BIN.write_bytes(buf)
    sha = hashlib.sha256(buf).hexdigest()
    print(f"Packed {OUT_BIN} ({len(buf)} bytes, {total_floats} floats) sha256={sha}")


if __name__ == "__main__":
    main()
