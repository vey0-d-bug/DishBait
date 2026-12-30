"""The arm as a chain of real joints. Works on the left arm; the right is its mirror."""
import numpy as np, sys
from scipy import ndimage as ndi
from weights import SEG,OF,lo,H as CELL
from armik import SH,S0,R,D,solve as _s,nrm
raw=np.load('raw.npz'); J={k:v for k,v in np.load('joints.npz').items()}; _W=None
def weights(v):
    global _W
    if _W is None: _W=np.load('W.npy',mmap_mode='r')
    q=((v-lo)/CELL-.5).T; w=np.stack([ndi.map_coordinates(_W[...,s],q,order=1,mode='nearest') for s in range(len(SEG))],1); w[w<.01]=0; return w/np.maximum(w.sum(1,keepdims=True),1e-6)
def rotm(a,t): a=nrm(np.asarray(a,float)); K=np.array([[0,-a[2],a[1]],[a[2],0,-a[0]],[-a[1],a[0],0]]); return np.eye(3)+np.sin(t)*K+(1-np.cos(t))*K@K
def frame(a,b): a=nrm(a); b=nrm(b-a*(a@b)); return np.stack([a,b,np.cross(a,b)],1)
def tr(Rm,p,q=None): M=np.eye(4); M[:3,:3]=Rm; M[:3,3]=(p if q is None else q)-Rm@p; return M      # turn about p, then carry p to q
S,E,Wr=J['shoulder'],J['elbow'],J['wrist']; EA=J['elbow_ax']; EA=EA if np.cross(EA,Wr-E)[2]>0 else -EA    # + bends the forearm forward
PA=J['pron_ax']; RH=J['radhead']; h0=nrm(J['pp3']-Wr); acr=J['pp2']-J['pp5']; n0=nrm(np.cross(h0,acr)); n0=n0 if n0[2]>0 else -n0
AX={}
for k in range(2,6):
    d1,d2=nrm(J[f'mp{k}']-J[f'pp{k}']),nrm(J[f'tip{k}']-J[f'dp{k}']); c=np.cross(d1,d2); a=nrm(np.cross(d1,n0)); a=a if np.cross(a,d1)@n0>0 else -a; c=c if c@a>0 else -c; AX[k]=nrm(nrm(c)*.5+a*.5) if np.linalg.norm(c)>.1 else a; AX[k]=nrm(AX[k]-d1*(AX[k]@d1))
t1=nrm(J['pp1']-J['mc1']); t2=nrm(J['dp1']-J['pp1']); t3=nrm(J['tip1']-J['dp1']); c=np.cross(t1,t3); AX[1]=nrm(c); tn=nrm(np.cross(AX[1],t1))   # thumb bends in its own plane
def fingers(M,q):
    """q: finger -> (spread, knuckle, middle, end) in radians added to the scan's relaxed pose; thumb -> (swing across, swing out, roll, knuckle, end)."""
    o={}
    for k in range(2,6):
        s,a,b,c=q[k]; A=M@tr(rotm(n0,s)@rotm(AX[k],a),J[f'pp{k}']); o[f'pp{k}']=A; A=A@tr(rotm(AX[k],b),J[f'mp{k}']); o[f'mp{k}']=A; o[f'dp{k}']=A@tr(rotm(AX[k],c),J[f'dp{k}'])
    a,b,r_,c,d=q[1]; A=M@tr(rotm(n0,a)@rotm(np.cross(n0,t1),b)@rotm(t1,r_),J['mc1']); o['mc1']=A; A=A@tr(rotm(AX[1],c),J['pp1']); o['pp1']=A; o['dp1']=A@tr(rotm(AX[1],d),J['dp1']); return o
def arm(W,h,n,sw,shift=(0,0,0)):
    """Everything from shoulder to wrist for a wanted left wrist (metres, eye frame, already divided by nothing). Returns transforms scan -> eye frame, and the joint angles."""
    Sg=SH*[-1,1,1]+shift; T=lambda p:Sg+(p)*S0; Wl=(np.asarray(W)-Sg)/S0; h=nrm(np.asarray(h,float)); n=nrm(n-h*(n@h)); Rh=frame(h,n)@frame(h0,n0).T; phi=-1.2; L0=np.linalg.norm(E-S)
    d=np.linalg.norm(Wl); u=Wl/d; dn=nrm(np.array([0,-1.,0])-u*(-u[1])); 
    for it in range(12):
        P=tr(rotm(PA,phi),RH); w=(P@np.r_[Wr,1])[:3]; lo_,hi_=0.,2.6                     # bend the elbow until the reach fits
        reach=lambda t:np.linalg.norm(E+rotm(EA,t)@(w-E)-S); over=max(0,d-reach(0.02))
        for _ in range(40): m=(lo_+hi_)/2; lo_,hi_=(m,hi_) if reach(m)>d else (lo_,m)
        th=(lo_+hi_)/2; w1=E+rotm(EA,th)@(w-E); a=((E-S)@nrm(w1-S)); rr=np.sqrt(max(L0**2-a*a,0)); side=np.sign(rot3(dn,u,.01)[0]-dn[0])*-1; El=u*a+rot3(dn,u,sw*side)*rr
        Ru=frame(u,El)@frame(w1-S,E-S).T; Rf=Ru@rotm(EA,th)                             # ulna in the world
        # what the radius still has to turn so that the wrist needs no twist
        Rr=Rf@rotm(PA,phi); X=Rr.T@Rh; ax=PA; v=np.array([X[2,1]-X[1,2],X[0,2]-X[2,0],X[1,0]-X[0,1]])/2; cw=np.sqrt(max(0,(1+np.trace(X))))/2; tw=2*np.arctan2((v@ax)/(2*cw+1e-9),cw); tw=(tw+np.pi)%(2*np.pi)-np.pi
        if abs(tw)<1e-4: break
        phi=phi+.8*tw
    M={'torso':tr(np.eye(3),S,np.zeros(3)),'humerus':tr(Ru,S,np.zeros(3))}; M['ulna']=M['humerus']@tr(rotm(EA,th),E); M['radius']=M['ulna']@tr(rotm(PA,phi),RH); wp=(M['radius']@np.r_[Wr,1])[:3]; M['hand']=tr(Rh,Wr,wp)
    G=np.diag([S0,S0,S0,1.]); G[:3,3]=Sg; f0=nrm(Wr-E); fw=nrm(wp-(M['humerus']@np.r_[E,1])[:3]); hw=h; X=Rr.T@Rh; hl=X@h0; lat=nrm(np.cross(n0,f0)); 
    ang=dict(elbow=D(th)+D(np.arccos(np.clip(nrm(E-S)@f0,-1,1))),twist=(-D(phi)+90)%360-90-REST_SUP,flex=D(np.arctan2(hl@nrm(n0-f0*(n0@f0)),hl@f0)),dev=D(np.arcsin(hl@lat))*DEVS,over=over*S0,elbow_at=(G@M['humerus']@np.r_[E,1])[:3],wrist_miss=np.linalg.norm(wp-Wl))
    return G,M,ang
def rot3(v,a,t): return v*np.cos(t)+np.cross(a,v)*np.sin(t)+a*(a@v)*(1-np.cos(t))
REST_SUP=85.; DEVS=1 if nrm(np.cross(n0,nrm(Wr-E)))@acr<0 else -1      # the scan lies with the palm forward, 80 degrees supinated; dev + toward the little finger
def quat(M):
    m=M[:3,:3]; t=np.trace(m); q=np.array([1+t,m[2,1]-m[1,2],m[0,2]-m[2,0],m[1,0]-m[0,1]]) if t>-.5 else None
    if q is None: i=int(np.argmax(np.diag(m))); j,k=(i+1)%3,(i+2)%3; q=np.zeros(4); q[0]=m[k,j]-m[j,k]; q[i+1]=1+m[i,i]-m[j,j]-m[k,k]; q[j+1]=m[j,i]+m[i,j]; q[k+1]=m[k,i]+m[i,k]
    return q/np.linalg.norm(q)
PAR={'humerus':'torso','ulna':'humerus','radius':'ulna','hand':'radius','mc1':'hand','pp1':'mc1','dp1':'pp1',**{f'pp{k}':'hand' for k in range(2,6)},**{f'mp{k}':f'pp{k}' for k in range(2,6)},**{f'dp{k}':f'mp{k}' for k in range(2,6)}}
def skin(v,w,G,M):
    """Dual quaternion blend: joints and twists keep their thickness."""
    Q={}
    for s in SEG:
        q=quat(M[s]); 
        if s in PAR and q@Q[PAR[s]]<0: q=-q
        Q[s]=q
    q0=np.stack([Q[s] for s in SEG]); t=np.stack([M[s][:3,3] for s in SEG]); w0,v0=q0[:,0],q0[:,1:]; qe=np.c_[-(t*v0).sum(1),t*w0[:,None]+np.cross(t,v0)]/2
    b=w@q0; e=w@qe; L=np.linalg.norm(b,axis=1,keepdims=True); b/=L; e/=L; c,u=b[:,:1],b[:,1:]; p=v+2*np.cross(u,np.cross(u,v)+c*v); tt=2*(c*e[:,1:]-e[:,:1]*u+np.cross(u,e[:,1:])); return (p+tt)*S0+G[:3,3]
