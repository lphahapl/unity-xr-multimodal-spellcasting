"""Front-camera P01 release samples around every hand-labeled development attempt."""
from pathlib import Path
import csv, json, math, re, subprocess, threading
from PIL import Image, ImageDraw
from imageio_ffmpeg import get_ffmpeg_exe
from make_sheets import HERE, PHONE, END
# Human-only last held / first off estimates from uniformly sampled trial sheets.
COARSE={
4:(None,None,8.0,8.4),5:(10.4,11.6,16.8,17.2),6:(21.2,22,27.2,27.6),
7:(32.4,33.6,38.8,39.2),8:(46,46.4,50.8,51.6),9:(60.8,61.6,67.6,68),
10:(73.2,73.6,79.2,79.6),11:(84,84.8,89.6,90),12:(92.8,93.2,100.4,101.2),
13:(105.6,106.0,111.2,111.6),14:(113.6,114,119.2,119.6),15:(126.0,126.8,136.8,137.2),
16:(142.4,142.8,149.2,149.6),17:(154.8,155.2,160.4,160.8),18:(162.8,163.6,171.2,171.6),
19:(174.8,175.6,181.6,182.4),20:(186,186.8,192,192.4),21:(198,198.8,203.2,203.6),
22:(209.6,210.0,215.2,215.6),23:(218.4,219.2,222.8,223.2),24:(225.6,226.4,233.6,234.0),
25:(236,236.8,248.4,249.2),26:(253.2,254.0,261.2,262),27:(263.2,264,269.2,269.6),
28:(274.4,274.8,281.6,282),29:(284,284.8,291.2,292),30:(None,None,308,308.4)}
def run():
    entries={i:(round(v[2]-.2,1),round(v[3]+.4,1)) for i,v in COARSE.items()}
    expression='+'.join(f'between(t,{a-.010:.3f},{b+.010:.3f})' for a,b in entries.values())
    ff=get_ffmpeg_exe()
    cmd=[ff,'-nostdin','-hide_banner','-t',str(END),'-i',str(PHONE/'3582cfdb52e90d3bec215c9eac92b658.mp4'),
         '-map','0:v:0','-an','-vf',f"select='not(mod(n,3))*({expression})',showinfo,crop=610:544:158:0,scale=180:160",
         '-fps_mode','passthrough','-pix_fmt','rgb24','-f','rawvideo','pipe:1']
    p=subprocess.Popen(cmd,stdout=subprocess.PIPE,stderr=subprocess.PIPE); stamps=[]
    def ts():
        for ln in p.stderr:
            m=re.search(rb'\bn:\s*\d+\s+pts:\s*\d+\s+pts_time:\s*([\d.]+)',ln)
            if m: stamps.append(float(m[1]))
    m=threading.Thread(target=ts);m.start();frames=[]
    while True:
        b=p.stdout.read(180*160*3)
        if not b:break
        assert len(b)==180*160*3
        frames.append(Image.frombytes('RGB',(180,160),b))
    m.join();assert not p.wait() and len(stamps)==len(frames) and max(stamps)<311
    dst=HERE/'release-detail';dst.mkdir(exist_ok=True);idx={}
    for i,(lo,hi) in entries.items():
        sub=[(t,image) for t,image in zip(stamps,frames) if lo-.01<=t<=hi+.01]
        idx[i]=[t for t,_ in sub]
        sheet=Image.new('RGB',(6*181,math.ceil(len(sub)/6)*178),'#14191e')
        draw=ImageDraw.Draw(sheet)
        for j,(at,im) in enumerate(sub):
            x,y=j%6*181,j//6*178
            sheet.paste(im,(x,y));draw.text((x+2,y+160),f'{i}   {at:.2f}s',fill='white')
        sheet.save(dst/f'{i:02}.jpg',quality=87)
    (HERE/'release-pts.json').write_text(json.dumps(idx,indent=1),encoding='utf8')
if __name__=='__main__':run()

