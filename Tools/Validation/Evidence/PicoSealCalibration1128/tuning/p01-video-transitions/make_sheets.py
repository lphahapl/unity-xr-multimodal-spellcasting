"""Make front-camera-only review sheets from P01 development footage at recorded PTS."""
from pathlib import Path
import csv
import json
import math
import re
import subprocess
import threading

from PIL import Image, ImageDraw
from imageio_ffmpeg import get_ffmpeg_exe

HERE=Path(__file__).resolve().parent
REPO=next(p for p in HERE.parents if (p/'ProjectSettings/ProjectVersion.txt').exists())
PHONE=REPO/'Library/SealCalibration1128/ThreeWearers/P01Review/phone'
END=310.6
def read_frames():
    source=PHONE/'3582cfdb52e90d3bec215c9eac92b658.mp4'
    # Restrict the input before any video filter. Last development attempt ended at 309.187 s.
    cmd=[get_ffmpeg_exe(),'-nostdin','-hide_banner','-t',str(END),'-i',str(source),'-map','0:v:0','-an',
         '-vf',"select='not(mod(n,6))',showinfo,crop=460:478:221:0,scale=180:187",'-fps_mode','passthrough',
         '-pix_fmt','rgb24','-f','rawvideo','pipe:1']
    p=subprocess.Popen(cmd,stdout=subprocess.PIPE,stderr=subprocess.PIPE)
    pts=[]
    def times():
        for ln in p.stderr:
            m=re.search(rb'\bn:\s*\d+\s+pts:\s*\d+\s+pts_time:\s*([\d.]+)',ln)
            if m: pts.append(float(m[1]))
    monitor=threading.Thread(target=times);monitor.start()
    frames=[];size=180*187*3
    while True:
        data=p.stdout.read(size)
        if not data: break
        assert len(data)==size
        frames.append(Image.frombytes('RGB',(180,187),data))
    monitor.join();assert p.wait()==0 and len(pts)==len(frames) and max(pts)<311
    return list(zip(pts,frames))
def create():
    data=read_frames()
    dst=HERE/'sheets';dst.mkdir(exist_ok=True)
    trials=list(csv.DictReader((PHONE/'development-trials.csv').open(encoding='utf-8-sig')))
    refs={}
    for t in trials:
        i=int(t['trial'])
        assert i<=30
        if not t['phoneNeutral']:continue
        lo=max(0,float(t['phoneNeutral'])-2.4);hi=float(t['phoneEnd'])+1.0
        selected=[(n,pic) for j,(n,pic) in enumerate(data) if j%2==0 and lo<=n<=hi]
        refs[str(i)]=[n for n,pic in selected]
        cols=8
        sheet=Image.new('RGB',(cols*142,math.ceil(len(selected)/cols)*164),'#14191e')
        draw=ImageDraw.Draw(sheet)
        for j,(at,im) in enumerate(selected):
            x,y=j%cols*142,j//cols*164
            sheet.paste(im.resize((140,145)),(x,y));draw.text((x+2,y+146),f'{i}   {at:.2f}s',fill='white')
        sheet.save(dst/f'{i:02}.jpg',quality=83)
    (HERE/'sample-pts.json').write_text(json.dumps(refs,indent=1),encoding='utf-8')
if __name__=='__main__':create()
