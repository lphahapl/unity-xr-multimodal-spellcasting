using UnityEditor;
using UnityEngine;
using System.Linq;
using System.IO;
using System;
public static class TaiyiV3Check {
 static void Pendulum(Transform[] bones){
    var old=Physics.simulationMode;
    Physics.simulationMode=SimulationMode.Script;
    try {
     Vector3 top=new Vector3(0,4,0);
     var beam=new GameObject("BeamTest").AddComponent<Rigidbody>();beam.isKinematic=true;beam.position=top;
     var trays=new Rigidbody[2];var offsets=new Vector3[2];var lengths=new float[2];
     for(int j=0;j<2;j++){
      string side=j==0?"L":"R";
      Transform hook=bones.Single(t=>t.name=="Hanger_"+side),tray=bones.Single(t=>t.name=="Taiyi_ScalePan_"+side);
      offsets[j]=(hook.position-bones.Single(t=>t.name=="Taiyi_BalanceBeam").position)*2.25f;
      lengths[j]=(hook.position-tray.position).magnitude*2.25f;
      var rb=new GameObject("PanTest"+side).AddComponent<Rigidbody>();trays[j]=rb;
      rb.mass=9;rb.linearDamping=1.35f;rb.useGravity=true;rb.constraints=RigidbodyConstraints.FreezeRotation;
      rb.solverIterations=12;rb.sleepThreshold=0;
      rb.position=top+offsets[j]+Vector3.down*lengths[j];
      var joint=rb.gameObject.AddComponent<ConfigurableJoint>();
      joint.connectedBody=beam;joint.autoConfigureConnectedAnchor=false;joint.anchor=Vector3.zero;joint.connectedAnchor=offsets[j];
      joint.xMotion=joint.yMotion=joint.zMotion=ConfigurableJointMotion.Limited;
      joint.linearLimit=new SoftJointLimit{limit=lengths[j]};
     }
     float[] peak={0,0},end={0,0};
     for(int i=0;i<600;i++){
      float t=Mathf.Clamp01(i/60f);var rot=Quaternion.AngleAxis(35f*t*t*(3-2*t),Vector3.forward);
      beam.MoveRotation(rot);
      Physics.Simulate(1f/60);
      for(int j=0;j<2;j++){
       var drop=trays[j].position-(top+rot*offsets[j]);
       float deg=Vector3.Angle(drop,Vector3.down);
       peak[j]=Mathf.Max(peak[j],deg);end[j]=deg;
      }
     }
     Debug.Log($"TYQA PhysX beam 35 deg. free motion peak={peak[0]:F2}/{peak[1]:F2} settled={end[0]:F3}/{end[1]:F3} deg");
     if(peak.Min()<1||end.Max()>1)throw new Exception("Pendulum not settling");
    }finally{Physics.simulationMode=old;}
 }
 public static void Execute() {
  var paths=Directory.GetFiles("Assets/Rig","*.fbx").OrderBy(x=>x).ToArray();
  if(paths.Length!=14)throw new Exception("Asset count");
  foreach(var f in paths){
    var imp=(ModelImporter)AssetImporter.GetAtPath(f);
    imp.animationType=ModelImporterAnimationType.Generic;imp.preserveHierarchy=true;
    imp.avatarSetup=ModelImporterAvatarSetup.NoAvatar;
    imp.animationCompression=ModelImporterAnimationCompression.Off;imp.importCameras=false;imp.importLights=false;
    imp.SaveAndReimport();
  }
  var go=UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Rig/Taiyi_RigV3.fbx"));
  var ren=go.GetComponentInChildren<SkinnedMeshRenderer>();
  var bones=go.GetComponentsInChildren<Transform>();
  var pans=bones.Where(b=>b.name.StartsWith("Taiyi_ScalePan")).ToArray();
  if(pans.Length!=2 || !bones.Any(b=>b.name=="Taiyi_BalanceBeam"))throw new Exception("Missing rig");
  Pendulum(bones);
  var mesh=new Mesh();
  Debug.Log("TYQA model "+ren.sharedMesh.triangles.Length/3+" tris "+ren.bones.Length+" skinned bones");
  var chains=bones.Where(b=>b.name.StartsWith("Chain_")).ToArray();
  if(chains.Length!=30 || ren.bones.Length!=76)throw new Exception("Bone count");
  var rigid=chains.Concat(pans).Concat(bones.Where(b=>b.name.StartsWith("Hanger_")||b.name=="Taiyi_BalanceBeam")).ToArray();
  foreach(var b in rigid){
   int ix=Array.IndexOf(ren.bones,b);
   var w=ren.sharedMesh.boneWeights.Where(v=>v.boneIndex0==ix).ToArray();
   if(ix<0||w.Length==0||w.Any(v=>v.weight0<.999f))throw new Exception("Rigid bone unweighted: "+b.name);
  }
  float worstTilt=0;float maxGap=0;
  var ends=chains.Where(b=>b.name.EndsWith("_3")).Select(b=>{
    var pan=pans.Single(p=>p.name.EndsWith(b.name.Split('_')[1]));
    var pos=b.position+(b.position-b.parent.position);
    return (chain:b,point:b.InverseTransformPoint(pos),pan:pan,attach:pan.InverseTransformPoint(pos));
  }).ToList();
  int samples=0; int n=0;
  foreach(var f in paths.Where(p=>!p.Contains("RigV3"))){
   var clip=AssetDatabase.LoadAllAssetsAtPath(f).OfType<AnimationClip>().First(c=>!c.name.StartsWith("__"));
   var missing=AnimationUtility.GetCurveBindings(clip).Where(b=>b.path.Length!=0&&go.transform.Find(b.path)==null).Select(b=>b.path).Distinct().ToList();
   if(missing.Count>0)throw new Exception("Unbound: "+string.Join(", ",missing));
   float minimum=10,maximum=-10,lowest=10;Vector3 first=Vector3.zero;float maxDiff=0;int hit=-1;
   var idx=Array.IndexOf(ren.bones,pans.First(p=>p.name.EndsWith("_L")));
   var weights=ren.sharedMesh.boneWeights;
   int[] verts=Enumerable.Range(0,weights.Length).Where(k=>weights[k].boneIndex0==idx).ToArray();
   if(verts.Length<100)throw new Exception("pan unweighted");
   for(int i=0;i<=Mathf.RoundToInt(clip.length*30);i++){
    clip.SampleAnimation(go,i/30f);ren.BakeMesh(mesh);
    foreach(var item in ends) {
     var gap=Vector3.Distance(item.chain.TransformPoint(item.point),item.pan.TransformPoint(item.attach));
     maxGap=Mathf.Max(maxGap,gap);
    }
    foreach(var b in pans) worstTilt=Mathf.Max(worstTilt,Vector3.Angle(Vector3.up,b.up));
    var pts=mesh.vertices;
    var m=ren.localToWorldMatrix;
    float floor=100, lowPan=100;
    foreach(var v in pts)floor=Mathf.Min(floor,m.MultiplyPoint3x4(v).y);
    foreach(var ix in verts)lowPan=Mathf.Min(lowPan,m.MultiplyPoint3x4(pts[ix]).y);
    if(lowPan<lowest){lowest=lowPan;hit=i;}
    minimum=Mathf.Min(minimum,floor);maximum=Mathf.Max(maximum,floor);
    if(i==0)first=pans[0].position;
    maxDiff=Mathf.Max(maxDiff,(pans[0].position-first).magnitude);
    samples++;
   }
   Debug.Log($"TYQA {f} {clip.length:F3}s floor {minimum:F4}..{maximum:F4} drive={maxDiff:F4} pan={lowest:F4}@{hit}");
   if(!float.IsFinite(minimum)||minimum<-.035f||maximum>.06f||maxDiff<.001f)throw new Exception("ground or motion failure");
   n++;
  }
  Debug.Log($"TYQA suspension worst gap {maxGap:F6} worst tray tilt {worstTilt:F3}");
  if(maxGap>.005f||worstTilt>15f)throw new Exception("Suspension mismatch");
  Debug.Log($"TYQA PASS {n} clips {samples} sampled frames");
 }
}
