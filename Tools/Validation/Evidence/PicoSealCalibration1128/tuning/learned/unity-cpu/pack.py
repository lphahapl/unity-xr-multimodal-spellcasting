"""Offline lossless pack of the exact frozen parameters for a managed assembly resource."""
import hashlib
import json
from pathlib import Path
import struct
import sys

SRC = Path(__file__).resolve().parent
sys.path.insert(0, str(SRC.parent))
import freeze

PIN = "8dd94c32c2f71db3d5e6d1a46581192599b430f82e92cb5bd029e70044a1f3a1"
PIN_MODEL = "30eb09fe5b18a85dfaa168e5e4247180ce7ab9abd4122fa24ef122acb74a3d81"
OUT = freeze.OUT/"UnityCpu"


def pack():
    freeze.verify(PIN)
    raw = (freeze.OUT/"model.json").read_bytes()
    assert hashlib.sha256(raw).hexdigest() == PIN_MODEL
    model = json.loads(raw)
    assert model["classes"] == ["NO_SEAL","律印","规印","衡印","矩印","准印"]
    data = bytearray(struct.pack("<i", 1))

    def add(values, length):
        assert len(values) == length
        data.extend(struct.pack("<" + "f"*length, *values))

    add(model["mean"], 118)
    add(model["scale"], 118)
    for layer, outputs, inputs in zip(model["layers"], (32, 6), (236, 32)):
        assert len(layer["w"]) == outputs
        for row in layer["w"]:
            add(row, inputs)
        add(layer["b"], outputs)
    for center in model["centers"]:
        add(center, 118)
    add(model["radii"], 6)
    fields = ("enterP","exitP","margin","radiusFactor","enterS","exitS")
    data.extend(struct.pack("<6d", *(model["policy"][k] for k in fields)))
    OUT.mkdir(exist_ok=True)
    (OUT/"FrozenSealWeights.bin").write_bytes(data)
    print(len(data), "embedded bytes extracted from verified model.json")


if __name__ == "__main__":
    pack()
