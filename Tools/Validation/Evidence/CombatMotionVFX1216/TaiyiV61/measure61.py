from pathlib import Path as P
import csv,json,hashlib,sys
w=P(__file__).resolve().parent
if not (w/'V60').is_dir():w=P('Library/TYReview1216')
report={}
for v in ['V60','V61']:
 data=report[v]={}
 for hz in (30,72,90):
  rec=data[hz]={}
  file=w/v/f'film-{hz}.csv'
  rows=list(csv.DictReader(file.open()))
  def f(x,n):return float(x[n])
  def peak(arr,attr,func=max,timeline='pf'):
   r=func(arr,key=lambda x:f(x,attr))
   return [round(f(r,attr)*1000,3),int(r[timeline])]
  def span(arr,k):return round((max(f(x,k) for x in arr)-min(f(x,k) for x in arr))*1000,3)
  for act,begin,end,hand in [('slam',22,47,'L'),('sweep',19,45,'R')]:
   group=[x for x in rows if x['phase']=='Normal'+act.capitalize()]
   grip=[x for x in group if begin-.001<=f(x,'pf')*30/hz<=end+.001]
   assert len([x for x in group if x['release']==act])==1
   release=next(x for x in group if x['release']==act)
   cross=[int(x['pf']) for x in group if int(x['cross'])]
   rec[act]=dict(fire=int(release['pf']),event_mm=round(f(release,'left' if hand=='L' else 'waveGap')*1000,3),foot=max(peak(group,'footL'),peak(group,'footR')),floor=peak(group,'floor',min),chain=peak(group,'chain'),length=peak(group,'length'),grip=peak(grip,'grip'+hand),pan=peak(group,'left' if hand=='L' else 'right',min),crossing_frames=cross,max_branches=max((int(x['cross']),int(x['pf'])) for x in group),panR_at_event=[float(release[k]) for k in ('panX','panY','panZ')])
   a=rec[act]
   print(v,hz,act,*[a[k] for k in ['event_mm','foot','floor','chain','grip','max_branches']],len(cross))
  assert len(set(r['state'] for r in rows))==13
  assert len([x for x in rows if x['release']=='orb'])==1
  rec['orb']=int(next(x for x in rows if x['release']=='orb')['pf'])
  timeout=[x for x in rows if x['path']=='timeout']
  low=[x for x in rows if x['path']=='low' and x['phase']=='Sealed']
  stand=[x for x in rows if x['path']=='stand' and x['phase']=='Defeated']
  assert len(low)>hz*3 and len(stand)>hz*3
  assert not any(x['state'] in ('Idle','StunRecover','Death') for x in low)
  assert len([x for x in rows if x['path']=='main' and x['state']=='HitReact'])<hz
  assert all(x['state']!='HitReact' for x in rows if x['phase'] in ('NormalSlam','NormalSweep'))
  rec['timeoutFloor']=peak(timeout,'floor',min,'f')
  rec['timeoutHead']=peak(timeout,'head',max,'f')
  rec['lowHipMax']=peak(low,'hip',max,'f')
  rec['endMotion']=[max(span(k[-hz//2:],axis) for axis in ('head','hip','panY','chest')) for k in (stand,low)]
  rec['states']={}
  for state in sorted(set(x['state'] for x in rows)):
   subset=[x for x in rows if x['state']==state]
   item=rec['states'][state]={'floor_min_mm':peak(subset,'floor',min,'f')[0],'chain_gap_max_mm':peak(subset,'chain',max,'f')[0],'max_cross':max(int(x['cross']) for x in subset)}
   for attr in ['floor','chain','length','cross']:
    r=(min if attr=='floor' else max)(subset,key=lambda x:f(x,attr))
    item[attr]=[r['path'],int(r['f']),f(r,attr)]
   if state in ('StunHold','ParalyzeHold','Idle'):
    holds=[x for x in subset if x['path']=={'StunHold':'break','ParalyzeHold':'timeout','Idle':'main'}[state] and x['next']=='-']
    item['seam_steps_mm']=[round(1000*max(abs(f(x,k)-f(y,k)) for k in ['hip','head','chest','panY','left','right']),3) for x,y in zip(holds,holds[1:]) if int(f(y,'norm'))>int(f(x,'norm')) and f(y,'f')==f(x,'f')+1]
  print('timeout',rec['timeoutFloor'],'end',rec['endMotion'])
import math
def diff(a,b,part):
 p=[float(a[part+'Q'+x]) for x in 'xyzw']
 q=[float(b[part+'Q'+x]) for x in 'xyzw']
 d=abs(sum(x*y for x,y in zip(p,q)))/(math.hypot(*p)*math.hypot(*q))
 return round(math.degrees(2*math.acos(min(1,d))),5)
for hz in (30,72,90):
 orig,edit=[list(csv.DictReader((w/v/f'film-{hz}.csv').open())) for v in ['V60','V61']]
 assert len(orig)==len(edit)
 assert all(x[k]==y[k] for x,y in zip(orig,edit) for k in ['phase','pf','state','next','release','hip','yaw'])
 for name in ['slam','sweep']:
  a,b=report['V60'][hz][name],report['V61'][hz][name]
  pair=[(x,y) for x,y in zip(orig,edit) if x['phase']=='Normal'+name.capitalize()]
  assert b['fire']==a['fire'] and abs(b['event_mm']-a['event_mm'])<2
  assert b['foot'][0]<15 and b['chain'][0]<40 and b['length'][0]<1
  assert b['floor'][0]>-40 and (name!='slam' or abs(b['pan'][0])<40)
  b['max_head_delta_deg']=max(diff(x,y,'head') for x,y in pair)
  b['max_chest_delta_deg']=max(diff(x,y,'chest') for x,y in pair)
  b['max_grip_change_mm']=round(max(abs(float(x[k])-float(y[k]))*1000 for x,y in pair for k in ('gripL','gripR')),3)
  b['cmp']={}
  axis='panLY' if name=='slam' else 'panX'
  for fi in ([10,29,31,37,62] if name=='slam' else [22,34,35,40,45,46]):
   x,y=min(pair,key=lambda t:abs(float(t[0]['pf'])/hz-fi/30))
   b['cmp'][fi]=[int(y['pf']),float(x[axis]),float(y[axis]),diff(x,y,'chest')]
  print(hz,name,b['max_head_delta_deg'],b['max_chest_delta_deg'],b['max_grip_change_mm'],b['cmp'][29 if name=='slam' else 45],len(b['crossing_frames'])-len(a['crossing_frames']))
  assert b['max_head_delta_deg']<1.0
  x=b['cmp'][29 if name=='slam' else 45]
  assert x[2]-x[1]>(.30 if name=='slam' else .70)
(w/'metrics61.json').write_text(json.dumps(report,indent=1))
print('PASS V6.1 timing, unchanged stance, gaze, increased range and suspension. Wave offset, grip and crossings reported separately.')
