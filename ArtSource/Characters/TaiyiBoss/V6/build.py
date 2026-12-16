"""Taiyi V6 | Blender 5.2 | run headless from the PICO project. Y up in armature space."""
import bpy, math, json, sys
from pathlib import Path
from mathutils import Vector as V, Matrix as M, Quaternion
from math import sin,cos,radians as rad,pi,sqrt
import numpy as np
home=Path(__file__).resolve().parent
out=home/'bake'
out.mkdir(exist_ok=True)
model=Path.cwd()/'SharedWorkSpace/assets/taiyi-fuhengou-v2/TaiyiFuhengOu_Rigged.fbx'
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=str(model))
s=bpy.context.scene
s.render.fps=30
a=next(o for o in s.objects if o.type=='ARMATURE')
a.animation_data_clear()
for b in a.pose.bones:b.matrix_basis.identity()
bpy.context.view_layer.update()
P='mixamorig:'
prop=['Taiyi_BalanceBeam','Taiyi_ScalePan_L','Taiyi_ScalePan_R']
org={k:a.matrix_world.inverted()@bpy.data.objects[k].matrix_world for k in prop}
print('RIG',a.name,[str(org[k].translation) for k in prop])
# Rigid beam and top couplings. Each bridle is three non-stretching sections.
import bmesh
crown={k:'Hanger_'+k[-1] for k in prop[1:]}
def rope(k,i,j):return 'Chain_%s_%d_%d'%(k[-1],i+1,j+1)
pins={}
for k in prop[1:]:
 O=org[k].translation
 pin=O+V((0,-.185,-.010))
 center=O+V((0,-.974,0))
 pins[k]=[(pin,center+V((.179*cos(t),0,.179*sin(t)))) for t in (pi/4,3*pi/4,5*pi/4,7*pi/4)]
 pins[k].append((pin,center+V((0,-.053,0))))
bpy.context.view_layer.objects.active=a
bpy.ops.object.mode_set(mode='EDIT')
def newbone(n,h,t,parent):
 b=a.data.edit_bones.new(n);b.head=h;b.tail=t;b.parent=a.data.edit_bones[parent]
newbone(prop[0],org[prop[0]].translation,org[prop[0]].translation+V((0,.16,0)),P+'Spine2')
for k in prop[1:]:
 O=org[k].translation
 newbone(crown[k],O,pins[k][0][0],prop[0])
 newbone(k,O+V((0,-.974,0)),O+V((0,-.974+.09,0)),crown[k])
 for i,(src,end) in enumerate(pins[k]):
  for j in range(3):
   newbone(rope(k,i,j),src.lerp(end,j/3),src.lerp(end,(j+1)/3),crown[k] if j==0 else rope(k,i,j-1))
bpy.ops.object.mode_set(mode='OBJECT')
# Replace fragmented AI-generated wire between the original bronze upper eye and bowl.
# Interlocked oval links; each link is rigid and uses the old bronze atlas.
for k in prop:
 o=bpy.data.objects[k];o.name=k+'_Bronze';o.parent=None;o.parent_type='OBJECT';o.data.transform(org[k]);o.parent=a;o.matrix_parent_inverse=M.Identity(4);o.matrix_basis=M.Identity(4)
 for mm in list(o.modifiers):o.modifiers.remove(mm)
 o.vertex_groups.clear()
 if k==prop[0]:
  o.vertex_groups.new(name=k).add(list(range(len(o.data.vertices))),1,'REPLACE')
 else:
  O=org[k].translation
  bm=bmesh.new();bm.from_mesh(o.data)
  tex=bm.loops.layers.uv.active
  origuv=[lp[tex].uv.copy() for face in bm.faces for lp in face.loops if -.78<(lp.vert.co-O).y<-.33]
  for y,d in [(-.183,1),(-.964,-1)]:
   bmesh.ops.bisect_plane(bm,geom=list(bm.verts)+list(bm.edges)+list(bm.faces),dist=.00001,plane_co=O+V((0,y,0)),plane_no=V((0,d,0)))
  bmesh.ops.delete(bm,geom=[v for v in bm.verts if -.96399<(v.co-O).y<-.18301],context='VERTS')
  bmesh.ops.delete(bm,geom=[v for v in bm.verts if not v.link_faces],context='VERTS')
  bm.to_mesh(o.data);bm.free()
  for n,c in [(crown[k],True),(k,False)]:
   o.vertex_groups.new(name=n).add([v.index for v in o.data.vertices if ((v.co-O).y>-.5)==c],1,'REPLACE')
  vs=[];fs=[];ranges=[];uvs=[]
  for i,(src,end) in enumerate(pins[k]):
   v=(end-src).normalized();side=v.cross(V((0,0,1))).normalized();deep=v.cross(side)
   for j in range(3):
    first=len(vs)
    for m in range(4):
     idx=j*4+m
     t=idx*pi/2+i*.81
     width=cos(t)*side+sin(t)*deep
     normal=v.cross(width)
     center=src.lerp(end,(idx+.5)/12)
     base=len(vs)
     u=origuv[(idx*37+i*13)%len(origuv)]
     for g in range(8):
      angle=2*pi*g/8
      radius=v*(.047*cos(angle))+width*(.020*sin(angle))
      axis=(v*(.020*cos(angle))+width*(.047*sin(angle))).normalized()
      for z in range(4):
       phi=z*pi/2+pi*.25
       vs.append(center+radius+.008*(axis*cos(phi)+normal*sin(phi)))
       uvs.append((u.x+.00065*cos(angle),u.y+.00065*sin(angle)+.0001*z))
       p0=base+4*g;p1=base+4*((g+1)%8)
       fs.append((p0+z,p1+z,p1+(z+1)%4,p0+(z+1)%4))
    ranges.append((rope(k,i,j),first,len(vs)))
  me=bpy.data.meshes.new(k+'_links')
  me.from_pydata(vs,[],fs);me.update()
  uv=me.uv_layers.new(name=o.data.uv_layers.active.name)
  for lp in me.loops:uv.data[lp.index].uv=uvs[lp.vertex_index]
  me.materials.append(o.data.materials[0])
  for f in me.polygons:f.use_smooth=True
  links=bpy.data.objects.new(k+'_links',me);s.collection.objects.link(links);links.parent=a
  for n,lo,hi in ranges:links.vertex_groups.new(name=n).add(list(range(lo,hi)),1,'REPLACE')
 o.modifiers.new('Rigid','ARMATURE').object=a
panverts={k:np.array([v.co-a.data.bones[k].head_local for v in bpy.data.objects[k+'_Bronze'].data.vertices if (v.co-org[k].translation).y<-.5]) for k in prop[1:]}

for o in s.objects:o.select_set(True)
bpy.context.view_layer.update()
def export(name,anim):
 assert bpy.ops.export_scene.fbx(filepath=str(out/(name+'.fbx')),use_selection=True,axis_forward='-Z',axis_up='Y',apply_scale_options='FBX_SCALE_ALL',object_types={'ARMATURE'} if anim else {'ARMATURE','MESH'},bake_anim=anim,bake_anim_use_all_actions=False,bake_anim_use_nla_strips=False,bake_anim_force_startend_keying=True,bake_anim_step=1,bake_anim_simplify_factor=0.06,add_leaf_bones=False,path_mode='STRIP')=={'FINISHED'}
# Preserve body vertex positions. Four-weight cap with normalized top four.
body=bpy.data.objects['Taiyi_Body']
for v in body.data.vertices:
 wts=sorted([(g.weight,g.group) for g in v.groups],reverse=True)
 if not wts:raise RuntimeError('unbound body')
 top=[(w**1.55,j) for w,j in wts[:4]];norm=sum(w for w,_ in top)
 for w,j in wts[4:]:body.vertex_groups[j].remove([v.index])
 for w,j in top:body.vertex_groups[j].add([v.index],w/norm,'REPLACE')
for o in s.objects:o.select_set(o.type=='MESH')
bpy.context.view_layer.objects.active=body
assert bpy.ops.object.join()=={'FINISHED'}
bpy.context.view_layer.objects.active=a
a.select_set(True)
export('Taiyi_RigV6',False)
for o in s.objects:o.select_set(o==a)
a.animation_data_create()
def key(b):return b.name.removeprefix(P)
B={key(b):b for b in a.pose.bones}
H={k:b.bone.head_local.copy() for k,b in B.items()}
R={k:b.bone.matrix_local.to_3x3() for k,b in B.items()}
X,Y,Z=V((1,0,0)),V((0,1,0)),V((0,0,1))
def rx(d):return M.Rotation(rad(d),3,'X')
def ry(d):return M.Rotation(rad(d),3,'Y')
def rz(d):return M.Rotation(rad(d),3,'Z')
def rot(p=0,w=0,r=0):return ry(w)@rz(r)@rx(p)
def unit(x):return x.normalized()
def mix(a,b,t):return a+(b-a)*t
def sat(t):return max(0,min(1,t))
def ease(t):t=sat(t);return t*t*(3-2*t)
def interp(keys,f):
 for (t,A),(u,D) in zip(keys,keys[1:]):
  if f<=u:return mix(A,D,ease((f-t)/(u-t)))
 return keys[-1][1]
def limb(start,target,pole,l1,l2):
 v=target-start; u=unit(v);d=max(abs(l1-l2)+.001,min(l1+l2-.001,v.length))
 h=(l1*l1-l2*l2+d*d)/(2*d)
 return start+u*h+unit(pole-u*pole.dot(u))*sqrt(max(0,l1*l1-h*h)),start+u*d
# x,height,depth; chest pitch/yaw/roll; beam absolute roll, yaw lag;
# screen left and right pan forward/outward angles; elbow lift left/right;
# left/right kneel 0..1; head pitch correction, claw closure
def pose(x=0,h=1.042,z=-.045,p=10,w=-4,r=0,beam=-2,lag=0,L=6,l=5,A=5,b=6,lh=0,rh=0,kl=0,kr=0,head=-7,grip=.58):
 return np.array([x,h,z,p,w,r,beam,lag,L,l,A,b,lh,rh,kl,kr,head,grip],dtype=float)
def mod(arr,**kw):
 x=arr.copy()
 for k,v in kw.items():x[pose.__code__.co_varnames.index(k)]=v
 return x
I=pose()
J=pose(-.038,1.015,-.063,13,-7,1,-4,1,3,6,8,5,-.04,.06,head=-10)
C=pose(.035,.96,-.092,-4,8,3,10,-4,16,12,38,16,.24,.62,head=4,grip=.86)
K=pose(-.082,.592,-.175,33,14,11,19,-6,11,12,6,10,-.10,.1,1,0,-9,.48)
D=pose(.015,.552,-.184,18,0,-5,-9,3,8,10,10,11,-.08,-.1,1,1,3,.25)
F=pose(-.025,.346,-.05,119,5,4,5,-3,5,15,2,18,-.15,-.1,1,1,8,.12)
# Contact poses timed against 1.23s slam, 1.14s sweep, 0.74s shot.
slam=pose(-.075,.706,.045,40,30,14,39,3,13,9,19,17,.27,.33,head=-24,grip=.95)
load=pose(.094,1.071,-.072,-6,-9,-12,-33,-5,62,17,2,7,.86,.02,head=8,grip=1)
sw=pose(-.09,.931,.015,17,-55,9,9,6,11,13,58,14,.0,.74,head=-17,grip=1)
clips={
'01_Idle':[(0,I),(30,J),(61,mod(I,p=8,h=1.054,L=8,A=4,beam=1)),(84,mod(I,p=9,h=1.049,L=5,A=7,beam=0)),(118,mod(I,x=.02,p=11,r=-1,w=-1,beam=2)),(143,I)],
'02_SlamAttack':[(0,I),(10,pose(.05,.898,-.11,22,-8,-4,-5,-6,-6,8,10,9,.08,.1,head=-16)),(23,mod(load,h=1.041,L=46,beam=-31,w=-11)),(29,load),(31,mod(load,h=1.04,p=1,w=-3,L=67,beam=-35)),(37,slam),(40,mod(slam,h=.681,p=47,beam=37,w=34,L=10,A=29)),(46,mod(slam,h=.698,p=43,beam=38,w=33,L=9,A=15)),(51,mod(slam,h=.705,p=41,beam=39,w=31,L=10,A=18)),(62,pose(-.072,.917,-.08,27,12,6,13,4,17,7,-6,9,.18,0,head=-14)),(71,mod(I,p=8,beam=-5,L=-2,A=7)),(77,I)],
'03_SweepAttack':[(0,I),(12,pose(.082,.925,-.12,18,23,-6,-10,-9,5,6,-4,14,.16,.22,head=-11)),(22,pose(.11,.911,-.101,15,55,-10,-13,-5,14,10,15,30,.1,.48,head=-12,grip=.95)),(26,pose(.07,.882,-.088,16,48,-9,-14,3,10,11,22,33,.1,.6,head=-12,grip=1)),(34,pose(-.046,.936,-.014,12,-12,6,5,9,9,10,65,5,.04,.81,head=-12,grip=1)),(40,sw),(46,mod(sw,w=-57,lag=-4,A=38,b=23,r=12,beam=15)),(58,pose(-.075,.926,-.088,17,-33,8,13,-8,-6,12,12,18,.1,.3,head=-13)),(73,mod(I,w=0,beam=-4,lag=-3,A=-6,L=9)),(80,I)],
# The 3s telegraph includes compression, chain pickup, overshoot and a loaded hold.
'04_Charge':[(0,I),(7,mod(J,p=16,h=.955,beam=-5,head=-11,rh=.13,grip=.68)),
 (14,mod(C,p=8,h=.94,w=3,beam=3,A=12,b=8,rh=.41,head=-4,grip=.96)),
 (24,mod(C,h=.988,p=-7,beam=13,w=11,A=42,rh=.70,grip=.98)),
 (33,mod(C,p=-3,beam=9,A=36,rh=.58)),(47,C),
 (65,mod(C,h=.979,p=-7,beam=12,w=11,L=21,A=42,rh=.68,lh=.32,grip=.97)),
 (81,mod(C,h=.951,p=-3,beam=9,A=37)),(90,C)],
'05_Shoot':[(0,C),(10,mod(C,h=.885,z=-.147,p=0,w=26,r=5,A=24,b=22,rh=.46,beam=6,grip=1)),(15,mod(C,h=.9,z=-.14,p=-4,w=22,A=27,b=22,rh=.53,grip=1)),(22,pose(-.052,1.007,.034,17,-22,0,-4,6,7,9,61,2,.15,.97,head=-15,grip=.22)),(26,pose(-.04,1.045,-.098,-10,-19,6,11,2,-2,10,64,4,.08,.78,head=4,grip=.17)),(34,pose(.03,.905,-.099,8,-9,4,8,-3,12,10,40,15,.1,.33,head=-7,grip=.3)),(46,mod(J,A=-12,beam=-7,L=0)),(58,mod(I,A=14,L=9,beam=2)),(74,I)],
'06_HitReact':[(0,I),(4,pose(-.08,1.017,-.136,-6,18,12,-4,-12,19,8,16,7,.1,.18,head=6)),(10,mod(J,p=19,beam=11,w=12,L=0,A=-7)),(18,mod(I,beam=-4,p=13,A=10)),(26,I)],
'07a_StunEnter':[(0,mod(C,h=1.0,p=3,r=1,w=3,beam=5,A=15,b=8,rh=.3)),(5,pose(-.045,1.03,-.086,-11,19,10,2,-12,16,13,18,9,.24,.32,head=11,grip=.26)),(13,pose(-.092,.858,-.106,9,20,15,22,-8,3,10,13,14,0,.32,.38,0,2,.35)),(22,mod(K,h=.54,p=40,beam=24,L=6,A=-6,head=1)),(27,mod(K,h=.62,p=31,beam=16,L=14,A=12)),(32,K)],
'07b_StunHold':[(0,K),(15,mod(K,h=.58,p=36,head=-5,beam=21,A=4,L=9)),(36,mod(K,h=.627,p=29,head=-13,beam=17,L=14,A=9)),(44,mod(K,p=35,beam=20,L=9)),(59,K)],
'07c_StunRecover':[(0,K),(7,mod(K,p=42,head=-18,beam=21,h=.565)),(14,mod(K,x=.04,h=.697,kl=.8,p=29,w=6,r=2,beam=9,L=-6)),(24,mod(J,x=.045,p=22,h=.938,beam=-4,L=13,A=0)),(30,mod(I,h=1.054,p=7,beam=-6)),(35,I)],
'08a_ParalyzeEnter':[(0,I),(9,pose(-.092,.858,-.106,9,20,15,22,-8,3,10,13,14,0,.32,.38,0,2,.35)),(18,K),(26,mod(K,x=-.04,p=27,r=5,beam=8,kr=.24)),(36,mod(D,h=.513,p=37,r=-10,beam=-16,A=3,L=13,head=6)),(43,mod(D,h=.576,p=12,beam=-6,L=3,A=16)),(52,D)],
'08b_ParalyzeHold':[(0,D),(20,mod(D,p=21,beam=-11,head=7,L=10,A=9)),(53,mod(D,p=17,head=1,L=6,A=12,beam=-8)),(71,D)],
'09a_Death':[(0,I),(6,mod(I,p=-7,w=11,h=1.056,beam=4)),(23,mod(K,p=25,head=3,beam=18)),(33,mod(D,p=28)),(40,mod(D,p=41,h=.55)),(53,F),(57,mod(F,p=109,h=.365,beam=8)),(64,F),(77,F)],
'09b_DeathFromParalyzed':[(0,D),(11,mod(D,p=11,head=11,beam=-5)),(24,mod(D,p=41,h=.55)),(37,F),(41,mod(F,p=109,h=.365,beam=8)),(50,F),(71,F)]
}
# each rotation is a rigid delta in bind space; convert to joint-space once.
minY=panverts
poles={}
def solve(vals,frame):
 x,h,z,p,w,r,beam,lag,L,l,A,b,lh,rh,kl,kr,head,grip=vals
 Q={};U={}
 def start(k):
  if k not in U:
   par=key(B[k].parent)
   U[k]=U[par]+Q[par]@(H[k]-H[par])
  return U[k]
 def setq(k,q):
  start(k);Q[k]=q
 def aim(k,child,pos):
  setq(k,(H[child]-H[k]).rotation_difference(pos-start(k)).to_matrix())
 U['Hips']=V((x,h,z))
 setq('Hips',rot(p*.14,w*.24,r*.2))
 for i,k in enumerate(['Spine','Spine1','Spine2']): 
  f=(.52,.84,1)[i];setq(k,rot(p*f,w*f,r*f))
 setq('Neck',rot(p+head*.6,w*.62,r*.82));setq('Head',rot(p+head,w*.35,r*.57))
 setq(prop[0],rot(p*.56,w+lag,beam))
 ground={}
 for sign,side,knee in [(-1,'Right',kl),(1,'Left',kr)]:
  up,leg,ft,toe=[side+u for u in ['UpLeg','Leg','Foot','ToeBase']]
  ankle=V((sign*mix(.382,.267,knee),.156+.132*knee+.101*sin(pi*knee), (.107 if sign>0 else -.108)*(1-knee)-.556*knee))
  kneeP,footP=limb(start(up),ankle,V((.36*sign*(1-knee),.13,1)),(H[leg]-H[up]).length,(H[ft]-H[leg]).length)
  if knee>0:
   # Constraint at kneecap. Toes fold behind the supporting joint.
   hip=start(up);length=(H[leg]-H[up]).length
   contact=V((sign*.245,.078-.009*min(kl,kr)*ease((65-p)/30),hip.z))
   contact.z+=sqrt(max(.0001,length**2-(contact-hip).length_squared))
   heel=contact+V((sign*.055,.177,-.428))
   heel=contact+unit(heel-contact)*(H[ft]-H[leg]).length
   alpha=ease((knee-.45)/.55)
   kneeP=mix(kneeP,contact,alpha);footP=mix(footP,heel,alpha)
  aim(up,leg,kneeP);aim(leg,ft,footP)
  setq(ft,ry(-sign*(6+29*knee))@rx(103*knee));setq(toe,ry(-sign*(6+29*knee))@rx(54*knee))
  ground[side]=[start(ft).y,start(leg).y,start(toe).y]
 for sign,side,k,pitch,roll,lift in [(-1,'Right',prop[1],L,l,lh),(1,'Left',prop[2],A,b,rh)]:
  pivot=start(crown[k])
  if preview:
   anchors[k].append(pivot.copy())
   continue
  # Free swing references inertial space, not the frame of the beam.
  down=swings[k][frame]
  q=(-Y).rotation_difference(down).to_matrix()@ry(w*.22)
  setq(crown[k],q)
  pin=pivot+q@(pins[k][0][0]-H[crown[k]])
  # Horizontal tray with a modest transient pitch; supported by the longest taut strand.
  horizontal=V((down.x,0,down.z))
  panQ=(-Y).rotation_difference(unit(-Y+horizontal*.22)).to_matrix()@ry(w*.22)
  maxd=1
  for src,end in pins[k]:
   off=panQ@(end-H[k]);dot=down.dot(off)
   maxd=min(maxd,-dot+sqrt(max(0,(end-src).length_squared-off.length_squared+dot*dot)))
  center=pin+down*maxd
  floor=-float((minY[k]@np.array(panQ[1])).min())+.002
  # On ground strike the tray settles flat and the link runs take up the slack.
  level=ease((floor+.055-center.y)/.055)
  if level>0:
   panQ=panQ.to_quaternion().slerp(ry(w*.22).to_quaternion(),level).to_matrix()
   floor=-float((minY[k]@np.array(panQ[1])).min())+.002
   center.y=max(center.y,floor)
  # If the floor interrupted the pendulum, slide the bowl outward rather
  # than thrusting slack through its rim. Solve every rim constraint again.
  slide=ease((p-45)/74) if name.startswith('09') else 0.
  if level>0 or slide>0:
   # Begin spreading the pans as the shoulder pitches forward, before impact.
   center+=V((sign*.245,0,.288))*slide
   for _ in range(3):
    for src,end in pins[k]:
     d=center+panQ@(end-H[k])-pin
     if d.length>(end-src).length:
      center-=unit(d)*(d.length-(end-src).length)
      center.y=max(center.y,floor)
  U[k]=center;setq(k,panQ)
  ground[k]=float(center.y+(minY[k]@np.array(panQ[1])).min())
  for i,(src,end) in enumerate(pins[k]):
   dest=center+panQ@(end-H[k])
   d=dest-pin;dist=d.length;u=unit(d);length=(end-src).length/3
   radialVector=panQ@unit(end-H[k]) if i!=4 else V((sign*.75,0,-.6))
   # Symmetric three-link closure, unextended segment lengths, fixed eye and rim.
   # Transport the bend normal through slack instead of flipping at the gravity pole.
   radialVector+=V((.01*sign,-1.1,0))*ease((p-65)/38)
   axis=unit(radialVector-u*radialVector.dot(u))
   pair=(k,i)
   if pair in previousAxis and name.startswith('09'):
    prev=previousAxis[pair]
    tangent=unit(prev-u*prev.dot(u))
    if axis.dot(tangent)<0:axis=-axis
    axis=unit(mix(tangent,axis,.26))
   previousAxis[pair]=axis.copy()
   dy=(dist-length)/2
   sag=sqrt(max(0,length*length-dy*dy))
   dirs=[u*dy+axis*sag,u*length,u*dy-axis*sag]
   for j,direction in enumerate(dirs):
    n=rope(k,i,j)
    rest=unit(end-src)
    setq(n,(q@rest).rotation_difference(unit(direction)).to_matrix()@q)
   err=(start(rope(k,i,2))+Q[rope(k,i,2)]@((end-src)/3)-dest).length
   if err>maxerr[0]:maxerr[:]=[err,name,k,i,frame]

  shoulder,arm,fore,hand=[side+u for u in ['Shoulder','Arm','ForeArm','Hand']]
  setq(shoulder,rot(p,w,r)@rz(sign*(lift*21-1))@ry(-sign*(lift*29+8)))
  socket=start(arm)
  chain=pivot+q@V((-sign*.105,-.65,.055))
  # first target imposes support stance, second follows loaded suspension
  relaxed=socket+ry(w)@V((sign*(.13+.11*lift),-.551+lift*.28,.31+lift*.24))
  target=mix(relaxed,chain+ry(w*.68)@V((-sign*.046,.08,.085)),sat(.33+lift*.9))
  drive = 0
  if name in ('02_SlamAttack','03_SweepAttack','04_Charge','05_Shoot','07a_StunEnter'):
   if sign<0 and name=='02_SlamAttack':drive=ease((grip-.61)/.30)
   elif sign>0 and name!='02_SlamAttack':drive=ease(lift/.54)
  # Wrist tracks the inner suspension. Fingers curl round contact, not through the bowl.
  inner=0 if sign<0 else 1
  mid=start(rope(k,inner,1)).lerp(start(rope(k,inner,2)),.35)
  grasp=mid+panQ@V((-sign*.018,0,0))
  if drive:
   toward=unit(grasp-socket)
   target=mix(target,grasp-toward*.137+V((0,.036,.038)),drive)
  if p>65:
   target=mix(target,V((sign*.5,.25,.73)),ease((p-65)/27))
  pole=ry(w*.8)@V((sign*.67,-.5,-.91))
  elbow,wrist=limb(socket,target,pole,(H[fore]-H[arm]).length,(H[hand]-H[fore]).length)
  aim(arm,fore,elbow);aim(fore,hand,wrist)
  # forearm follows the elbow plane, with less wrist extension on the backswing
  setq(hand,Q[fore]@rz(-sign*(5+grip*12)))
  if drive:
   d=grasp-start(hand)
   if d.length>.025:
    # avoid wrist flips; align the palm only within its hinge envelope
    old=Q[hand]
    correction=(old@V((-sign*.039,-.18,.028))).rotation_difference(d)
    weight=min(1,rad(61)/max(.001,correction.angle))*drive
    setq(hand,Quaternion().slerp(correction,weight).to_matrix()@old)
  for finger in ('Index','Thumb'):
   for m in range(1,5):
    joint=hand+finger+str(m)
    setq(joint,Q[hand]@rz(-sign*grip*(9,37,51,60)[m-1]*(1 if finger=='Index' else .26)))
 if preview:return
 for k,bb in B.items():
  par=key(bb.parent) if bb.parent else None
  mat=Q.get(k,Q.get(par,M.Identity(3)))
  local=R[k].transposed()@(Q[par].transposed()@mat if par else mat)@R[k]
  q=local.to_quaternion()
  if k in poles and q.dot(poles[k])<0:q.negate()
  poles[k]=q
  bb.rotation_mode='QUATERNION';bb.rotation_quaternion=q
  bb.location=V((0,0,0)) if par else R[k].transposed()@(U[k]-H[k])
  if k in prop[1:]:bb.location=R[k].transposed()@(Q[par].transposed()@(U[k]-U[par])-(H[k]-H[par]))
  bb.scale=V((1,1,1))
 return ground, {k:[round(u,5) for u in t] for k,t in U.items() if k in ['RightHand','LeftHand','RightFoot','LeftFoot','Hips','Spine2']+prop}
def free_swing(k,anchors,keys):
 # Spherical pendulum at 240 Hz. Frame is 2.25 m per rig unit. Only driven actions exert tension.
 step=1/240; L=.974
 times=[interp(keys,i) for i in range(len(anchors))]
 seq=[]
 for i,t in enumerate(times):
  left=k==prop[1]; side=-1 if left else 1
  angle,outward=(t[8],t[9]) if left else (t[10],t[11])
  intentional=0
  if left and name=='02_SlamAttack':
   intentional=ease((i-4)/11)*(1-ease((i-51)/13))
  if not left and name=='03_SweepAttack':intentional=ease((i-4)/14)*(1-ease((i-43)/12))
  if not left and name=='04_Charge':intentional=ease((i-6)/11)
  if not left and name=='05_Shoot':intentional=1-ease((i-24)/12)
  if not left and name=='07a_StunEnter':intentional=1-ease(i/10)
  drive=ry(t[4]*.68+t[7])@rz(side*outward)@rx(-angle)@(-Y)
  # Lift while the fist pulls the inner strand. Return to gravity after release.
  neutral=unit(V((side*.023,-1,.008)))
  if i==0:
   u=unit(mix(neutral,drive,intentional));v=V((0,0,0))
  else:
   prev=anchors[i-1];nex=anchors[min(len(anchors)-1,i+1)]
   acc=(nex-anchors[i]*2+prev)*900
   if acc.length>16:acc=unit(acc)*16
   for _ in range(8):
    accel=(-Y*4.5-acc)/L
    v+=(accel-u*u.dot(accel)-v*(2.4+.95*ease((i-len(anchors)+25)/13)))*step
    u=unit(u+v*step);v-=u*u.dot(v)
   # Hull stop. Avoid the chest and keep the hanging chain below its attachment.
   if u.x*side<-.055:u.x=-.055*side;v.x=0
   if u.y>-.70:u=unit(V((u.x,-.82,u.z)))
   u=unit(mix(u,drive,intentional));v*=1-.7*intentional
  end=ease((i-(len(anchors)-1-12))/12)
  if name.startswith('09'):end=ease((i-(len(anchors)-1-25))/10)
  u=unit(mix(u,mix(neutral,drive,intentional),end))
  seq.append(u.copy())
 return seq
maxerr=[0]

results={}
for name,keys in clips.items():
 action=bpy.data.actions.new('TaiyiV6_'+name)
 action.use_fake_user=True
 a.animation_data.action=action
 s.frame_start=1;s.frame_end=keys[-1][0]+1
 poles.clear();trace=[];previousAxis={}
 preview=True;anchors={k:[] for k in prop[1:]}
 for f in range(s.frame_end):solve(interp(keys,f),f)
 swings={k:free_swing(k,ar,keys) for k,ar in anchors.items()}
 preview=False
 for f in range(s.frame_end):
  g,pos=solve(interp(keys,f),f);trace.append([g,pos])
  for k,bb in B.items():
   bb.keyframe_insert(data_path='rotation_quaternion',frame=f+1,group=k)
   if k in ['Hips']+prop[1:]:bb.keyframe_insert(data_path='location',frame=f+1,group=k)
 # Limit wrist chatter and soften the terminal brace without delaying the beam.
 select=[bb for k,bb in B.items() if k in ['RightHand','LeftHand'] or (name.startswith('09') and k in ['RightArm','LeftArm','LeftForeArm','RightForeArm'])]
 raw=[]
 for i in range(s.frame_end):
  s.frame_set(i+1);raw.append([bb.rotation_quaternion.copy() for bb in select])
 for i in range(1,len(raw)-1):
  for j,bb in enumerate(select):
   acc=Quaternion((0,0,0,0))
   for off in range(-4,5):
    bq=raw[max(0,min(len(raw)-1,i+off))][j].copy()
    if bq.dot(raw[i][j])<0:bq.negate()
    acc=acc+bq*(5-abs(off))
   bb.rotation_quaternion=raw[i][j].slerp(acc.normalized(),min(1,i/4,(len(raw)-1-i)/4))
   bb.keyframe_insert(data_path='rotation_quaternion',frame=i+1,group=key(bb))
 # Refine ground contact against the actual weighted mesh after hand filtering.
 if name.startswith(('08','09')):
  points=np.empty(len(body.data.vertices)*3,dtype=np.float32)
  for i in range(s.frame_end):
   s.frame_set(i+1)
   evaluated=body.evaluated_get(bpy.context.evaluated_depsgraph_get())
   evaluated.data.vertices.foreach_get('co',points)
   row=np.array(evaluated.matrix_world[2])
   floor=float((points.reshape(-1,3)@row[:3]).min()+row[3])
   delta=.00085-floor
   if abs(delta)>.00005:
    assert abs(delta)<.040,(name,i,floor)
    root=B['Hips']
    root.location+=(a.matrix_world.to_3x3()@R['Hips']).inverted()@V((0,0,delta))
    root.keyframe_insert(data_path='location',frame=i+1,group='Hips')
    for pos in trace[i][1].values():pos[1]+=delta
 results[name]=trace
 print('RESULT',name, min((round(t[0][prop[1]],4),i) for i,t in enumerate(trace)),min((round(t[0][prop[2]],4),i) for i,t in enumerate(trace)))
 s.frame_set(1)
 export(name,True)
print('RESULT MAX GAP',maxerr)
a.animation_data.action=bpy.data.actions['TaiyiV6_02_SlamAttack'];s.frame_end=78;s.frame_set(29)
(home/'metrics.json').write_text(json.dumps(results,indent=1))
bpy.ops.wm.save_as_mainfile(filepath=str(home/'Taiyi_V6.blend'))

