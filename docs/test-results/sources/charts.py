import json, matplotlib; matplotlib.use("Agg")
import matplotlib.pyplot as plt
plt.rcParams.update({"font.family":"Liberation Serif","font.size":12,"axes.spines.top":False,"axes.spines.right":False,"axes.edgecolor":"#87918D","axes.titleweight":"bold","axes.titlesize":13})
T="#0F766E"; A="#B45309"; G="#87918D"; L="#5EAAA0"
def save(f,n): f.tight_layout(); f.savefig(f"img/{n}.png",dpi=220); plt.close(f)
ar=json.load(open('areas.json')); ar["Performance (opt-in, SQL Server)"]=[5,1,[]]
items=sorted(ar.items(),key=lambda kv:kv[1][0])
f,ax=plt.subplots(figsize=(7.5,4.6)); b=ax.barh([k for k,_ in items],[v[0] for _,v in items],color=[G if 'Performance' in k else T for k,_ in items])
ax.bar_label(b,padding=3,fontsize=10); ax.set_xlabel("Test methods ([Fact] / [Theory])"); ax.set_title("Automated tests by functional area (872 methods)"); ax.set_xlim(0,210)
save(f,"t_areas")
# UAT by section
secs=["A\nSign-in","B\nPortal","C\nAgent panel","D\nAdmin","E\nISO quality","F\nReports","G\nAuthorization"]
d=json.load(open('uat.json'))['uat']; import collections
order=["A.","B.","C.","D.","E.","F.","G."]
first=[sum(1 for r in d if r['sec'].startswith(o) and r['status']=='Passed') for o in order]
fix=[sum(1 for r in d if r['sec'].startswith(o) and r['status']!='Passed') for o in order]
print(first,fix,sum(first),sum(fix))
f,ax=plt.subplots(figsize=(7.5,3.8)); x=range(7)
b1=ax.bar(x,first,color=T,label="Passed on first run"); b2=ax.bar(x,fix,bottom=first,color=A,label="Passed after the defect was fixed")
for i in x: ax.text(i,first[i]+fix[i]+0.3,str(first[i]+fix[i]),ha="center",fontsize=10)
ax.set_xticks(list(x)); ax.set_xticklabels(secs,fontsize=9.5); ax.set_ylabel("Scenarios"); ax.legend(frameon=False,fontsize=10); ax.set_ylim(0,25)
ax.set_title("UAT scenarios by section (96 run, 96 passed, 0 failed)"); save(f,"t_uat")
# defects by source & severity
src=["Security review","UAT sessions","Manual UAT run (macOS)"]
sev={"High":[1,5,0],"Medium":[2,10,2],"Low":[1,13,3]}
f,ax=plt.subplots(figsize=(7.5,3.0)); left=[0,0,0]; cols={"High":"#9F1239","Medium":A,"Low":G}
for k,v in sev.items():
    b=ax.barh(src,v,left=left,color=cols[k],label=k)
    for i,val in enumerate(v):
        if val: ax.text(left[i]+val/2,i,str(val),ha="center",va="center",color="white",fontsize=10,fontweight="bold")
    left=[l+x for l,x in zip(left,v)]
for i,l in enumerate(left): ax.text(l+0.4,i,f"{l}",va="center",fontsize=10)
ax.invert_yaxis(); ax.set_xlabel("Defects found (all fixed or mitigated)"); ax.legend(frameon=False,ncol=3,loc="lower right",fontsize=10); ax.set_xlim(0,33)
ax.set_title("Defects by source and severity (37 total)"); save(f,"t_defects")
# CI job durations
jobs=["Build & test (windows-latest)","Migrations on SQL Server 2022"]; secs_=[156,66]
steps={"Restore":39,"Build (Release)":25,"Test":66,"Vulnerability scan":9}
f,ax=plt.subplots(figsize=(7.5,2.4)); b=ax.barh(list(steps.keys()),list(steps.values()),color=T); ax.bar_label(b,fmt="%d s",padding=3,fontsize=10)
ax.invert_yaxis(); ax.set_xlabel("Seconds"); ax.set_title("CI run on windows-latest: duration of the main steps"); ax.set_xlim(0,80); save(f,"t_ci")
# chatbot confusion
import numpy as np
f,ax=plt.subplots(figsize=(4.2,3.4)); m=np.array([[7,2],[1,5]])
ax.imshow(m,cmap="Greens",vmin=0,vmax=9)
for i in range(2):
    for j in range(2): ax.text(j,i,["TP","FN","FP","TN"][i*2+j]+f"\n{m[i,j]}",ha="center",va="center",fontsize=13,color="white" if m[i,j]>4 else "#0F1C24")
ax.set_xticks([0,1]); ax.set_xticklabels(["Answered","Not answered"]); ax.set_yticks([0,1]); ax.set_yticklabels(["Article\nexists","No article"])
ax.set_xlabel("Chatbot behaviour"); ax.set_title("Chatbot answer quality (15 questions)",fontsize=12)
for s in ax.spines.values(): s.set_visible(False)
save(f,"t_chatbot")
