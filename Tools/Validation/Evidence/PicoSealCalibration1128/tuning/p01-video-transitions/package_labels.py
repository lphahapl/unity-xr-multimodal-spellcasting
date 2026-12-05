"""Package manually judged P01 development video observations with original clock and trial IDs."""
import csv
import hashlib
import json
from collections import Counter
from pathlib import Path

from make_sheets import HERE, PHONE, REPO
from make_release_detail import COARSE

# Last visually intact / first visibly broken. Bounds can span ambiguous exposures.
# Next two columns form an independently watched post-release window (no extrapolation).
BOUNDARIES = {
    4:(8.0,8.2,8.4,8.8), 5:(16.9,17.1,17.1,17.3), 6:(27.4,27.5,27.5,27.7),
    7:(39.0,39.1,39.1,39.3), 8:(51.2,51.5,51.5,51.7), 9:(67.8,67.9,67.9,68.1),
    10:(79.2,79.3,79.3,79.5), 11:(89.7,90.0,89.9,90.0), 12:(100.7,100.9,100.9,101.1),
    13:(111.3,111.6,111.6,111.8), 14:(119.2,119.4,119.4,119.6),
    15:(136.8,137.1,137.1,137.3), 16:(149.3,149.5,149.5,149.7), 17:(160.4,160.7,160.7,160.8),
    18:(171.2,171.4,171.4,171.6), 19:(181.9,182.3,182.3,182.6),
    20:(192.2,192.4,192.4,192.5), 21:(203.4,203.5,203.6,203.7),
    22:(215.4,215.6,215.6,215.8), 23:(223.1,223.2,223.3,223.4),
    24:(233.7,234.0,234.0,234.1), 25:(248.6,248.9,248.9,249.2),
    26:(261.5,261.7,261.7,262.0), 27:(269.5,269.7,269.8,270.0),
    28:(281.7,281.8,281.8,282.1), 29:(291.5,291.7,291.7,291.9),
    30:(307.9,308.2,308.2,308.5)}
# Only these frames show independent evidence eliminating all five patterns:
# open/uncoupled palms with left thumb extended away, or both hands separated and fingers curling shut.
ALL_ABSENT={4,18,20,21,23,27}
FORM = {
    '律印':('both-visible-form','双手相扣、两根竖指并拢可辨，交扣处内侧手指有遮蔽。'),
    '规印':('both-visible-form','双掌朝外，双手拇指与上端手指围成三角形。'),
    '准印':('both-visible-form','左掌对外、右手指向下贴近左掌根。正面可见相对方向和高度，前后深度未测。'),
    '矩印':('both-visible-form','双手高位合握成一团，分开两拳与此有明显区别。掌内逐指交叉深度不可见。'),
    '衡印':('left-coarse','左手竖起与收回可见。示范要求左手四指伸直，拇指弯向食指根侧；本次正面外拍不足以连续看清该接触位置。'),
    'natural-open':('both-visible-control','两手分开，手掌朝上，手指张开。'),
    'fist':('both-visible-control','两拳分开，各手手指屈起。'),
}
NOTES={
4:'原片首帧双手已张开，起势左删失。',
5:'提示前已开始扣手，初期竖指与余指调整；保持与终末分开清楚。',
6:'抬手初段在图上缘，首个清楚三角形取保守界。',
8:'左手很早放下。随后另一手在腰旁短抬，未见持续左食指指地。',
11:'双拳曾提前出现后又张掌，起势记录紧邻已复核保持窗的再次合拳。',
12:'正式中立前已开始合握。',15:'左手单独抬起后手形多次调整，右手在前方遮盖、撤开。整次掌内构形未知。',
16:'前一个准备动作已预摆矩印，142.00 秒先松手，然后重新合握。起势栏针对再次合握。',
19:'可见左手四长指的整体轮廓与升降，拇指接触食指根的准确位置不清楚。',
22:'双手分开晚于退出提示，也晚于本试次结束。事件仍属于这次已持有的律印；按会话时钟找相应连续手帧，切试次时不可回填。',
25:'右手靠近、移开时左手仍举着；相机中左手下降另行标记。',
27:'张开动作提前终止；272.40–273.60 秒又一次两掌摊开，不能整段续标为已退出张手。',
28:'中间右手翻起形成另一轮廓，之后重新摆准印；不得把第一进入和最终退出之间全当作准印。',
29:'起势先于本试次的中立提示。',
30:'右手反复遮住左掌。能确认右手撤开后左手仍竖起及最终下降，无法确定本次左手首次成形时刻。',
13:'已离开向前摊掌位置，但手指后续离开清楚视域。握/张的准确指节解除点未知。',
}
OVERRIDES={5:(10.0,11.6),6:(20.4,22.0),15:(126.0,126.8),22:(209.6,210.0)}
EXTRAS={
15:[('right-cover-reveal',[134.4,134.8],'右手撤开左掌仍举；不是左手退出。')],
16:[('prior-rehearsal-release',[141.6,142.0],'本试次正式成形之前松开过一次。')],
25:[('right-cover-reveal',[247.2,247.6],'右手离开，左手仍维持到 248.6 秒。')],
27:[('open-reappears',[272.0,272.4],'双掌再次摊开；此前的回收标签到此为止。')],
28:[('midtrial-shape-lost',[276.4,276.8],'右手翻起，两手近三角；不能确证规印。'),
    ('midtrial-shape-reformed',[277.2,277.6],'右手再次向下靠近左掌根。')],
30:[('cover-broken-midtrial',[300.8,301.6],'两手暂分开，随后再次靠拢。'),
    ('right-cover-reveal',[306.0,306.8],'右手撤离后左手仍高举。')]
}

def read_json(path):
    return json.loads(path.read_text(encoding='utf-8-sig'))

def save(path, data):
    path.write_text(json.dumps(data,ensure_ascii=False,indent=2)+'\n',encoding='utf-8')

def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()

def build():
    pts=read_json(HERE/'sample-pts.json')
    release=read_json(HERE/'release-pts.json')
    old=read_json(PHONE/'visual/visual-trials.json')
    fit=read_json(PHONE/'alignment.json')
    def clock(t):
        return ((t-fit['plusSeconds'])/fit['phoneEqualsHeadsetTimes']-fit['headPlusSeconds'])/fit['headSecondsEqualsLogMonotonicTimes']
    def pair(values):
        a,b=values
        return {'phoneSeconds':[a,b],'sessionClockSec':[round(clock(v),6) for v in values]}
    def assert_sampled(t,table,i):
        assert any(abs(v-t)<.002 for v in table[str(i)]),(i,t)
    reviewed=PHONE.parents[1]/'Evaluation/DevelopmentVisualV2/P01-reviewed-shapes.json'
    fine={r['trial']:r['id'] for r in read_json(reviewed)['slices']}
    holds={r['trial']:r for r in old['usableWindows']}
    assert len(holds)==27
    trials=list(csv.DictReader((PHONE/'development-trials.csv').open(encoding='utf-8-sig')))
    assert len(trials)==31 and all(int(r['trial'])<=30 and int(r['round'])<=2 for r in trials)
    source_hash='651f0bc434d8a2f0347a4aa27394ac67eb1ad6dd440df7de1e26f4ebddabeb4f'
    source='Library/SealCalibration1128/ThreeWearers/P01Review/phone/'+old['recording']
    rows=[];slices=[]
    for t in trials:
        i=int(t['trial']); a=int(t['attempt']);g=t['requested'];sid=t['sessionId']
        ids={'wearer':'P01','sessionId':sid,'round':int(t['round']),'trial':i,'attempt':a,'groupId':f'P01/T{i:02}'}
        row=dict(ids,cueTarget=g,terminal=t['terminal'],photography='external-front',phoneCovered=bool(t['phoneNeutral']))
        if not row['phoneCovered']:
            row.update(formCertainty='unknown',leftVisibility='无同期手机录像',rightVisibility='无同期手机录像',
                       observedEntry=None,observedRelease=None,staticHoldRef=None,postReleaseWindowId=None,
                       evidence=[],notes='无同期外拍，包括暂停作废的尝试；无正负标签。')
            rows.append(row); continue
        l0,l1,x0,x1=BOUNDARIES[i]
        if i==11: x0,x1=90.0,90.1
        assert l0<l1<=x0<x1
        entry=OVERRIDES.get(i,COARSE[i][:2])
        for v in entry:
            if v is not None:assert_sampled(v,pts,i)
        for v in [l0,l1,x0,x1]:assert_sampled(v,release,i)
        for _,time,_ in EXTRAS.get(i,[]):
            for v in time:assert_sampled(v,pts,i)
        form,obs=FORM[g]
        evidence=[f'sheets/{i:02}.jpg',f'release-detail/{i:02}.jpg']
        fine_loss=i in ALL_ABSENT
        row.update(formCertainty=form,observation=obs,notes=NOTES.get(i,''),sampleRateHz={'attempt':2.5,'finalRelease':10},
            leftVisibility=('间歇有右掌相遮，揭开后左手轮廓可见，掌内接触不清。' if i in (15,25,30) else
                ('左手外形可见，拇指接触位置不清。' if g=='衡印' else '起势与保持可辨；退出时按证据帧判。')),
            rightVisibility=('右手遮盖与离开可见。' if i in (15,25,30) else
                ('多在身侧，能确认手臂位置，低处手指可能出框。' if g=='衡印' else '起势与保持可辨；退出时按证据帧判。')),
            observationScope=('左手举起的粗轮廓' if g=='衡印' else ('正面摊掌的呈示动作' if i==13 else '两手可见构形')),
            observedEntry=pair(entry) if entry[0] is not None else None,
            entryStatus=('bracketed' if entry[0] is not None else ('left-censored' if i==4 else 'occlusion-and-repositioning')),
            observedRelease=pair((l0,l1)),releaseStatus='coarse-visible-exit' if g=='衡印' or i==13 else 'visible-exit',
            additionalTransitions=[dict(event=name,**pair(bounds),note=note) for name,bounds,note in EXTRAS.get(i,[])],
            staticHoldRef={'path':'Library/SealCalibration1128/ThreeWearers/P01Review/phone/visual/visual-trials.json',
                'trial':i,'attempt':a,'phoneSeconds':holds[i]['phoneSeconds'],'fineIndexId':fine.get(i),
                'semantics':'projection-overlap-only' if i in (15,30) else ('left-rough-form-only' if g=='衡印' else 'prior-human-hold')},
            postReleaseWindowId=f'P01-release-T{i:02}-A{a}',evidence=evidence,
            cueExitPhoneSeconds=float(t['phoneExit']),cueEndPhoneSeconds=float(t['phoneEnd']),
            releaseBracketMinusExitCueSeconds=[round(v-float(t['phoneExit']),3) for v in (l0,l1)],
            releaseAfterTrialComplete=l1>float(t['phoneEnd']),expectedSealWithinBoundary=None)
        timing=pair((x0,x1))
        reportedTarget=g if g not in ('natural-open','fist') else None
        slices.append(dict(ids,id=row['postReleaseWindowId'],session=sid,phase='ObservedAfterRelease',cueTarget=g,
            **timing,phonePtsSeconds=timing['phoneSeconds'],sessionStartSeconds=timing['sessionClockSec'][0],
            sessionEndSeconds=timing['sessionClockSec'][1],
            observedAction=('两手分开且掌内条件明确排除五印' if fine_loss else
                            ('所举左手实际收回，仅确认单手粗形解除' if g=='衡印' else
                             ('两手脱离上一个成印构形' if reportedTarget else '上一双手对照动作结束'))),
            expectedSeal='NO_SEAL' if fine_loss else None,absentTarget=reportedTarget,absentControl=g if not reportedTarget else None,
            evidenceLevel='confirmed' if fine_loss else 'coarse',useForFineLoss=fine_loss,
            scope='all-five-absent' if fine_loss else 'target-only',sampleRateHz=10,
            sampledPhoneSeconds=[v for v in release[str(i)] if x0-.002<=v<=x1+.002],
            evidence=[str((HERE/evidence[1]).relative_to(REPO)).replace('\\','/')],source='external-phone-transition-review',
            sourceSha256=source_hash,afterCueEnd=bool(x0>float(t['phoneEnd']))))
        rows.append(row)
    assert len(rows)==31 and len(slices)==27
    for s in slices:
        assert len(s['sampledPhoneSeconds'])>=2
        h=holds[s['trial']]['phoneSeconds']
        assert s['phoneSeconds'][0]>h[1]
    ordered=sorted((s['sessionStartSeconds'],s['sessionEndSeconds']) for s in slices)
    assert all(last[1]<nxt[0] for last,nxt in zip(ordered,ordered[1:]))
    common={'scope':'P01 development, physical trial 1..30 plus retry; smartphone front camera; no candidate outputs',
            'source':source,'sourceSha256':source_hash}
    save(HERE/'attempts.json',dict(schema='P01-physical-trial-transitions/1',**common,attempts=rows))
    save(HERE/'windows.json',dict(schema='PICO-DevelopmentVisualV2/1',**common,slices=slices))
    keys=['round','trial','attempt','cueTarget','formCertainty','entryPhone','exitPhone','exitSession','releasedWindow','fineAbsent','cueDelta','notes']
    with (HERE/'review-table.csv').open('w',encoding='utf-8-sig',newline='') as f:
        writer=csv.writer(f);writer.writerow(keys)
        for r in rows:
            if not r['phoneCovered']:
                writer.writerow([r[key] for key in keys[:5]]+['']*6+[r['notes']]);continue
            edge=r['observedEntry'];release=r['observedRelease'];s=next(s for s in slices if s['id']==r['postReleaseWindowId'])
            writer.writerow([r[key] for key in keys[:5]]+[edge['phoneSeconds'] if edge else r['entryStatus'],release['phoneSeconds'],
                release['sessionClockSec'],s['phoneSeconds'],s['useForFineLoss'],r['releaseBracketMinusExitCueSeconds'],r['notes']])
    save(HERE/'verification.json',{
        'attempts':len(rows),'covered':len(slices),'noVideo':sum(not r['phoneCovered'] for r in rows),
        'strictNoSeal':len(ALL_ABSENT),'strictNoSealTrials':sorted(ALL_ABSENT),'postReleaseTargetOnly':len(slices)-len(ALL_ABSENT),
        'bracketedEntries':sum(bool(r.get('observedEntry')) for r in rows),'bracketedReleases':len(slices),
        'windowIdsUnique':len(set(s['id'] for s in slices))==len(slices),'eachPostWindowStrictlyAfterOriginalHold':True,
        'allBoundariesPresentInDecodedPTS':True,'highestReviewedPhonePts':max(max(v) for v in pts.values()),
        'newWindowsDisjoint':True,'priorFineRefsPresent':len(fine),
        'clockFormula':'head=(phone-plusSeconds)/phoneEqualsHeadsetTimes; session=(head-headPlusSeconds)/headSecondsEqualsLogMonotonicTimes',
        'sha256':{fn:sha(HERE/fn) for fn in ('attempts.json','windows.json','review-table.csv','sample-pts.json','release-pts.json')}})
    print(json.dumps(read_json(HERE/'verification.json'),indent=1))
if __name__=='__main__':
    build()

