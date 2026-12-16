# Independent stills only. No new Actions, keys or scene saves.
from pathlib import Path
import sys
wd=Path(__file__).resolve().parent
base=Path.cwd()/'ArtSource/Characters/TaiyiBoss'
v7=(base/'V7/build.py').read_text('utf8')
exec(v7[:v7.index('results={}')].replace('home=Path(__file__).resolve().parent',"home=base/'V7'").replace("out=home/'bake'","out=wd/'bake'"))
a.animation_data_clear()
v6=(base/'V6/build.py').read_text('utf8')
exec(v6[v6.index('J=pose'):v6.index('# Contact poses')])
I=mod(I,L=2,A=-2,l=4,b=4)
C=mod(C,w=12,beam=13,A=36,b=14,L=-5,lh=.06,rh=.69,grip=.98)
K=mod(K,p=37,head=-12,beam=22,L=6,A=-4,rh=.18)
D=mod(D,p=24,head=3,w=-6,beam=-7,r=-4,L=4,A=3)
F=mod(F,w=9,r=6,beam=7,L=1,A=2)
G=mod(D,p=44,h=.514,head=9,w=5,beam=2,r=4,L=11,A=-3)
stills={
1:[I,mod(J,p=15,h=1.004,z=-.029,r=2,beam=-3,L=-6,A=2,rh=.08),mod(J,p=12,h=1.016,w=-2,beam=4,L=7,A=-4,lh=.1),mod(I,h=1.05,p=7,z=-.074,beam=2,A=7,L=1,rh=.06),I],
2:[I,mod(I,p=-9,x=-.067,w=14,r=9,beam=-2,head=12,rh=.21,lh=-.06,L=13,A=7),mod(J,p=18,w=8,r=4,beam=12,head=-11,L=3,A=-9,lh=.08),mod(I,beam=-5,p=12,L=-4,A=6),I],
5:[I,mod(J,h=.87,p=22,w=6,z=-.14,beam=-4,head=-16,L=3,A=-6,rh=.13),mod(C,p=4,beam=6,w=19,A=18,rh=.53,L=-7),mod(C,p=-9,w=15,beam=17,A=44,lh=.01,rh=.78,L=4),C],
6:[C,mod(C,h=.872,z=-.16,p=1,w=28,r=6,beam=7,A=23,b=19,rh=.47),pose(-.052,1.006,.033,18,-24,0,-6,6,-7,9,59,4,.07,.97,head=-16,grip=.18),pose(-.042,1.032,-.106,-13,-17,7,10,3,7,9,62,6,.05,.75,head=7,grip=.2),I],
7:[C,mod(C,p=-12,r=13,h=1.016,x=-.053,w=19,beam=5,A=24,head=14,rh=.43,grip=.21),mod(K,h=.55,p=28,r=15,beam=14,head=-9,L=15,A=-6),mod(K,p=48,beam=27,h=.562,L=1,A=11,head=-6),K],
8:[K,mod(K,p=40,h=.58,head=-10,L=3,beam=22),mod(K,p=39,beam=25,A=1,L=4,rh=.14),mod(K,p=34,head=-14,beam=20,h=.603,A=-7,L=9),K],
9:[K,mod(K,x=-.01,p=45,h=.576,w=8,head=-22,beam=21,L=-1,A=3),mod(K,x=.062,h=.74,kl=.72,p=31,w=2,r=4,beam=12,L=-5,A=7),mod(I,p=16,x=.043,beam=-7,h=.991,lh=.19,L=9,A=-5,head=-12),I],
10:[I,mod(K,h=.72,kl=.73,p=16,r=13,w=17,beam=18,L=10,A=-7),K,mod(D,h=.497,p=38,r=-8,w=-9,beam=-14,L=12,A=5),D],
11:[D,mod(D,p=27,head=5,beam=-7,L=2),mod(D,p=28,head=7,beam=-10,L=4,A=1),mod(D,p=23,beam=-8,L=6,A=4),D],
12:[I,mod(I,p=-10,w=17,h=1.046,beam=3,r=8,head=14,rh=.23,L=15,A=6),mod(K,p=27,w=22,r=15,beam=23,head=10,L=12,A=-4),mod(F,p=113,w=13,beam=12,r=8,L=6,A=-2,h=.36),F],
13:[D,mod(D,p=30,head=16,w=-8,beam=-10,L=3,A=2),G,mod(F,p=114,h=.354,beam=9,L=6,A=-1),F]}
name='board';twist[name]=[(0,0)]
preview=False
def place(t):
 global swings
 swings={k:[ry(t[4]*.55)@rz(side*t[i+1])@rx(-t[i])@(-Y)] for k,i,side in [(prop[1],8,-1),(prop[2],10,1)]}
 poles.clear();solve(t,0);bpy.context.view_layer.update()
 core.location=a.matrix_world@B['Spine2'].matrix@B['Spine2'].bone.matrix_local.inverted()@(H['Spine2']+Z*.2)
def mat(label,col,mt,rough):
 m=bpy.data.materials.new(label);m.use_nodes=True
 bs=m.node_tree.nodes.get('Principled BSDF')
 for k,v in [('Base Color',(*col,1)),('Metallic',mt),('Roughness',rough)]:bs.inputs[k].default_value=v
 return m,bs
br,bs=mat('patina',(.37,.18,.07),.48,.43)
tex=Path.cwd()/'Assets/Art/Models/怪物/太一负衡偶/Textures'
for title in ['颜色','法线']:
 im=br.node_tree.nodes.new('ShaderNodeTexImage');im.image=bpy.data.images.load(str(tex/('太一_'+title+'_2K.png')))
 if title=='颜色':br.node_tree.links.new(im.outputs[0],bs.inputs[0])
 else:
  im.image.colorspace_settings.name='Non-Color'
  nm=br.node_tree.nodes.new('ShaderNodeNormalMap');nm.inputs[0].default_value=.56
  br.node_tree.links.new(im.outputs[0],nm.inputs[1]);br.node_tree.links.new(nm.outputs[0],bs.inputs['Normal'])
body.data.materials.clear();body.data.materials.append(br)
bpy.ops.mesh.primitive_uv_sphere_add(radius=.17/2.25)
core=bpy.context.object
m,b=mat('core',(.7,.04,.01),.2,.21)
b.inputs['Emission Color'].default_value=(1,.05,.012,1);b.inputs['Emission Strength'].default_value=3.3;core.data.materials.append(m)
bpy.ops.mesh.primitive_plane_add(size=200,location=(0,0,-.002));bpy.context.object.data.materials.append(mat('slate',(.061,.093,.103),.12,.64)[0])
for radius in [1.48,1.52]:
 bpy.ops.mesh.primitive_torus_add(major_radius=radius,minor_radius=.003,major_segments=150,minor_segments=6,location=(0,0,-.002))
 bpy.context.object.data.materials.append(mat('line',(.41,.255,.108),.32,.53)[0])
s.world=bpy.data.worlds.new('light');s.world.color=(.27,.36,.41)
def look(o,h):o.rotation_euler=(V((0,0,h))-o.location).to_track_quat('-Z','Y').to_euler()
for pos,col,pow,size in [((-2.2,-3,4),(1,.8,.58),240,2.6),((2.1,-2.5,2.6),(.56,.79,1),120,2.4),((.9,1.8,3.3),(1,.64,.34),365,1.9)]:
 bpy.ops.object.light_add(type='AREA',location=pos);light=bpy.context.object;light.data.energy=pow;light.data.color=col;light.data.shape='DISK';light.data.size=size;look(light,1)
bpy.ops.object.camera_add();cam=s.camera=bpy.context.object;cam.data.lens=40
s.render.engine='CYCLES';s.cycles.samples=8;s.cycles.use_denoising=True;s.cycles.max_bounces=3
s.render.resolution_percentage=100;s.render.resolution_x=696;s.render.resolution_y=600;s.render.image_settings.file_format='PNG'
s.view_settings.view_transform='AgX';s.view_settings.look='AgX - Medium High Contrast'
s.render.use_persistent_data=True
prefs=bpy.context.preferences.addons['cycles'].preferences
prefs.compute_device_type='OPTIX';prefs.get_devices()
if any(d.type=='OPTIX' for d in prefs.devices):
 for dev in prefs.devices:dev.use=dev.type=='OPTIX'
 s.cycles.device='GPU';s.cycles.samples=20
wd=wd/'stills';wd.mkdir(exist_ok=True)
print('MODEL',a.matrix_world,body.dimensions,len(body.data.vertices),len(B))
for idx,seq in stills.items():
 for j,t in enumerate(seq+[seq[{7:3,9:2,10:3,12:3,13:3}.get(idx,2)]]):
  out=wd/f'TY{idx:02}-{j}.png'
  if out.exists():continue
  if 'test' in sys.argv and (idx,j) not in [(1,0),(6,2),(13,5)]:continue
  place(t)
  cam.location=(0,-3.82,.711) if j<5 else (3.4,-1.65,1.45)
  look(cam,1.035 if idx not in (8,11,13) else .785)
  s.render.filepath=str(out);bpy.ops.render.render(write_still=True)
