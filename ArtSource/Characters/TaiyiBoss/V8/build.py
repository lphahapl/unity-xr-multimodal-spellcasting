"""Taiyi directional attacks, edition 8.
From PICO root: blender -b --factory-startup --python-exit-code 1 --python ArtSource/Characters/TaiyiBoss/V8/build.py
Uses the immutable V6 skeleton. Time in keys is relative frame at 30 fps (Blender scene starts on 1).
"""
from pathlib import Path
from math import radians as rad, pi, sin, cos, sqrt
from mathutils import Vector as V, Matrix as M, Quaternion
import hashlib, json, bpy
import numpy as np
home=Path(__file__).resolve().parent
source=Path.cwd()/'ArtSource/Characters/TaiyiBoss/V6'/'Taiyi_V6.blend'
assert hashlib.sha256(source.read_bytes()).hexdigest()=='ef569f13db623ce5e315e682bc81f7e1ef3e6646c50d40e429304344b3f6c89c'
bpy.ops.wm.open_mainfile(filepath=str(source), load_ui=False)
bpy.context.preferences.filepaths.save_version=0
out=home/'bake'
out.mkdir(exist_ok=True)
s=bpy.context.scene
s.render.fps=30
a=bpy.data.objects['Taiyi_Armature']
body=bpy.data.objects['Taiyi_Body']
P='mixamorig:'
prop=['Taiyi_BalanceBeam','Taiyi_ScalePan_L','Taiyi_ScalePan_R']
crown={k:'Hanger_'+k[-1] for k in prop[1:]}
def rope(k,i,j):return 'Chain_%s_%d_%d'%(k[-1],i+1,j+1)
# Recover the exact ten rim locations from the original bind pose.
pins={}; minY={}
bodyToArmature=a.matrix_world.inverted() @ body.matrix_world
for k in prop[1:]:
 pins[k]=[(a.data.bones[rope(k,i,0)].head_local,a.data.bones[rope(k,i,2)].tail_local) for i in range(5)]
 group=body.vertex_groups[k].index
 minY[k]=np.array([bodyToArmature@v.co-a.data.bones[k].head_local for v in body.data.vertices if any(g.group==group and g.weight>.99 for g in v.groups)])
 assert len(minY[k])>100
bpy.context.view_layer.objects.active=a
for o in s.objects:o.select_set(o==a)

# V6 rig helpers: joint-space rotations, planted two-link legs and arms.
def export(name,anim):
 assert bpy.ops.export_scene.fbx(filepath=str(out/(name+'.fbx')),use_selection=True,axis_forward='-Z',axis_up='Y',apply_scale_options='FBX_SCALE_ALL',object_types={'ARMATURE'} if anim else {'ARMATURE','MESH'},bake_anim=anim,bake_anim_use_all_actions=False,bake_anim_use_nla_strips=False,bake_anim_force_startend_keying=True,bake_anim_step=1,bake_anim_simplify_factor=0.06,add_leaf_bones=False,path_mode='STRIP')=={'FINISHED'}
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
# Monotone Hermite with a separate derivative for each channel. Do not
# brake all joints at the same instant just because a single part hits a key.
def interp(keys,f):
 if f<=0:return keys[0][1]
 if f>=keys[-1][0]:return keys[-1][1]
 def slope(i):
  t,val=keys[i]
  if i==0 or i==len(keys)-1:return val*0
  t0,A=keys[i-1];t1,D=keys[i+1]
  l=(val-A)/(t-t0);r=(D-val)/(t1-t)
  if np.isscalar(l):return 2*l*r/(l+r) if l*r>0 else 0
  return np.divide(2*l*r,l+r,out=val*0,where=(l*r)>0)
 for i,((t,A),(u,D)) in enumerate(zip(keys,keys[1:])):
  if f<=u:
   r=(f-t)/(u-t)
   return mix(A,D,ease(r))+(u-t)*r*(1-r)*((1-r)*slope(i)-r*slope(i+1))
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
# Shoulders, yoke and bowls lag the planted legs. Slam's ground contact
# stays at relative frame 37 while the neck continues absorbing momentum.
slam=pose(-.075,.706,.045,40,30,14,39,3,13,9,19,17,.27,.33,head=-24,grip=.95)
load=pose(.084,1.056,-.068,-5,-8,-12,-33,-5,60,17,2,7,.89,.04,head=10,grip=1)
swing=pose(-.076,.744,.006,20,-20,-10,-31,8,9,10,34,-8.5,.1,.67,head=-15,grip=1)
clips={
 '02_SlamAttack':[
  (0,I),
  (6,pose(.018,.935,-.082,17,-3,-2,-2,-3,1,7,9,7,.06,.06,head=-10,grip=.66)),
  (11,pose(.056,.873,-.132,25,-8,-6,-7,-5,-8,9,11,9,.18,.12,head=-19,grip=.8)),
  (17,pose(.078,.973,-.105,12,-12,-8,-19,-4,10,14,6,12,.62,.1,head=-6,grip=.94)),
  (24,mod(load,h=1.037,p=-3,L=50,beam=-30,w=-11,lh=.84)),
  (28,load),
  (31,mod(load,h=1.013,p=2,w=-3,L=67,beam=-35,head=2)),
  (37,slam),
  (40,mod(slam,h=.681,p=47,beam=37,w=34,L=10,A=29,grip=.93,head=-25)),
  (46,mod(slam,h=.698,p=43,beam=38,w=33,L=9,A=15,grip=.9,head=-35)),
  (51,mod(slam,h=.705,p=41,beam=39,w=31,L=10,A=18,lh=.23,rh=.17,grip=.83,head=-35)),
  (62,pose(-.06,.922,-.072,25,10,5,12,5,17,7,-6,9,.17,.04,head=-20,grip=.62)),
  (70,mod(I,p=7,beam=-5,L=-2,A=7,w=-5,head=-3)),
  (77,I)],
 # Stay low and bank into the right-hand rail. Release from its start instead
 # of swinging the dish above the chest. Only after release is the yoke free.
 '03_SweepAttack':[
  (0,I),
  (7,pose(.055,.917,-.096,17,6,-3,-5,-5,4,6,-3,8,.12,.18,head=-11,grip=.7)),
  (14,pose(.106,.878,-.136,22,35,-8,-9,-8,6,8,-10,17,.21,.31,head=-15,grip=.85)),
  (23,pose(.117,.869,-.112,17,58,-10,-13,-3,12,10,7,23,.1,.5,head=-11,grip=.97)),
  (27,pose(.043,.786,-.081,20,43,-13,-18,5,8,10,17,22,.12,.58,head=-14,grip=1)),
  (34,swing),
  (40,pose(-.109,.858,.031,24,-49,2,-8,6,9,12,43,12,.15,.72,head=-17,grip=.96)),
  (46,pose(-.12,.897,.01,23,-59,9,8,2,8,16,32,19,.16,.58,head=-12,grip=.85)),
  (53,pose(-.112,.877,-.05,21,-48,10,16,-7,-2,15,12,16,.12,.42,head=-15,grip=.73)),
  (61,pose(-.056,.928,-.09,15,-24,5,9,-9,-6,9,7,14,.09,.23,head=-10,grip=.65)),
  (73,mod(I,w=1,beam=-4,lag=-3,A=-6,L=9,head=-5)),
  (80,I)]}
# Independent head and hip direction offsets. They do not affect actor yaw.
twist={
 '02_SlamAttack':[(0,0),(9,-4),(20,-5),(27,0),(32,9),(39,7),(47,4),(56,0),(77,0)],
 '03_SweepAttack':[(0,0),(8,6),(19,7),(25,-2),(31,-12),(37,-7),(43,0),(52,6),(62,2),(80,0)]}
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
 setq('Hips',rot(p*.14,w*.24+interp(twist[name],frame),r*.2))
 for i,k in enumerate(['Spine','Spine1','Spine2']):
  f=(.52,.84,1)[i];setq(k,rot(p*f,w*f,r*f))
 # Hold the white slit on the preselected lane while the shoulders wind up.
 release=37 if name=='02_SlamAttack' else 34
 fix=ease(frame/5)*(1-ease((frame-release)/13))
 headYaw=w*mix(.35,.025,fix)
 setq('Neck',rot(p+head*.47,mix(w,headYaw,.47),r*.62))
 setq('Head',rot(p+head,headYaw,r*mix(.57,.12,fix)))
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
  spin=w*.22+(-43*ease((frame-20)/10)*(1-ease((frame-62)/13)) if sign>0 and name.startswith("03") else 44*ease((frame-10)/10)*(1-ease((frame-36)/10)) if sign<0 and name.startswith("02") else 0)
  q=(-Y).rotation_difference(down).to_matrix()@ry(spin)
  setq(crown[k],q)
  pin=pivot+q@(pins[k][0][0]-H[crown[k]])
  # Horizontal tray with a modest transient pitch; supported by the longest taut strand.
  horizontal=V((down.x,0,down.z))
  panQ=(-Y).rotation_difference(unit(-Y+horizontal*.22)).to_matrix()@ry(spin)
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
  if level>0:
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
   axis=unit(radialVector-u*radialVector.dot(u))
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
  if sign<0 and name=='02_SlamAttack':drive=ease((grip-.61)/.30)
  elif sign>0 and name=='03_SweepAttack':drive=ease(lift/.54)
  # Wrist tracks the inner suspension. Fingers curl round contact, not through the bowl.
  inner=0 if sign<0 else 1
  mid=start(rope(k,inner,1)).lerp(start(rope(k,inner,2)),.35)
  grasp=mid+panQ@V((-sign*.018,0,0))
  if drive:
   toward=unit(grasp-socket)
   target=mix(target,grasp-toward*.137+V((0,.036,.038)),drive)
  active=(sign<0 and name.startswith('02')) or (sign>0 and name.startswith('03'))
  factor=ease(frame/11)*(1-ease((frame-clips[name][-1][0]+12)/12))
  if not active:target=mix(target,socket+ry(w)@V((sign*.015,-.53,.36)),factor*.72)
  if active and sign>0:target=mix(target,socket+ry(w)@V((-.10,-.52,.36)),ease((frame-44)/10)*(1-ease((frame-62)/11))*.82)
  pole=ry(w*.8)@V((sign*mix(.67,-.18 if active else .04,factor),-.5,-.91))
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
   # Passive pan clears the arm as the beam inclines.
   clearance=ease(i/12)*(1-ease((i-len(anchors)+15)/14))
   outside=ry(t[4]+t[7])@V((side,0,0))
   limit=mix(-.055,.445,clearance)
   if u.dot(outside)<limit:
    u=unit(u+outside*(limit-u.dot(outside)))
    v-=v.dot(outside)*outside
   if u.y>-.70:u=unit(V((u.x,-.82,u.z)))
   u=unit(mix(u,drive,intentional));v*=1-.7*intentional
  end=ease((i-(len(anchors)-1-12))/12)
  u=unit(mix(u,mix(neutral,drive,intentional),end))
  seq.append(u.copy())
 return seq
maxerr=[0]

# Frame 34.2 is the analytic release. Frame 35 is the latest sampled release at 30 Hz.
# Preserve lumbar follow-through while the platter rolls through its low stop.
sweep=clips['03_SweepAttack']
early=interp(sweep,34.13)
late=interp(sweep,34.26)
sweep[5:6]=[(34,early),(35,late)]
assert [t for t,_ in sweep]==[0,7,14,23,27,34,35,40,46,53,61,73,80]
results={}
for name,keys in clips.items():
 action=bpy.data.actions.new('TaiyiV8_'+name)
 action.use_fake_user=True
 a.animation_data.action=action
 s.frame_start=1;s.frame_end=keys[-1][0]+1
 poles.clear();trace=[]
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
 # Bring the opposing fingertips to the inner bridle only while actually loaded.
# Solve in armature space after the wrist low-pass. Keep the pole on its initial side.
 hit=name.startswith('02')
 arm='Right' if hit else 'Left'
 chain='Chain_L_1_' if hit else 'Chain_R_2_'
 u,v,h=[B[arm+part] for part in ('Arm','ForeArm','Hand')]
 before={}
 for i in range(s.frame_end):
  s.frame_set(i+1)
  blend=ease((i-11)/11)*(1-ease((i-47)/13)) if hit else ease((i-9)/10)*(1-ease((i-45)/12))
  palm=(B[arm+'HandIndex2'].head+B[arm+'HandThumb2'].head)*.5
  A,E,W=u.head.copy(),v.head.copy(),h.head.copy()
  n,m=B[chain+'2'].head,B[chain+'3'].head
  # Allow a small amount of travel along the chain when the arm opens out.
  hold=n.lerp(m,max(.05,min(.83,(palm-n).dot(m-n)/(m-n).length_squared)))
  offset=palm-W
  desired=hold-offset
  span=(A-E).length+(E-W).length
  corr=Quaternion()
  if (desired-A).length>span-.012:
   q=offset.rotation_difference(hold-A)
   corr=Quaternion().slerp(q,min(1,rad(39)/max(.001,q.angle),((desired-A).length-span+.012)*12))
   desired=hold-corr@offset
  el,wr=limb(A,mix(W,desired,blend),E-A,(A-E).length,(E-W).length)
  el=A+Quaternion(unit(wr-A),rad((57 if hit else -55)*blend))@(el-A)
  if hit:
   # Keep the elbow moving in a continuous plane through the quick downward stroke.
   stop=ease((i-29)/3)*(1-ease((i-35)/3))
   axis=unit(wr-A)
   traverse=unit(V((mix(-.48,.68,ease((i-30)/7)),-.55,-.96)))
   turn=A+axis*axis.dot(el-A)
   arc=el-turn
   pole=unit(traverse-axis*traverse.dot(axis))
   el=turn+unit(mix(unit(arc),pole,stop))*arc.length
  correction=[(E-A).rotation_difference(el-A),(W-E).rotation_difference(wr-el),Quaternion().slerp(corr,blend)]
  new=[dq.to_matrix()@bone.matrix.to_3x3() for dq,bone in zip(correction,[u,v,h])]
  par=u.parent.matrix.to_3x3()
  for bone,world in zip((u,v,h),new):
   rot0=bone.parent.bone.matrix_local.to_3x3().transposed()@bone.bone.matrix_local.to_3x3()
   rot1=(rot0.transposed()@par.transposed()@world).to_quaternion()
   if bone.name in before and rot1.dot(before[bone.name])<0:rot1.negate()
   before[bone.name]=rot1
   bone.rotation_quaternion=rot1
   bone.keyframe_insert(data_path='rotation_quaternion',frame=i+1,group=key(bone))
   par=world
  bpy.context.view_layer.update()
  if blend==1:
   mid=(B[arm+'HandIndex2'].head+B[arm+'HandThumb2'].head)*.5
   print("GRIP",name,i,round((mid-hold).length*2.25,4))




 # Distribute axial roll across the approach without shifting either joint.
 if hit:
  old=[]
  for i in range(s.frame_end):
   s.frame_set(i+1)
   old.append([bone.matrix.to_quaternion() for bone in (u,v,h)])
  for i in range(12,43):
   s.frame_set(i+1)
   world=[]
   for j,bone in enumerate((u,v,h)):
    total=Quaternion((0,0,0,0))
    for off in range(-4,5):
     q=old[i+off][j].copy()
     if q.dot(old[i][j])<0:q.negate()
     total=total+q*(5-abs(off))
    q=old[i][j].slerp(total.normalized(),ease((i-12)/5)*(1-ease((i-36)/6)))
    axis=bone.matrix.to_quaternion().inverted()@unit(((v if j==0 else h).head if j<2 else (B[arm+'HandIndex2'].head+B[arm+'HandThumb2'].head)*.5)-bone.head)
    q=(q@axis).rotation_difference(old[i][j]@axis)@q
    world.append(q)
   par=u.parent.matrix.to_quaternion()
   for bone,ori in zip((u,v,h),world):
    bind=bone.parent.bone.matrix_local.to_quaternion().inverted()@bone.bone.matrix_local.to_quaternion()
    result=bind.inverted()@par.inverted()@ori
    if result.dot(bone.rotation_quaternion)<0:result.negate()
    bone.rotation_quaternion=result
    bone.keyframe_insert(data_path='rotation_quaternion',frame=i+1,group=key(bone))
    par=ori


 results[name]=trace
 print('RESULT',name, min((round(t[0][prop[1]],4),i) for i,t in enumerate(trace)),min((round(t[0][prop[2]],4),i) for i,t in enumerate(trace)))
 s.frame_set(1)
 export(name,True)
print('RESULT MAX GAP',maxerr)

assert maxerr[0]<.0001
a.animation_data.action=bpy.data.actions['TaiyiV8_02_SlamAttack']
s.frame_end=78;s.frame_set(29)
(home/'metrics.json').write_text(json.dumps(results,indent=1))
bpy.ops.wm.save_as_mainfile(filepath=str(home/'Taiyi_V8.blend'))
