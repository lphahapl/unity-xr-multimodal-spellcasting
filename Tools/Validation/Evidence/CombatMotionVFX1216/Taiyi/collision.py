import bpy,sys
from mathutils.bvhtree import BVHTree
from pathlib import Path
import collections,json
sc=bpy.context.scene
a=bpy.data.objects['Taiyi_Armature'];body=bpy.data.objects['Taiyi_Body']
bb=a.pose.bones
names=[max(v.groups,key=lambda g:g.weight).group for v in body.data.vertices]
names=[body.vertex_groups[i].name.split(':')[-1] for i in names]
polys=[tuple(p.vertices) for p in body.data.polygons if any(t in names[p.vertices[0]] for t in ('UpLeg','Spine','Hips','Arm'))]
for name in ['02_SlamAttack','03_SweepAttack']:
 action=next(x for x in bpy.data.actions if x.name.endswith(name) and x.name.startswith(sys.argv[-1]))
 a.animation_data.action=action
 rows=collections.defaultdict(list)
 for f in range(round(action.frame_range[1])):
  sc.frame_set(f+1)
  obj=body.evaluated_get(bpy.context.evaluated_depsgraph_get())
  X=a.matrix_world.inverted()@obj.matrix_world
  vs=[X@v.co for v in obj.data.vertices]
  tree=BVHTree.FromPolygons(vs,polys,all_triangles=False)
  for side in 'LR':
   for i in range(1,6):
    for j in (1,2,3):
     k=bb[f'Chain_{side}_{i}_{j}'];v=k.tail-k.head
     pos,n,idx,d=tree.ray_cast(k.head,v.normalized(),v.length)
     if idx is not None:rows[side+str(i)+'.'+str(j)+'_'+names[polys[idx][0]]].append(f)
 print('TEST',name,sum(map(len,rows.values())))
 for k,v in sorted(rows.items()):print(k,len(v),','.join(str(x) for x in v[:25]))
