"""The left hand as a piece of its own: MakeHuman's CC0 hand, its joints and weights, in the same frame as the arm (x right, y up, z forward, metres)."""
import numpy as np, json
from mh import base,D
from armik import nrm
v,f,uv,fu,g=base([('hands/l-hand-fingers-diameter-incr.target.gz',.25),('arms/l-lowerarm-muscle-incr.target.gz',.4)]); v=v*[-.1,.1,.1]
jc={}
for q,n,u in zip(f,g,fu):
    if n.startswith('joint-l-'): jc.setdefault(n[8:],set()).update(q)
jc={k:v[list(s)].mean(0) for k,s in jc.items()}
W=json.load(open(D+'rigs/standard/weights.default.json'))['weights']; NAME={'wrist':'hand','lowerarm01':'radius','lowerarm02':'radius','finger1-1':'mc1','finger1-2':'pp1','finger1-3':'dp1',**{f'metacarpal{i}':'hand' for i in range(1,5)}}
for k in range(2,6): NAME.update({f'finger{k}-1':f'pp{k}',f'finger{k}-2':f'mp{k}',f'finger{k}-3':f'dp{k}'})
SEGH=['radius','hand','mc1','pp1','dp1']+[f'{a}{k}' for k in range(2,6) for a in ('pp','mp','dp')]
w=np.zeros((len(v),len(SEGH)))
for b,s in NAME.items():
    for i,x in W[b+'.L']: w[i,SEGH.index(s)]+=x
HJ={'wrist':jc['hand'],'mc1':jc['finger-1-1'],'pp1':jc['finger-1-2'],'dp1':jc['finger-1-3'],'tip1':jc['finger-1-4']}
for k in range(2,6): HJ.update({f'pp{k}':jc[f'finger-{k}-1'],f'mp{k}':jc[f'finger-{k}-2'],f'dp{k}':jc[f'finger-{k}-3'],f'tip{k}':jc[f'finger-{k}-4']})
fore=jc['elbow']-HJ['wrist']; keep=[i for i,(q,n) in enumerate(zip(f,g)) if n=='body' and w[q].sum(1).min()>.5 and ((v[q]-HJ['wrist'])@nrm(fore)).max()<.085]
used=np.unique([q for i in keep for q in f[i]]); mp=np.full(len(v),-1); mp[used]=np.arange(len(used)); HV=v[used]; HW=w[used]/w[used].sum(1,keepdims=True); HF=np.array([[mp[q] for q in f[i]][::-1] for i in keep]); HU=[[uv[q] for q in fu[i]][::-1] for i in keep]
if __name__=='__main__':
    print(len(HV),len(HF),{k:np.round(np.linalg.norm(HJ[a]-HJ[b])*1000,1) for k,a,b in (('hand','wrist','pp3'),('p3','pp3','mp3'),('m3','mp3','dp3'),('d3','dp3','tip3'),('mc1','mc1','pp1'),('p1','pp1','dp1'),('d1','dp1','tip1'))})
    from scene import *; reset(24,(1800,1200)); world((.5,.55,.6),.6); h=nrm(HJ['pp3']-HJ['wrist']); a=HJ['pp2']-HJ['pp5']; n=nrm(np.cross(h,a)); r=nrm(a-h*(a@h)); 
    n=n if ((HJ['tip3']-HJ['pp3'])@n)>0 else -n; m=mat('s',(.6,.36,.26),.42,.2); c=HJ['wrist']+h*.075
    for i,(frm,up) in enumerate(((-n,h),(n,h),(r,h),(-r,h),(h,-n),(-n*.6+r*.8,h))):
        fr=nrm(frm); u=nrm(up-fr*(up@fr)); rr=np.cross(u,-fr); d=HV-c; add('h',np.stack([d@rr,d@u,-(d@fr)],1)+[(i%3-1)*.24,-(i//3-.5)*.24,0],HF,m,sub=3)
    light((-.5,.7,-.9),(0,0,0),.15,12); light((.9,.1,-.8),(0,0,0),.5,4,(.8,.9,1)); cam((0,0,-2.4),(0,0,0),11.6); shot('mh.png')
