"""Verify the development experiment and record provenance. This is not a QA submission."""
from collections import Counter
from diagnose import verify, LOCK, RESULT, SRC, DEST, read, save, sha, freeze
from datetime import datetime

def run():
    verify()
    d=read(RESULT/"diagnosis.json")
    c=read(RESULT/"comparison.json")
    a=read(RESULT/"attempts.json");cases=read(RESULT/"release-cases.json")
    assert len(d)==10 and sum(x["postCount"] for x in d)==85
    for key in ("rawHeadTopIsOld","causalTopIsOld","candidatePassOld","activeOld","completeRawHands"):
        assert all(x[key]==x["postCount"] for x in d)
    assert c["release"]["contact-exit"]["rescued"]==0 and not c["eligibleForSeparateSubmission"]
    assert len(a["frozen"])==63 and len({r["id"] for r in a["frozen"]})==63
    assert sum(r["forced"] for r in a["contact-exit"])==22
    refs={r["physicalAttempt"]:r for r in read(DEST/"release-review.json")["edges"]}
    by_id={r["id"]:r for r in a["contact-exit"]}
    half=[]
    for v in cases:
        x=v["methods"]["frozen"]
        if not v["priorFine"] or x.get("observablePostMs",0)<149.95:continue
        ref=refs[v["id"]]
        first=(ref["releaseBracket"][1]-ref["attemptClock"][0])*1000
        after=[t-first for t in by_id[v["id"]]["forcedAt"] if t>=first]
        if after:half.append(round(min(after),3))
    assert len(half)==7 and 432<min(half)<434 and 502<max(half)<504
    files=[SRC/k for k in ("diagnose.py","gate.py","evaluate_gate.py","protocol.json","HANDOFF.md","receipt.py")]
    files += [RESULT/k for k in ("diagnosis.json","attempts.json","release-cases.json","comparison.json")]
    save("evidence-receipt.json",dict(experiment="contact-specific release, development only",
            parentSubmissionSha256=LOCK,visualManifestSha256=sha(DEST/"visual-manifest.json"),
            splitSha256=sha(DEST/"splits.json"),newQASubmission=False,
            laterContactExitAfterFirstVisibleReleaseMs=half,
            hashes={p.relative_to(freeze.REPO).as_posix():sha(p) for p in files}))
    print("Verified original 63 streams and 85 reviewed raw frames. Evidence receipt",sha(RESULT/"evidence-receipt.json"))

if __name__=="__main__":
    run()

