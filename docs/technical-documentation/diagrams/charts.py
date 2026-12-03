import matplotlib; matplotlib.use("Agg")
import matplotlib.pyplot as plt
plt.rcParams.update({"font.family":"Liberation Serif","font.size":12,"axes.spines.top":False,"axes.spines.right":False,"axes.edgecolor":"#87918D","axes.titleweight":"bold","axes.titlesize":13})
T="#0F766E"; A="#B45309"; G="#87918D"; L="#5EAAA0"
def save(f,n): f.tight_layout(); f.savefig(f"img/{n}.png",dpi=220); plt.close(f)
# sprint effort
s=["Sprint 1","Sprint 2","Sprint 3","Sprint 4"]; tk=[92,40,120,130]; hr=[92,40,277,337]
f,ax=plt.subplots(figsize=(7.5,3.6)); x=range(4); w=.38
b1=ax.bar([i-w/2 for i in x],tk,w,color=T,label="Tasks"); b2=ax.bar([i+w/2 for i in x],hr,w,color=A,label="Effort (hours)")
ax.bar_label(b1,padding=2,fontsize=10); ax.bar_label(b2,padding=2,fontsize=10)
ax.set_xticks(list(x)); ax.set_xticklabels(s); ax.legend(frameon=False); ax.set_title("Tasks and effort per sprint (total 382 tasks, 746 h)"); ax.set_ylim(0,380)
save(f,"chart_sprints")
# members
m=["Emirhan\nMollahüseyinoğlu","Onur\nAkyüz","Rana Neslihan\nKurt","Zeynep\nAvcı"]; mh=[179,213,174,180]; mt=[84,106,91,101]
f,ax=plt.subplots(figsize=(7.5,3.6)); b1=ax.bar([i-w/2 for i in x],mt,w,color=L,label="Tasks"); b2=ax.bar([i+w/2 for i in x],mh,w,color=T,label="Effort (hours)")
ax.bar_label(b1,padding=2,fontsize=10); ax.bar_label(b2,padding=2,fontsize=10); ax.set_xticks(list(x)); ax.set_xticklabels(m,fontsize=10.5); ax.legend(frameon=False); ax.set_ylim(0,240)
ax.set_title("Contribution per team member"); save(f,"chart_members")
# tests
f,(a1,a2)=plt.subplots(1,2,figsize=(7.5,3.4))
a1.pie([1261,5],colors=[T,G],startangle=90,wedgeprops=dict(width=.38)); a1.text(0,0.08,"1261",ha="center",fontsize=18,fontweight="bold",color=T); a1.text(0,-0.22,"passed",ha="center",fontsize=11); a1.text(0,-1.32,"0 failed · 5 skipped (opt-in SQL Server perf)",ha="center",fontsize=10)
a1.set_title("Automated tests (1266)")
a2.pie([77,19],labels=["Passed first run 77","Passed after fix 19"],colors=[T,A],startangle=90,wedgeprops=dict(width=.38),textprops=dict(fontsize=10.5))
a2.set_title("UAT scenarios (96/96)"); save(f,"chart_tests")
# perf
scr=["Portal (my requests)","Nonconformities","Management review","Report: nonconformity","Requests (status filter)"]
bef=[40.9,63.9,35.6,17.1,13.0]; aft=[9.25,18.15,27.05,11.4,10.3]
f,ax=plt.subplots(figsize=(7.5,3.2)); y=range(len(scr)); h=.38
b1=ax.barh([i+h/2 for i in y],bef,h,color=G,label="Before"); b2=ax.barh([i-h/2 for i in y],aft,h,color=T,label="After (mean of 2 runs)")
ax.bar_label(b1,fmt="%.1f",padding=2,fontsize=9.5); ax.bar_label(b2,fmt="%.1f",padding=2,fontsize=9.5)
ax.set_yticks(list(y)); ax.set_yticklabels(scr); ax.invert_yaxis(); ax.set_xlabel("Server time (ms), 1000-request demo data"); ax.legend(frameon=False,loc="lower right"); ax.set_xlim(0,75)
ax.set_title("Performance work: response time before / after"); save(f,"chart_perf")
# queries
f,ax=plt.subplots(figsize=(7.5,2.6)); n=["Management review","Dashboard","Report: escalation","All 20 screens (total)"]; qb=[48,27,18,230]; qa=[27,19,14,201]
y=range(4); b1=ax.barh([i+h/2 for i in y],qb,h,color=G,label="Before"); b2=ax.barh([i-h/2 for i in y],qa,h,color=T,label="After")
ax.bar_label(b1,padding=2,fontsize=9.5); ax.bar_label(b2,padding=2,fontsize=9.5); ax.set_yticks(list(y)); ax.set_yticklabels(n); ax.invert_yaxis(); ax.set_xlabel("SQL queries per page load"); ax.legend(frameon=False,loc="lower right"); ax.set_xscale("log"); ax.set_xlim(8,500)
ax.set_title("Database round trips"); save(f,"chart_queries")
# code size
c=["Services","Views (Razor)","Controllers","Models","Data","Filters","JavaScript","CSS","Tests"]; v=[11540,9601,8192,2633,1278,381,1630,1651,19843]
f,ax=plt.subplots(figsize=(7.5,3.4)); cols=[T]*6+[L,L]+[A]; b=ax.bar(c,v,color=cols); ax.bar_label(b,fmt="{:,.0f}",padding=2,fontsize=9.5)
ax.set_ylabel("Lines"); plt.xticks(rotation=25,ha="right"); ax.set_title("Source code size by area (excluding EF migrations and libraries)"); ax.set_ylim(0,22500); save(f,"chart_code")
