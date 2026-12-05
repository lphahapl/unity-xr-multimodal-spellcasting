"""Follow each packaged Unity Resources key through the serialized PPtr to its Texture2D object."""
import hashlib
import json
import re
import struct
import subprocess
import zipfile
from pathlib import Path

ROOT=Path("D:/UnityProjects/NarutoVR-PICO")
WORK=ROOT/"Library/SealCalibration1128/R4"
CAPTURE=ROOT/"Tools/Validation/Evidence/PicoSealCalibration1128/capture"
EVIDENCE=CAPTURE/"evidence/R4/build"
BIN=Path("D:/unity_hub/6000.3.10f1/Editor/Data/Tools/binary2text.exe")
NAMES=("gui","ju","zhun","sheng","heng","lv")

def serialized_objects(data):
    """Object headers preserve actual path IDs, unlike the binary2text display ordinals."""
    assert struct.unpack_from(">I",data,8)[0]==22 and data[16]==0
    data_start=struct.unpack_from(">Q",data,32)[0]
    off=data.index(b"\0",48)+1
    _,type_tree,type_count=struct.unpack_from("<i?i",data,off)
    assert not type_tree and 0<type_count<10000
    off+=9
    classes=[]
    for i in range(type_count):
        cls,_,_=struct.unpack_from("<i?h",data,off)
        classes.append(cls)
        off+=7+(16 if cls==114 else 0)+16
    count=struct.unpack_from("<i",data,off)[0]
    assert 0<count<10000000
    off=(off+7)&~3
    result={}
    for i in range(count):
        path_id,pos,size,type_idx=struct.unpack_from("<qQIi",data,off+i*24)
        assert path_id not in result and data_start+pos+size<=len(data)
        result[path_id]=(classes[type_idx],data_start+pos,size)
    return result

def inspect(apk):
    tmp=WORK/"readback"; tmp.mkdir(exist_ok=True)
    summaries={}
    def materialize(name):
        if name in summaries: return summaries[name]
        assert re.fullmatch(r"[A-Za-z0-9_.-]+",name), name
        basename="assets/bin/Data/"+name
        if basename in z.namelist():
            data=z.read(basename)
        else:
            parts=sorted((i for i in z.namelist() if re.fullmatch(re.escape(basename)+r"\.split\d+",i)),
                         key=lambda p:int(p.rsplit(".split",1)[1]))
            assert parts and len(parts)==int(parts[-1].rsplit(".split",1)[1])+1
            data=b"".join(z.read(p) for p in parts)
        raw=tmp/name; report=tmp/(name+".txt")
        raw.write_bytes(data)
        subprocess.run([str(BIN),str(raw),str(report)],cwd=tmp,check=True,stdout=subprocess.DEVNULL)
        txt=report.read_text(encoding="utf-8",errors="replace")
        summaries[name]=(data,txt)
        return data,txt
    details=[]
    with zipfile.ZipFile(apk) as z:
        manager,report=materialize("globalgamemanagers")
        external={int(i):name for i,name in re.findall(r'^path\((\d+)\): "([^"]+)"',report,re.M)}
        for n in NAMES:
            k="sealcaptureguide/"+n
            ptrs=[]
            for match in re.finditer(re.escape(k.encode()),manager.lower()):
                at=match.start()
                if int.from_bytes(manager[at-4:at],"little")!=len(k): continue
                ptrs.append(struct.unpack_from("<iq", manager, (at+len(k)+3)&~3))
            assert ptrs, "resource key missing: "+k
            texture=None
            for index,pathid in ptrs:
                raw,txt=materialize(external[index])
                obj=serialized_objects(raw).get(pathid)
                if obj is None or obj[0]!=28: continue
                start=obj[1]
                size=struct.unpack_from("<i",raw,start)[0]
                assert 0<size<=255
                texname=raw[start+4:start+4+size].decode("utf8")
                assert texname.lower()==n,(k,texname)
                name_end=(start+4+size+3)&~3
                width,height,image_bytes=struct.unpack_from("<iii",raw,name_end+4)
                assert width>=64 and height>=64 and 0<image_bytes<=obj[2]
                texture=dict(key=k,serializedAsset=external[index],pathId=pathid,unityClassId=28,
                             packagedDimensions=[width,height],packagedImageBytes=image_bytes,
                             textureObjectSha256=hashlib.sha256(raw[start:start+obj[2]]).hexdigest(),
                             storedTextureName=texname,archiveSha256=hashlib.sha256(raw).hexdigest())
                break
            assert texture, "key does not resolve to a packaged Texture2D: "+k
            source=CAPTURE/"source/R3/Resources/SealCaptureGuide"/(n+".png")
            png=source.read_bytes()
            assert png[:8]==b"\x89PNG\r\n\x1a\n"
            texture.update(sourceAssetSha256=hashlib.sha256(png).hexdigest(),sourceDimensions=list(struct.unpack(">II",png[16:24])))
            assert texture["packagedDimensions"]==texture["sourceDimensions"]
            details.append(texture)
    return details

if __name__=="__main__":
    result=inspect(ROOT/"Builds/Pico/PicoSealCalibration1128-R4.apk")
    (EVIDENCE/"packed-guides.json").write_text(json.dumps(result,indent=2,ensure_ascii=False)+"\n",encoding="utf-8")
    print("APK resolved",len(result),"guide Texture2D objects")
