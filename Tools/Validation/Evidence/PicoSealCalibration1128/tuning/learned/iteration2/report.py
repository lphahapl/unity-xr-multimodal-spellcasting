"""Render development findings from the sealed-label run including same-window denominators."""
import json
from collections import Counter
import numpy as np
from experiment import DEST,OUT,CLASSES,sha
from visual import slices


def get(name):return json.loads((DEST/name).read_bytes())


def pct(a,b):return f"{100*a/b:.1f}%" if b else "NA"


def pos_metrics(data):
    m=np.asarray(data["confusion"])
    tp=int(m[1:6,1:6].trace());n=int(m[1:6].sum());calls=int(m[:,1:6].sum())
    return f"{tp}/{calls}" if calls else "NA (0)",f"{tp}/{n}" if n else "NA (0)"


def generate():
    results=get("same-window.json");study=get("seed-study.json");choice=get("capacity-decision.json")
    kind=choice["finalKind"];policy=get("qa-model.json")["policy"];exp=get("export.json");case=get("cases.json")
    fit=get("verified-fit-split.json");test=get("pipeline-audit.json");cli=get("intake-smoke.json");logs=get("training-log.json")+get("capacity-log.json")
    spread=get("seed-attempts.json");raw=slices(DEST);typ=Counter((x["wearer"],x["evidenceLevel"]) for x in raw)
    lines=[]
    def note(s=""):lines.append(s)
    note("# 两人开发复验 · 第二轮五印学习候选")
    note()
    note(f"唯一提交模型为 {kind}，seed 1128，最终用 P01/P02 前两轮重拟合。训练清单的 SHA-256 为 `{sha(DEST/'splits.json')}`，人审快照为 `{sha(DEST/'visual-manifest.json')}`。由独立 QA 持有已解盲固定回归与新题。开发结果本身有设计复用，不能代替新佩戴者验证。")
    note()
    note("## 同窗结果")
    note()
    note("每人每印 4 个普通已提示逻辑项，共 40 个。严格首成要求首次已提示尝试在形成窗内第一个新进入即为目标且无提示前进入。完整保持为 Hold+0.30 至 +2.10 秒开始即成立且全窗可观测并持续持有。自然动作窗另算进入及提示时已持有；准备、退出也在全物理尝试统计内。遮挡预起形项另存逐尝试文件。")
    note()
    note("| 路线 | 严格首成 /40 | 完整保持 /40 | 错印进入 | 目标再入 | 张拳提示有错印 /16，含带入 | 全段有进入 /17 | 核实正窗曾持有 / 全窗持有 / 窗数 |")
    note("|---|---:|---:|---:|---:|---:|---:|---|")
    table=[("冻结 v1 学习","v1"),("逐帧紧凑 MLP","compact"),("因果 MLP","causal"),("因果线性头（内层选门）","causal-linear"),("内层选型流程","nested")]
    for title,k in table:
        s=results[k]["all"];h=s["humanPositiveWindows"]
        note(f"| {title} | {s['strict']} | {s['fullHold']} | {s['wrongEvents']} | {s['repeats']} | {s['negativeFirstWindowActiveOrEntry']} | {s['negativeFullAttemptWithEntry']} | {h['any']} / {h['full']} / {h['n']} |")
    for title,k in (("v1 优化规则","rules"),("固定几何类中心","prototype"),("三种子均分","seed-average")):
        rr=[study[k+"-"+w] for w in ("P01","P02")]
        nums=[sum(s[a] for s in rr) for a in ("strict","fullHold","wrongEvents","repeats","negativeFirstWindowActiveOrEntry","negativeFullAttemptWithEntry")]
        hh=[sum(s["humanPositiveWindows"][a] for s in rr) for a in ("any","full","n")]
        note("| "+title+" | "+" | ".join(map(str,nums))+" | "+" / ".join(map(str,hh))+" |")
    note()
    note("优化规则取原规则锁覆盖的两份开发输出，只用其活动边沿。它曾用两人开发资料选参数，作为同窗固定对照。空活动态无法证明规则已明确判为无印。学习路线的真实正窗覆盖和提示代理准确率分开计算。")
    note()
    note("## 三种随机初始化")
    note()
    note("下表均为固定折内策略的最终模型类型。精度和召回按五种具体印微汇总，以正确帧/预测正帧、正确帧/真实正帧给出。零分母写 NA。帧是同一物理尝试上的重复观测。")
    note()
    note("| 外留人 | seed | 实形 P / R（分子分母） | 弱标 P / R | 严格首成 /20 | 完整保持 /20 | 正例窗错入 / 再入 | 提示负例有错 /8 | 实形无印错入 / 共同可观测秒 |")
    note("|---|---:|---|---|---:|---:|---|---:|---|")
    for who in ("P01","P02"):
        for seed in (1128,2411,7301):
            s=study[f"{kind}-{who}-{seed}"];n=s["verifiedNatural"]
            p,r=pos_metrics(s["verified"]);wp,wr=pos_metrics(s["weak"])
            note(f"| {who} | {seed} | {p} · {r} | {wp} · {wr} | {s['strict']} | {s['fullHold']} | {s['wrongEvents']} / {s['repeats']} | {s['negativeFirstWindowActiveOrEntry']} | {n.get('entries',0)} / {n.get('observableSeconds',0):.3f} |")
    vote={}
    for v in spread:
        if v["run"] in [f"{kind}-{who}-{seed}" for who in ("P01","P02") for seed in (1128,2411,7301)]:
            vote.setdefault(v["id"],[]).append(v["strict"])
    note()
    note(f"在全部 63 次物理尝试中，有 {sum(len(set(z))>1 for z in vote.values())} 次的严格成印布尔值随初始化改变。逐尝试错误事件、混淆和真实无印秒数在 seed-attempts.json；逐人逐印精度、召回、真实/预测分母、七列含弃判的混淆在 seed-person-class.csv。规则的全空活动帧保留为未细分。")
    note()
    note("## 监督覆盖与训练自检")
    note()
    for who,d in test["supervision"].items():
        counts=d["classCounts"]
        fine=sum(v["confirmed"]["frames"] for v in counts.values());weak=sum(v["weak"]["frames"] for v in counts.values())
        supervised=cli["adjacencyAndGeometry"][who];v=study[f"{kind}-{who}-1128"]
        train=v["inSample"]
        note(f"- {who} 共 {d['nFrames']} 帧。精标 {fine}，弱标 {weak}，未知 {d['unknown']}（{pct(d['unknown'],d['nFrames'])}）。{typ[who,'confirmed']} 条 confirmed、{typ[who,'coarse']} 条 coarse、{typ[who,'unknown']} 条 unknown 记录。相邻完整监督对 {supervised['adjacentSupervisedPairs']}，两手版本和时间均重复的对数 {supervised['sameBothObservations']}。采样间隔中位 {d['medianFrameIntervalMs']:.2f} ms。训练侧为另一人，弱标入样与外留帧命中率分别为 {pct(train['weak']['correct'],train['weak']['frames'])}、{pct(v['weak']['correct'],v['weak']['frames'])}。")
    note()
    note(f"开发双向分割匹配 QA 全部原件摘要。实际参与梯度的 ID 数分别为 "+", ".join(f"{v['id']} {len(v['fitIds'])} 个" for v in fit['outer'])+f"，最终 {len(fit['finalFitIds'])}/63 个。其余仅用于回放或没有有效训练行。每次重做、全部相邻帧与派生切片均随逻辑项移动。按人外留隔离了物理 session；内层保留整轮，同人同一长会话的不同轮可能共享会话条件。")
    note()
    note(f"小样本自检每个已核实的尝试/类别取一帧，无提示弱标，24 单元网络拟合 {test['tinyFit']['correct']}/{test['tinyFit']['n']}。这是训练管线自检。刚性旋转、平移和 1.15 倍缩放后几何最大偏差 {test['geometry']['rigidAndScaleMaxAbs']:.3g}；交换左右手后几何发生变化；右手缺失仅屏蔽右手与双手部分。各类实际训练帧和独立试次数在 pipeline-audit.json。")
    note()
    note("真实无印窗同时计新进入与窗开始即已持错印的占时。")
    for who in ("P01","P02"):
        neg=study[f"{kind}-{who}-1128"]["verifiedNatural"]
        note(f"- {who}，{neg['observableSeconds']:.3f} 秒，窗内新进入 {neg['entries']} 次，{neg['nWithFalseState']}/{neg['n']} 窗有误占，误占 {neg['wrongSeconds']:.3f} 秒。")
    note()
    note("## 主候选逐人实形与提示代理")
    note()
    note("| 外留人和来源 | 六类命中 / 标签帧 | 弃判或尚未成印 | 律、规、衡、矩、准的精度 / 召回（%） |")
    note("|---|---|---:|---|")
    for who in ("P01","P02"):
        for level,tag in (("verified","人工"),("weak","提示")):
            m=np.array(results[kind]["byPerson"][who][level]["confusion"])
            pairs=[pct(m[k,k],m[:,k].sum())+" / "+pct(m[k,k],m[k].sum()) for k in range(1,6)]
            note(f"| {who} {tag} | {m[:,:6].trace()} / {m.sum()} | {m[:,-1].sum()} | "+"，".join(pairs)+" |")
    note()
    note("P02 的唯一精确正窗是衡印，提交结构外留时漏过该窗，旧规则和旧学习基线均持续识别。准没有任何完整真人正窗，四个 P01 正面相机片段只支持局部形状。准的提示指标是弱标签代理。")
    note()
    note("## 两个可复放的失败")
    note()
    for c in case:
        a=c["parts"]["v1"];b=c["parts"][kind];lo,hi=c["relativeSeconds"]
        note(f"- {c['review']}，{c['id']}，R{c['round']}。外拍核实{c['expected']}，尝试内 [{lo:.6f}, {hi:.6f}) 秒，零起算行 {c['firstLastZeroBasedFrame']} 共 {c['n']} 帧。v1 目标概率最小/中位/最大 {a['targetP']}，赢家 {a['top1']}，赢家距离比 {a['top1Ratio']}，门为 1.25，活动状态为空。V2 目标概率 {b['targetP']}，活动状态 {b['active']}，原因 {b['reason']}。")
    note()
    note("两窗均有实际双手几何。D005 应使同时有支持、足够置信度与足够连续证据的规印在人工窗内成立；D052 要求赢家确为律印且持续。放宽支持域不能修复 D052 的 v1 类别错排。下一轮还需守住核实无印、带入、错印先发、再入和实际松手端点。若只改善这两例而上述代价增加，保留为开发反例，另取新佩戴者确认。逐帧六类分数、源时钟、窗号和活动印在 case-frames.csv。")
    note()
    note("## 保持与退出")
    note()
    for k in ("v1",kind):
        s=results[k]["all"]
        note(f"- {k} 普通首试退出提示时目标仍活动 {s['exitActive']}/40 次，之后观测到连续 150 ms 已解除 {s['release150Observed']} 次。可观测子集从 Exit 提示到该段开头的中位时延 {s['cueReleaseDelayMedianMs']} ms。完整保持 {s['fullHold']}/40，至少 150 ms 的观测掉印 {s['losses150']} 次。")
    note()
    rel=get("release-review.json")
    note("外拍以 10 Hz 复核退出。20 个有目标印缺失证据的 P01 窗中，10 个在同一尝试内既有全形精标，又能在动作结束前看到解除后的关节。其余包含未能认证原姿态或退出后已无关节的尝试。P02 的真实松开边界仍未知。")
    note()
    note("| 路线 | 真实已松开后仍持原印 ≥150 ms / 有足够可观测时间 | 解除后窗中曾持原印 / 可评窗 |")
    note("|---|---:|---:|")
    for k in ("v1","rules","compact","causal",kind,"nested"):
        x=rel["byMethod"][k]
        note(f"| {k} | {x['carry150']}/{x['evaluable150']} | {x['anyPostTarget']}/{x['verifiedFormAndObservedRelease']} |")
    note()
    for trial in (6,29):
        a=next(y for y in rel["edges"] if y["trial"]==trial)
        x=a["methods"][kind];frames=a["candidatePostFrames"]
        t0=a["attemptClock"][0]; lo,hi=[v-t0 for v in a["releaseBracket"]]
        ps=[z["targetScore"] for z in frames]
        note(f"- {a['physicalAttempt']}，R{a['round']}。摄像证实先摆出{a['target']}，松开的物理动作落在尝试内 [{lo:.3f}, {hi:.3f}] 秒。随后外拍采样时刻 {a['postPhoneSamples']} 秒，该印已解除。期间骨骼行 {frames[0]['index']}–{frames[-1]['index']}（零起算）全部仍活动为{a['target']}，目标分数 {min(ps):.3f}–{max(ps):.3f}，可证错误持有 {x['carryTargetMs']:.1f} ms，软件下一次退出在尝试内 {x['softwareNextExitAttemptMs']/1000:.3f} 秒。缺少连续真人证据的后续时间未计入错误持续时长。")
    note()
    note("这两次释放窗的分数均超过保持门 0.49。单纯缩短 100 ms 退出等待不能解决仍有足够目标支持的帧。下一轮优先采集另一人的同步多视角成形→主动松开，保留最后正确帧、首个可证非目标帧，以及自然张手、握拳、手仍靠近或单手先离开。先单独检验两例实际释放后 150 ms 内能否退印，再核对 D005、D052 两个完整保持窗、P02 衡印、人审无印的误占秒数及目标再入数。")
    note()
    note("## 哪些改动起了作用")
    note()
    refit=get("same-label-v1-refit.json")
    note("保留 v1 结构与固定判门，在同一最终标签上重新拟合。两人外留的严格首成为 "+ "、".join(str(refit[w]["summary"]["strict"])+"/20" for w in ("P01","P02"))+"。该对照把标签变化和模型结构变化分开。")
    note()
    note("逐帧紧凑模型与因果模型使用同一组 53 维几何、相同 24 单元头和折内归一化。因果版本仅在同一观测推进时以 65 ms 时间常数平滑，缺测、倒序或断档时丢弃旧值。线性对照仅去掉非线性隐藏层。tight-support 只改支持域半径，long-exit 只改退出滞回。三种子均分和固定几何类中心用于检查方差与容量影响。")
    for who in ("P01","P02"):
        tags=("causal-"+who+"-1128","linear-"+who,"tight-support-"+who,"long-exit-"+who,"prototype-"+who,"seed-average-"+who)
        note("- "+who+" 严格首成/完整保持/动作窗错印进入，依次为 "+"，".join(f"{tag} {study[tag]['strict']}/{study[tag]['fullHold']}/{study[tag]['wrongEvents']}" for tag in tags)+"。")
    note()
    note("原型方法在已知特征空间计算训练折类中心的距离。本实验没有训练论文中的跨任务度量嵌入。它提供了低容量、可复跑的替代试验。拒识评估同时看错误和覆盖。DD-Net 的轻量骨骼时序思想可参考，但其 SHREC 任务和本项目双手静态印不同，当前人审正类覆盖不足以检验更大骨干。研究来源为 [Snell 等人的少样本原型网络](https://papers.nips.cc/paper_files/paper/2017/hash/cb8da6767461f2812ae4290eac7cbc42-Abstract.html)、[Geifman 与 El-Yaniv 的选择性分类](https://papers.nips.cc/paper_files/paper/2017/hash/4a8423d5e91fda00bb7e46540e2b0cf1-Abstract.html)、[Yang 等人的 DD-Net](https://arxiv.org/abs/1907.09658)。")
    note()
    note("## 唯一交付与复现")
    note()
    note(f"最终结构 {kind}、策略 {policy} 由训练侧整轮交叉验证选择。各外留内层选择为 {choice['outerChoices']}。三种随机初始化只检查波动，交付保留先定的 seed 1128。首个人审版本与更新版本均归档，未使用固定回归。模型有 {exp['parameters']} 个学习参数；ONNX 为 {exp['netBytes']} 字节，输入为 53 维已按指定因果流程处理的几何与 53 维有效掩码。几何提取及成印/解除逻辑在 Python CLI 内。")
    note()
    note(f"主训练最终重拟合耗时 {logs[-1]['seconds']:.3f} 秒。内层、外层及最终训练合计 {sum(v['seconds'] for v in logs):.2f} 秒，仅模型 fit，逐 epoch 采样训练损失在 training-log.json。导出核对 {exp['n']} 个开发帧，{exp['rawCliKernelFrames']} 个另从原件经过流式入口，最大分数差 {exp['maximumScoreDifference']:.3g}、决定差异 {exp['stateDifferences']}。桌面 NumPy 单帧 P50 {exp['desktopPrewarmedPythonB1']['p50Ms']:.3f} ms、P95 {exp['desktopPrewarmedPythonB1']['p95Ms']:.3f} ms。V2 尚未测头显，v1 的 C# 时延不适用于这条路线。")
    note()
    note("运行及提交说明见代码目录 HANDOFF.md。已核实实际标签窗、非目标印、提前形成、缺手、未知及自然状态分列。七维混淆列顺序为无印、律、规、衡、矩、准、弃判/尚未成立；绳印没有训练正类，保留未知风险。玩法施术未接同一技能状态机。")
    (DEST/"development-report.md").write_text("\n".join(lines)+"\n",encoding="utf8")
if __name__=="__main__":
    from experiment import require_unfrozen
    require_unfrozen()
    generate()
