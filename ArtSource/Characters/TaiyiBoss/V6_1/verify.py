"""Cross-check both animation-only FBX pairs against the original V6 rig in Blender 5.2."""
from pathlib import Path
from math import degrees, atan2, floor
from mathutils import Vector as V
import bpy, numpy as np, hashlib, json

home=Path(__file__).resolve().parent
old=Path('Assets/Art/Models/怪物/太一负衡偶')
rig=old/'太一负衡偶_绑定模型.fbx'
scale=2.25
def sha(path):
 return hashlib.sha256(path.read_bytes()).hexdigest()
def load(path):
 assert bpy.ops.import_scene.fbx(filepath=str(path),anim_offset=0)=={'FINISHED'}
 return next(o for o in bpy.context.selected_objects if o.type=='ARMATURE')
def skeleton(obj):
 return {b.name:b.parent.name if b.parent else None for b in obj.data.bones}
def check(clip,path,n,release):
 bpy.ops.wm.read_factory_settings(use_empty=True)
 scene=bpy.context.scene
 scene.render.fps=30
 source=load(path)
 action=source.animation_data.action
 assert tuple(action.frame_range)==(1,n+1),tuple(action.frame_range)
 obj=load(rig)
 assert skeleton(source)==skeleton(obj)
 assert len(obj.pose.bones)==76
 # Animation-only FBX stores its start pose, not the skin bind pose. Match
 # absolute joint matrices rather than treating deltas from those as identical.
 rest=max(abs((t.head_local-t.parent.head_local).length-(source.data.bones[t.name].head_local-source.data.bones[t.parent.name].head_local).length) for t in obj.data.bones if t.parent and 'ScalePan' not in t.name)
 assert rest < .0001,rest
 bones=obj.pose.bones
 L,R=(bones['Taiyi_ScalePan_'+c] for c in 'LR')
 head=bones['mixamorig:Head']
 body=next(o for o in scene.objects if o.type=='MESH')
 ids=[i for i,v in enumerate(body.data.vertices) if any(g.group==body.vertex_groups[L.name].index and g.weight>.99 for g in v.groups)]
 assert len(ids)>100
 # Bind the V6 mesh to the newly imported clip and use the *bind* endpoints
 # (this avoids treating the importer's synthetic terminal bone lengths as geometry).
 links=[]
 for side,pan in zip('LR',(L,R)):
  for i in range(1,6):
   tip=bones[f'Chain_{side}_{i}_3']
   rim=tip.bone.head_local*2-tip.parent.bone.head_local
   links.append((tip,tip.bone.matrix_local.inverted()@rim,pan,pan.bone.matrix_local.inverted()@rim))
 def copy_pose():
  for b in bones:
   src=source.pose.bones[b.name]
   rest=b.bone.matrix_local
   delta=b.parent.bone.matrix_local@src.parent.matrix.inverted()@src.matrix if b.parent else src.matrix
   b.matrix_basis=rest.inverted()@delta
  bpy.context.view_layer.update()
 steps=sorted({i*30/hz for hz in [30,72,90] for i in range(int(n*hz/30)+1)}|{release*30})
 feet=[bones['mixamorig:'+leg+k] for leg in ('Right','Left') for k in ('Foot','ToeBase')]
 points=np.empty(len(body.data.vertices)*3,dtype=np.float32)
 gap=footerror=maxyaw=0
 low=99; high=-99
 turning=[]
 for f in steps:
  scene.frame_set(1+floor(f),subframe=f-floor(f))
  copy_pose()
  if f==0:
   initial=[b.head.copy() for b in feet]
   start=[b.head.copy() for b in bones]
  gap=max(gap,max((e.matrix@u-p.matrix@v).length for e,u,p,v in links)*scale)
  footerror=max(footerror,max((b.head-pos).length for b,pos in zip(feet,initial))*scale)
  if f <= release*30:
   d=(head.matrix@head.bone.matrix_local.inverted()).to_3x3()@V((0,0,1))
   maxyaw=max(maxyaw,abs(degrees(atan2(d.x,d.z))))
  if f==release*30 or abs(f-round(f))<1.e-6:
   evaluated=body.evaluated_get(bpy.context.evaluated_depsgraph_get())
   evaluated.data.vertices.foreach_get('co',points)
   row=np.array(evaluated.matrix_world[2])
   y=(points.reshape(-1,3)@row[:3]+row[3])*scale
   low=min(low,float(y.min()))
   high=max(high,float(y.min()))
   if f==release*30:
    event=dict(frame=f,seconds=release,right_bowl_xyz_m=list(R.head*scale),left_bowl_floor_m=float(y[ids].min()))
    if 'Sweep' in clip:
     event['distance_to_standard_wave_origin_m']=(R.head*scale-V((1.25,.90,1.45))).length
   if f==round(release*30):
    eventframe=dict(frame=f,right_bowl_xyz_m=list(R.head*scale),left_bowl_floor_m=float(y[ids].min()))
   if float(y[ids].min())<.02 and f==int(f):turning.append(int(f))
 loop=max((b.head-p).length for b,p in zip(bones,start))*scale
 stats=dict(sha256=sha(path),duration=n/30,sampled=len(steps),bones=len(bones),bind_link_length_delta_m=rest*scale,max_feet_displacement_m=footerror,max_chain_gap_m=gap,peak_head_abs_yaw_until_release_deg=maxyaw,integer_and_release_floor_min_m=low,integer_and_release_floor_max_m=high,first_contact_at_30hz=turning[0] if turning else None,event=event,nearest_frame=eventframe,loop_positional_error_m=loop)
 print(clip,path.name,stats)
 return stats

result=dict(blender=bpy.app.version_string, scene_scale=scale, rig_sha256=sha(rig), scope='Blender FBX reimport. Foot and chain checks on the union of 30, 72 and 90 Hz grids. Full mesh floor at 30 Hz plus event. Sweep origin assumes idle clamps at 1.25 m lateral and 1.45 m forward. XYZ in rig coordinates. No Unity blending, player tracking or obstacle simulation.')
for ver,folder in [('V6',old),('V6.1',home/'bake')]:
 result[ver]={name:check(name,next((old/'Animations').glob(name[:2]+'_*fbx')) if folder==old else folder/(name+'.fbx'),n,release) for name,n,release in [('02_SlamAttack',77,1.23),('03_SweepAttack',80,1.14)]}
(home/'fbx-report.json').write_text(json.dumps(result,indent=2),encoding='utf-8')
for name,stats in result['V6.1'].items():
 ref=result['V6'][name]
 assert stats['max_feet_displacement_m']<.015 and stats['max_chain_gap_m']<.04
 assert abs(stats['peak_head_abs_yaw_until_release_deg']-ref['peak_head_abs_yaw_until_release_deg'])<.1
 assert stats['integer_and_release_floor_min_m']>-.04 and stats['integer_and_release_floor_max_m']<.04
 assert stats['loop_positional_error_m']<.001
 if 'Slam' in name:
  assert stats['first_contact_at_30hz']==ref['first_contact_at_30hz']==37
  assert abs(stats['event']['left_bowl_floor_m']-ref['event']['left_bowl_floor_m'])<.002
 else:
  assert abs(stats['event']['distance_to_standard_wave_origin_m']-ref['event']['distance_to_standard_wave_origin_m'])<.005
print('PASS V6.1 vs V6. Unchanged V6 swing release gap is a known limitation.')
