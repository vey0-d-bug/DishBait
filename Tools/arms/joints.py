"""Joint centres and hinge axes measured on the bones themselves."""
import numpy as np
from scipy.optimize import least_squares
r=np.load('raw.npz'); B={k[2:-2]:r[k] for k in r.files if k.startswith('b_') and k.endswith('_v')}
n1=lambda v:v/np.linalg.norm(v)
def sphere(P):
    A=np.c_[2*P,np.ones(len(P))]; s=np.linalg.lstsq(A,(P**2).sum(1),rcond=None)[0]; c=s[:3]; return c,np.sqrt(s[3]+c@c)
def axis(P): c=P.mean(0); return c,np.linalg.svd(P-c,full_matrices=False)[2]
J={}
h=B['humerus']; top=h[h[:,1]>h[:,1].max()-.050]
# the head faces the socket: up, inward and backward
c=top.mean(0)
for _ in range(20):
    d=top-c; k=(d@n1(np.array([.75,.6,-.25])))>.25*np.linalg.norm(d,axis=1); c,R=sphere(top[k])
J['shoulder']=c; print('humeral head radius mm',R*1000,c)
low=h[h[:,1]<h[:,1].min()+.022]
# elbow hinge: through capitulum and trochlea; fit a cylinder to the joint surface low on the bone
def cyl(P,a0,c0,rad):
    def f(q): a=n1(np.array([1,q[0],q[1]])); p=np.array([c0[0],q[2],q[3]]); d=P-p; d=d-np.outer(d@a,a); return np.linalg.norm(d,axis=1)-q[4]
    s=least_squares(f,[a0[1]/a0[0],a0[2]/a0[0],c0[1],c0[2],rad],loss='soft_l1',f_scale=.001); return n1(np.array([1,s.x[0],s.x[1]])),np.array([c0[0],s.x[2],s.x[3]]),s.x[4],np.abs(s.fun).mean()
p0,p1=np.array([-.231,1.0476,.0670]),np.array([-.201,1.0413,.0711])   # middle of the ball (capitulum) and of the groove (trochlea), from circles fitted slice by slice
J['elbow']=(p0+p1)/2; J['elbow_ax']=n1(p1-p0)
R_=B['radius']; U=B['ulna']; rh=R_[R_[:,1]>R_[:,1].max()-.008].mean(0); uh=U[U[:,1]<U[:,1].min()+.016]; uh=uh.mean(0); J['radhead']=rh; J['ulnhead']=uh; J['pron_ax']=n1(uh-rh); print('radial head',rh,'ulnar head',uh)
cap=B['capitate']; lun=B['lunate']; hd=cap[cap[:,1]>cap[:,1].max()-.007]; J['wrist']=hd.mean(0); print('wrist',J['wrist'])
def ends(b,prev):
    c,V=axis(B[b]); t=(B[b]-c)@V[0]; e0=B[b][t<np.quantile(t,.12)].mean(0); e1=B[b][t>np.quantile(t,.88)].mean(0); return (e0,e1) if np.linalg.norm(e0-prev)<np.linalg.norm(e1-prev) else (e1,e0)
for k in range(1,6):
    prev=J['wrist']; ch=['mc','pp']+(['mp'] if k>1 else [])+['dp']; last=None
    for b in ch:
        p0,p1=ends(b+str(k),prev); 
        # turn about the middle of the rounded far end of the bone before
        J[b+str(k)]=p0 if last is None else last; dirn=n1(p1-p0); q=B[b+str(k)]; t=(q-p1)@dirn; m=q[t>t.max()-.011]; m=m.mean(0); last=m; prev=p1
    J[f'tip{k}']=B[f'dp{k}'][((B[f'dp{k}']-J[f'dp{k}'])@n1(p1-p0)).argmax()]
D=lambda a,b:round(np.linalg.norm(J[a]-J[b])*1000,1)
print('upper arm',D('shoulder','elbow'),'forearm',D('elbow','wrist'),'hand',D('wrist','pp3'),'wrist to tip',D('wrist','tip3')); print({k:[D('mc'+str(k),'pp'+str(k)),D('pp'+str(k),('mp' if k>1 else 'dp')+str(k))]+([D('mp'+str(k),'dp'+str(k))] if k>1 else [])+[D('dp'+str(k),'tip'+str(k))] for k in range(1,6)})
np.savez('joints.npz',**J)
