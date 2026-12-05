from pathlib import Path
import json,hashlib,subprocess
from concurrent.futures import ThreadPoolExecutor
r=Path.cwd();p=r/'.utmp/SealAB/P';e=r/'Tools/Validation/Evidence/PicoRuleAB1129'
def sha(f):
 with f.open('rb') as stream:return hashlib.file_digest(stream,'sha256').hexdigest()
def files(base):
 return {f.relative_to(base).as_posix() for d in ['Assets','Packages','ProjectSettings'] for f in (base/d).rglob('*') if f.is_file()}
formal=files(r);candidate=files(p)
def line(n):
 a=sha(r/n) if n in formal else None
 b=sha(p/n) if n in candidate else None
 return(n,a,b)
with ThreadPoolExecutor(max_workers=3) as pool: entries=list(pool.map(line,sorted(formal|candidate),chunksize=100))
d=hashlib.sha256()
for n,a,b in entries:
 if a:d.update((n+' '+a+'\n').encode())
out={'formalGitHead':subprocess.check_output(['git','rev-parse','HEAD'],text=True).strip(),'formalFiles':len(formal),'formalTreeHash':d.hexdigest(),'fetchedGameProject':'D:/UnityProjects/NarutoVR-PICO', 'changedFiles':{n:{'formal':a,'testAB':b} for n,a,b in entries if a!=b}}
(e/'game-inputs.json').write_text(json.dumps(out,indent=2,ensure_ascii=False),encoding='utf8')
print(out['formalGitHead'],len(formal),len(out['changedFiles']))
