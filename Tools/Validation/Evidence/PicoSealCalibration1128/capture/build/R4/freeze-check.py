"""Check frozen camera/encoder bytes against both staged source and the author's original for the actual APK."""
import json,hashlib
from pathlib import Path
root=Path('D:/UnityProjects/NarutoVR-PICO')
cap=root/'Tools/Validation/Evidence/PicoSealCalibration1128/capture'
project=root/'Library/SealCalibration1128/CaptureProject'
ev=cap/'evidence/R4/build'
pinned={'PicoRgbFeature.cs':'06928a522aa2e0973215f8d89ee70af8718d830f90064dc49f48f40ddfbf51c1',
        'libpico_rgb_capture.so':'900e7fca813c0c229a7290ce1b2d111538984cc2565aa5a6e70e26766fb9b9dd',
        'SealRgbFrameWriter.cs':'97cbaba51fc884e3f663a4247b8166a97cd019f64fe58aaf36b260b34be62b13'}
def sha(path):return hashlib.sha256(path.read_bytes()).hexdigest()
def validate():
    stage=json.loads((ev/'stage-inputs.json').read_text(encoding='utf-8'))
    writerConfirmation=json.loads((ev/"writer-release.json").read_text(encoding="utf-8"))
    assert pinned["SealRgbFrameWriter.cs"]==writerConfirmation["sha256"]
    finalRoot=json.loads((ev/"final-root-freeze.json").read_text(encoding="utf-8"))
    for rel,wanted in finalRoot.items():
        assert stage[rel]["sha256"]==wanted,rel
    seen=set()
    for rel,v in stage.items():
        actual=sha(project/rel)
        assert actual==v['sha256'],rel
        if not v['input'].startswith('R3 runtime assembly'):
            assert sha(root/v['input'])==actual,v
        name=Path(rel).name
        if name in pinned:
            assert actual==pinned[name],name
            seen.add(name)
    assert seen==set(pinned)
    (ev/'frozen-inputs.json').write_text(json.dumps({'inputCount':len(stage),'authorFreeze':pinned,'allReadBack':True},indent=2)+'\n',encoding='utf-8')
    print('Verified',len(stage),'frozen inputs')
if __name__=='__main__':validate()



