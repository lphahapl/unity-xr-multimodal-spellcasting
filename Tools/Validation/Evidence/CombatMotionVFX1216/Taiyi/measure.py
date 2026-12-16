from pathlib import Path as P
import csv,json,hashlib,sys
w=P(__file__).resolve().parent
if not (w/'V6').is_dir():w=P('Library/TYReview1216')
report={}
for v in sys.argv[1:] or ['V6','V7','V8']:
 data=report[v]={}
 for hz in (30,72,90):
  rec=data[hz]={}
  file=w/v/f'film-{hz}.csv' if hz==30 or v=='V8' else w/v/f'{hz}.csv'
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
(w/'metrics-unity.json').write_text(json.dumps(report,indent=1))
if 'V8' in report:
 for hz in (30,72,90):
  before=report['V6'][hz];after=report['V8'][hz]
  assert before['sweep']['event_mm']>2000 and after['sweep']['event_mm']<60
  for move in ('slam','sweep'):
   a,b=before[move],after[move]
   assert b['fire']==a['fire']
   assert b['foot'][0]<15 and b['chain'][0]<40 and b['length'][0]<1
   assert b['floor'][0]>-40 and (move!='slam' or abs(b['pan'][0])<40)
   assert b['grip'][0]<a['grip'][0] and len(b['crossing_frames'])<len(a['crossing_frames'])
  assert after['timeoutFloor'][0]<-300
 print('PASS event timing, lane, planted feet, suspension and relative grip/crossing improvements. Timeout defect reproduced.')
