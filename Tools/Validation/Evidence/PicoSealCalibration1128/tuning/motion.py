"""Movement of the reported hand. Wrist-relative fingertip translation divided by trial median palm width."""
import math
import numpy as np
TIPS=(5,10,15,20,25)
def desc(x):
    return None if not len(x) else {k:round(float(np.percentile(x,p)),5) for k,p in [('p50',50),('p95',95),('max',100)]}
def fresh(h,t):
    return h['connected'] and h['tracked'] and h['fresh'] and h['jointValid'][1] and 0<=t-h['observedAt']<=.12
def point(h,i,kind='position'):
    return np.array([h['joints'][i][kind][k] for k in ('xyz' if kind=='position' else 'xyzw')],dtype=float)
def invrotate(q,v):
    u=-q[:3];return v+2*np.cross(u,np.cross(u,v)+q[3]*v)
def measure(rows, reference_width_m=None):
    sides={}; cache={}
    for k in ('left','right'):
        widths=[np.linalg.norm(point(f[k],22)-point(f[k],7)) for f in rows if fresh(f[k],f['time']) and all(f[k]['jointValid'][j] for j in (7,22))]
        width=(reference_width_m or {}).get(k) or (float(np.median(widths)) if widths else None)
        local_by_tip=[[] for j in TIPS]
        times=[]; ds=[]; rates=[]; wr=[]; rot=[]; bybin={}; gaps=[]; lost=0; duplicates=0; seen=set(); before=None; good={};valids=[];last_version=None;last_stamp=-math.inf
        for f in rows:
            h=f[k];t=f['time']
            valids.append(sum(h['jointValid']) if fresh(h,t) else 0)
            if not fresh(h,t):lost+=1;before=None;continue
            epoch=h['version'],h['observedAt']
            if epoch in seen or h["version"]==last_version or h["observedAt"]<=last_stamp:duplicates+=1;continue
            last_version,last_stamp=epoch
            seen.add(epoch)
            q=point(h,1,'rotation');q/=np.linalg.norm(q);wrist=point(h,1)
            loc=np.array([invrotate(q,point(h,j)-wrist) for j in TIPS])
            ok=np.array([h['jointValid'][j] for j in TIPS])
            if width and width>.015:
                for j,is_valid in enumerate(ok):
                    if is_valid:local_by_tip[j].append(loc[j]/width)
            if before is not None:
                ptime,pw,pq,pl,po=before;dt=h['observedAt']-ptime
                if dt>0:times.append(dt*1000)
                if 0<dt<=.12 and width and width>.015 and sum(ok&po)>=3:
                    d=float(np.median(np.linalg.norm(loc[ok&po]-pl[ok&po],axis=1)))/width
                    speed=float(np.linalg.norm(wrist-pw))/dt;angular=math.degrees(2*math.acos(np.clip(abs(np.dot(q,pq)),0,1)))/dt
                    ds.append(d);rates.append(d/dt);wr.append(speed);rot.append(angular)
                    group='upTo20ms' if dt<=.0200001 else '20to40ms' if dt<=.0400001 else '40to120ms'
                    bucket=bybin.setdefault(group,[[],[]]);bucket[0].append(d);bucket[1].append(d/dt)
                    good[t]=d/dt<=.50 and speed<=.25
                elif dt>.12:gaps.append(dt)
            before=h['observedAt'],wrist,q,loc,ok
        sides[k]=dict(freshUnique=len(seen),repeated=duplicates,noFreshRows=lost,medianPalmWidthCm=None if width is None else round(width*100,3),
            perTipDeviationFromMedianPalmWidths={str(j):desc(np.linalg.norm(x-np.median(x,axis=0),axis=1)) for j,x in zip(TIPS,local_by_tip) if len(x)},comparedPairs=len(ds),dtMs=desc(times),localTipStepPalmWidths=desc(ds),localTipPalmWidthsPerSecond=desc(rates),
            wristMetersPerSecond=desc(wr),wristDegreesPerSecond=desc(rot),gapsOver120ms=len(gaps),validJointCount=desc(valids),
            validJointFraction=(sum(valids)/(26*len(valids))) if valids else None,
            byInterval={g:{'pairs':len(v[0]),'tipStepPalmWidths':desc(v[0]),'palmWidthsPerSec':desc(v[1])} for g,v in bybin.items()})
        cache[k]=good
    skews=[]; prevEpoch=None;unique=0;lastPair=None;start=None;longest=0.;quietStart=None;quietLongest=0.;skipped=0;quietWindows=[]
    for f in rows:
        t=f['time'];l=f['left'];r=f['right'];skew=abs(l['observedAt']-r['observedAt'])
        if fresh(l,t) and fresh(r,t):skews.append(skew*1000)
        if not(fresh(l,t) and fresh(r,t) and skew<=.06):
            if quietStart is not None:quietWindows.append([quietStart,lastPair])
            start=quietStart=lastPair=None;prevEpoch=None;continue
        epochs=(l['version'],l['observedAt'],r['version'],r['observedAt'])
        if prevEpoch and (epochs[0]==prevEpoch[0] or epochs[1]<=prevEpoch[1] or epochs[2]==prevEpoch[2] or epochs[3]<=prevEpoch[3]):
            skipped+=1;continue
        prevEpoch=epochs;unique+=1;gap=None if lastPair is None else t-lastPair
        if gap is None or gap>.12:
            if quietStart is not None:quietWindows.append([quietStart,lastPair])
            start=t;quietStart=None
        longest=max(longest,t-start)
        if cache['left'].get(t) and cache['right'].get(t) and gap is not None and gap<=.12:
            if quietStart is None:quietStart=lastPair
            quietLongest=max(quietLongest,t-quietStart)
        else:
            if quietStart is not None:quietWindows.append([quietStart,lastPair])
            quietStart=None
        lastPair=t
    if quietStart is not None:quietWindows.append([quietStart,lastPair])
    return dict(quietWindows=quietWindows,frames=len(rows),sides=sides,jointlyFreshDistinct=unique,oneOrBothEpochRepeat=skipped,skewMs=desc(skews),
                longestCurrentPairSec=round(longest,4),longestLowMotionPairSec=round(quietLongest,4))
