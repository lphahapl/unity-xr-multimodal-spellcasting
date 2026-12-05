"""Generate only mathematical example positions. Writes an anonymous attempt to stdout."""
import argparse
import json


def frame(i,mode="normal"):
    t=i/50
    def hand(side):
        valid=mode!="missing" and not (mode=="left-only" and side==1)
        sign=1 if side==0 else -1
        pos=[(0,.035,0),(0,0,0)]
        for f in range(5):
            count=4 if f==0 else 5
            for b in range(count):
                pos.append(((f-2)*.019+(0 if f else -.012*b),.028+b*.017,
                            .002*(f+b)))
        joints=[{"position":dict(x=side*.16+sign*x,y=y,z=z)} for x,y,z in pos]
        return dict(connected=valid,tracked=valid,fresh=valid,version=i+1,observedAt=t,
                    joints=joints,jointValid=[valid]*26)
    return dict(time=t,left=hand(0),right=hand(1))


if __name__=="__main__":
    p=argparse.ArgumentParser()
    p.add_argument("mode",choices=("normal","missing","left-only","empty"))
    mode=p.parse_args().mode
    for i in range(0 if mode=="empty" else 20):
        print(json.dumps(frame(i,mode),separators=(",",":")))
