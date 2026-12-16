"""Blender 5.2, run from PICO root. Derive two actions from the pristine V6 blend only."""
import bpy, json, hashlib
from math import radians
from mathutils import Matrix
from pathlib import Path
home=Path(__file__).resolve().parent
source=Path('ArtSource/Characters/TaiyiBoss/V6/Taiyi_V6.blend').resolve()
sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
assert sha(source)=='ef569f13db623ce5e315e682bc81f7e1ef3e6646c50d40e429304344b3f6c89c'
bpy.ops.wm.open_mainfile(filepath=str(source),load_ui=False)
s=bpy.context.scene
arm=bpy.data.objects['Taiyi_Armature']
bones={b.name.removeprefix('mixamorig:'):b for b in arm.pose.bones}
assert len(bones)==76 and s.render.fps==30
# Extra pitch, yaw, bank in rig axes (degrees), keyed on the original beats.
# Leave both contacts, entry and exit alone. The neck keeps the original gaze.
moves={
 '02_SlamAttack':[(0,0,0,0),(2,0,0,0),(10,8,-4,-1),(23,-8,-4,-6),(29,-11,-5,-8),(31,-9,-4,-7),(36,0,0,0),(52,0,0,0),(62,4,2,2),(71,0,0,0),(77,0,0,0)],
 '03_SweepAttack':[(0,0,0,0),(12,0,7,0),(22,0,18,0),(26,0,15,0),(34,0,0,0),(35,0,0,0),(40,0,-16,0),(46,0,-18,0),(58,0,-9,0),(73,0,0,0),(80,0,0,0)]}
def sample(keys,f):
 for a,b in zip(keys,keys[1:]):
  if a[0]<=f<=b[0]:
   t=(f-a[0])/(b[0]-a[0])
   return [x+(y-x)*t*t*(3-2*t) for x,y in zip(a[1:],b[1:])]
 raise ValueError(f)
def delta(angles,weight):
 x,y,z=[radians(a*weight) for a in angles]
 rot=lambda v,k:Matrix.Rotation(v,3,k)
 return rot(y,'Y')@rot(z,'Z')@rot(x,'X')
def curves(act):
 return {(fc.data_path,fc.array_index):tuple((tuple(p.co),tuple(p.handle_left),tuple(p.handle_right),p.interpolation) for p in fc.keyframe_points)
         for layer in act.layers for strip in layer.strips for bag in strip.channelbags for fc in bag.fcurves}
def rig():
 return {b.name:(b.parent.name if b.parent else None,list(b.head_local),list(b.tail_local),[list(row) for row in b.matrix_local]) for b in arm.data.bones}
original=rig()
out=home/'bake'
out.mkdir(exist_ok=True)
report={'source_sha256':sha(source),'bones':len(bones),'clips':{}}
weights={'Spine':.44,'Spine1':.80,'Spine2':1.,'Neck':0.}
for obj in s.objects:obj.select_set(obj==arm)
bpy.context.view_layer.objects.active=arm
for clip,keys in moves.items():
 old=bpy.data.actions['TaiyiV6_'+clip]
 before=curves(old)
 new=old.copy()
 new.name='TaiyiV61_'+clip
 new.use_fake_user=True
 arm.animation_data.action=new
 s.frame_start=1
 s.frame_end=1+keys[-1][0]
 assert tuple(old.frame_range)==(1,s.frame_end)
 for f in range(s.frame_end):
  angle=sample(keys,f)
  if not any(angle):continue
  s.frame_set(f+1)
  prev=Matrix.Identity(3)
  result={}
  for name,pct in weights.items():
   b=bones[name]
   assert b.rotation_mode=='QUATERNION'
   base=(b.parent.matrix @ b.parent.bone.matrix_local.inverted() @ b.bone.matrix_local).to_quaternion().to_matrix()
   D=delta(angle,pct)
   q=(base.transposed()@prev.transposed()@D@base@b.rotation_quaternion.to_matrix()).to_quaternion()
   if q.dot(b.rotation_quaternion)<0:q.negate()
   result[name]=q
   prev=D
  for name,q in result.items():
   b=bones[name]
   b.rotation_quaternion=q
   b.keyframe_insert(data_path='rotation_quaternion',frame=f+1,group=name)
 after=curves(new)
 assert before==curves(old) and before.keys()==after.keys() and rig()==original
 changed={k for k in before if before[k]!=after[k]}
 assert {k[0] for k in changed}=={bones[n].path_from_id('rotation_quaternion') for n in weights}
 for k in changed:
  for p,q in zip(before[k],after[k],strict=True):
   assert p[0][0]==q[0][0]
   if not any(sample(keys,p[0][0]-1)):assert p[0]==q[0]
 s.frame_set(1)
 file=out/(clip+'.fbx')
 assert bpy.ops.export_scene.fbx(filepath=str(file),use_selection=True,axis_forward='-Z',axis_up='Y',apply_scale_options='FBX_SCALE_ALL',object_types={'ARMATURE'},bake_anim=True,bake_anim_use_all_actions=False,bake_anim_use_nla_strips=False,bake_anim_force_startend_keying=True,bake_anim_step=1,bake_anim_simplify_factor=0.06,add_leaf_bones=False,path_mode='STRIP')=={'FINISHED'}
 report['clips'][clip]=dict(frames=s.frame_end,source=old.name,modified=sorted(set(k[0] for k in changed)),untouched=len(before)-len(changed),channels=len(before),sha256=sha(file),envelope=keys)
 print('V61',clip,len(before),len(changed))
arm.animation_data.action=bpy.data.actions['TaiyiV61_02_SlamAttack']
s.frame_end=78
s.frame_set(30)
bpy.context.preferences.filepaths.save_version=0
bpy.ops.wm.save_as_mainfile(filepath=str(home/'Taiyi_V6_1.blend'))
assert sha(source)==report['source_sha256']
(home/'curves.json').write_text(json.dumps(report,indent=2)+'\n','utf8')

