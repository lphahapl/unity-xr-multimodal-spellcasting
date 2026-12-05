"""A single causal, contact-specific exit condition on the unchanged anonymous skeleton."""
import math
import numpy as np
from runtime import Tracker, CLASSES, TTL, SKEW

CONTACT = {CLASSES.index(k) for k in ("律印","规印","矩印")}

def joint_gap(positions, observations):
    if not all(o[0] for o in observations) or abs(observations[0][2]-observations[1][2]) > SKEW:
        return None
    if not np.isfinite(positions).all():
        return None
    widths=np.linalg.norm(positions[:,7]-positions[:,22],axis=1)
    if not np.all((widths>.015)&(widths<.18)):
        return None
    gaps=positions[0,:,None]-positions[1,None,:]
    return float(np.sqrt(np.min(np.sum(gaps*gaps,axis=2)))/widths.mean())

class ContactExit(Tracker):
    """Keep normal entry. Two new synchronized pairs must certify loss/restoration."""
    def __init__(self,policy):
        super().__init__(policy)
        self.latched=set()
        self.last_pair=None
        self.far_count=self.near_count=0
        self.forced_count=0
        self.restorations=0

    def evidence(self,gap,obs):
        stamps=tuple(v[2] for v in obs)
        if gap is None or not math.isfinite(gap):
            self.far_count=self.near_count=0
            self.last_pair=None
            return
        if self.last_pair is not None:
            if min(a-b for a,b in zip(stamps,self.last_pair))<=0:
                return
            if max(a-b for a,b in zip(stamps,self.last_pair))>TTL:
                self.far_count=self.near_count=0
        self.last_pair=stamps
        self.far_count=self.far_count+1 if gap>=1.0 else 0
        self.near_count=self.near_count+1 if gap<=.5 else 0

    def step(self,t,obs,present,prob,distance,gap):
        self.evidence(gap,obs)
        if self.near_count>=2 and self.latched:
            self.latched.clear()
            self.restorations+=1
        forced=self.active in CONTACT and self.far_count>=2 and gap is not None
        if forced:
            self.latched.add(self.active)
            self.active=self.pending=0
            self.loss=self.began=None
            self.used=[-math.inf,-math.inf]
            self.forced_count+=1
        effective=distance.copy() if self.latched else distance
        for cls in self.latched:
            effective[cls]=np.inf
        result=super().update(t,obs,present,prob,effective)
        if forced:
            result["events"].insert(0,dict(key="",milliseconds=round(t*1000,1)))
        return result

