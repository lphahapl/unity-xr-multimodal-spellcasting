from pathlib import Path as P
import bpy,math,json,hashlib
w=P('Library/TYReview1216')
out={}
model=P('Assets/Art/Models/怪物/太一负衡偶')
def read(p):
 bpy.ops.wm.read_factory_settings(use_empty=True)
 s=bpy.context.scene;s.render.fps=30
 bpy.ops.import_scene.fbx(filepath=str(p.resolve()),anim_offset=0)
 a=next(o for o in s.objects if o.type=='ARMATURE')
 return s,a
def getbone(a):return {b.name:b.parent.name if b.parent else '' for b in a.data.bones}
s,a=read(next(model.glob('*.fbx')));bind=getbone(a);assert len(bind)==76
for p in sorted((model/'Animations').glob('*.fbx'))+sorted((w/'V8/bake').glob('*.fbx')):
 s,a=read(p);assert getbone(a)==bind
 act=a.animation_data.action
 lo,hi=map(round,act.frame_range)
 def snap(f):
  s.frame_set(f)
  return {b.name:b.matrix.copy() for b in a.pose.bones}
 first=snap(lo);last=snap(hi)
 gap=max((first[k].translation-last[k].translation).length for k in bind)*2250
 rot=max(abs(first[k].to_quaternion().dot(last[k].to_quaternion())) for k in bind)
 ang=max(2*math.degrees(math.acos(min(1,abs(first[k].to_quaternion().normalized().dot(last[k].to_quaternion().normalized()))))) for k in bind)
 if p.name.startswith(('01_','07b','08b')):assert gap<1 and ang<.15,(p,gap,ang)
 scale=max(abs(t-1) for b in a.pose.bones for t in b.scale)
 out[p.name]=dict(first=lo,last=hi,bones=len(bind),axis=[round(n,5) for n in a.rotation_euler],scale=list(a.scale),endScaleError=scale,start_end_mm=round(gap,3),start_end_deg=round(ang,4),hash=hashlib.sha256(p.read_bytes()).hexdigest())
 print('READ',p.name,round(gap,3),round(ang,4),out[p.name]['axis'],list(a.scale))
for key in ('02','03'):
 old,new=[x for n,x in out.items() if n.startswith(key)]
 for k in ('first','last','bones','axis','scale'):assert old[k]==new[k],(k,old,new)
(w/'hierarchy.json').write_text(json.dumps(out,ensure_ascii=False,indent=1),'utf8')
