"""Poses for the separate hand: every pad on the object, no finger inside another, thumb across from the fingers."""
from mhand import HV,HW,HF,HU,HJ,SEGH
from armik import nrm
import numpy as np, pickle
from scipy.optimize import least_squares
g=np.radians
def rot(a,t): a=nrm(np.asarray(a,float)); K=np.array([[0,-a[2],a[1]],[a[2],0,-a[0]],[-a[1],a[0],0]]); return np.eye(3)+np.sin(t)*K+(1-np.cos(t))*K@K
def tr(Rm,p): M=np.eye(4); M[:3,:3]=Rm; M[:3,3]=p-Rm@p; return M
_h=nrm(HJ['pp3']-HJ['wrist']); K0=HJ['pp3']-_h*.082; HJ=dict(HJ,wrist=K0); ACR=HJ['pp2']-HJ['pp5']; N=nrm(np.cross(_h,ACR)); N=N if (HJ['tip3']-HJ['pp3'])@N>0 else -N; H_=_h; RA=nrm(ACR-H_*(ACR@H_))      # along the hand, out of the palm, thumb side
CH={k:['pp','mp','dp'] for k in range(2,6)}; CH[1]=['mc','pp','dp']; PT={k:[HJ[f'{b}{k}'] for b in CH[k]]+[HJ[f'tip{k}']] for k in range(1,6)}
AX={}
for k in range(2,6): d=nrm(PT[k][1]-PT[k][0]); a=nrm(np.cross(d,N)); AX[k]=a if np.cross(a,d)@N>0 else -a
td=[nrm(PT[1][i+1]-PT[1][i]) for i in range(3)]
nl=HV[(HW.argmax(1)==SEGH.index('dp1'))]; 
# the thumb's nail side: the way its last joint is thinnest, away from the palm and the fingers
dv=nl-nl.mean(0); dv=dv-np.outer(dv@td[2],td[2]); e_,V_=np.linalg.eigh(dv.T@dv); thin=V_[:,1] if abs(V_[:,0]@td[2])>.9 else V_[:,0]; TB=thin if thin@(-N+RA*.6)>0 else -thin; TA=nrm(np.cross(TB,td[2])); TA=TA if np.cross(TA,td[2])@TB<0 else -TA   # TA: + bends the thumb toward its pad
top=HW.argmax(1); PAD={f'{b}{k}':np.nonzero((top==SEGH.index(f'{b}{k}'))&(HW.max(1)>.55))[0] for k in CH for b in CH[k]}; PAD['palm']=np.nonzero(top==SEGH.index('hand'))[0]; PAD['palm']=PAD['palm'][((HV[PAD['palm']]-K0)@N>.004)]
RAD={}
for k in CH:
    for i,b in enumerate(CH[k]): P=HV[PAD[f'{b}{k}']]; a,c=PT[k][i],PT[k][i+1]; d=nrm(c-a); q=P-a; t=q@d; m=(t>.2*np.linalg.norm(c-a))&(t<.9*np.linalg.norm(c-a)); q=q[m]-np.outer(t[m],d); RAD[b,k]=np.median(np.linalg.norm(q,axis=1))
def chain(q):
    M={'radius':np.eye(4),'hand':np.eye(4)}
    for k in range(2,6): s,a,b,c=q[k]; A=tr(rot(N,s)@rot(AX[k],a),PT[k][0]); M[f'pp{k}']=A; A=A@tr(rot(AX[k],b),PT[k][1]); M[f'mp{k}']=A; M[f'dp{k}']=A@tr(rot(AX[k],c),PT[k][2])
    a,b,r_,c,d=q[1]; A=tr(rot(H_,-b*SB)@rot(N,a*SA)@rot(td[0],r_*SR),PT[1][0]); M['mc1']=A; A=A@tr(rot(TA,c),PT[1][1]); M['pp1']=A; M['dp1']=A@tr(rot(TA,d),PT[1][2]); return M
# signs so that + always means: a across the palm, b away from the palm (opposing), r_ turning the pad toward the fingers
SB=1 if (rot(H_,-.1)@td[0]-td[0])@N>0 else -1; SA=1 if (rot(N,.1)@td[0]-td[0])@RA<0 else -1; SR=1 if (rot(td[0],.1)@(-TB)-(-TB))@(-RA)>0 else -1
FREE={**{k:(0,0,0,0) for k in range(2,6)},1:(0,0,0,0,0)}
def pads(ns,M,V=HV,W=HW): 
    A=np.stack([M[s] for s in SEGH]); o=[]
    for n in ns: i=PAD[n]; o.append(np.einsum('ns,sab,nb->na',W[i],A[:,:3],np.c_[V[i],np.ones(len(i))]))
    return o
def joints(M,k): return [ (M[f'{b}{k}']@np.r_[PT[k][i],1])[:3] for i,b in enumerate(CH[k])]+[(M[f'dp{k}']@np.r_[PT[k][3],1])[:3]]
def pulp(M,k):
    A=M[f'dp{k}']; back=TB if k==1 else -N; d=nrm(PT[k][3]-PT[k][2]); back=nrm(back-d*(back@d)); p=PT[k][2]*.42+PT[k][3]*.58; return (A@np.r_[p-back*RAD['dp',k]*.95,1])[:3],A[:3,:3]@(-back)
def segdist(p1,q1,p2,q2):
    s=np.linspace(0,1,9)[:,None]; a=p1+(q1-p1)*s; b=p2+(q2-p2)*s; return np.sqrt(((a[:,None]-b[None])**2).sum(-1)).min()
def clash(M,pairs=((1,2),(1,3),(1,4),(2,3),(3,4),(4,5))):
    Jn={k:joints(M,k) for k in range(1,6)}; o=[]
    for a,b in pairs:
        for i in range(3):
            for j in range(3):
                if a==1 and i==0 and j==0: continue
                if a>1 and (i==0 or j==0): continue
                need=(RAD[CH[a][i],a]+RAD[CH[b][j],b])*(.93 if a==1 else .84); o.append(max(0,need-segdist(Jn[a][i],Jn[a][i+1],Jn[b][j],Jn[b][j+1])))
    return np.array(o)
def dist_bar(p,a,r): return lambda X:(lambda d:np.linalg.norm(d-np.outer(d@a,a),axis=1)-r)(X-p)
def dist_egg(p,a,r1,r2): return lambda X:(lambda d:(np.sqrt((d@a/r2)**2+((d-np.outer(d@a,a))**2).sum(1)/r1**2)-1)*r1)(X-p)
if __name__=='__main__': print({k:round(v*1000,1) for k,v in RAD.items()}); print('TB',TB@N,TB@RA,'signs',SA,SB,SR,'pads',{k:len(v) for k,v in PAD.items()})
