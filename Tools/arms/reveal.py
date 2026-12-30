"""A landed fish in both hands, from the eye (e), from below (u) or from behind (b): reveal.py <species number> <length m> <out.png> e|u|b <samples> <width>. The pose must be in poses.txt. fish2.pkl holds the fish models, by fishmesh.py."""
import sys; A=sys.argv[1:]
from gameview import *
for _p in P_.values(): Q,t=_p['humerus']; r=(S-Wr)*S0; _p['chest']=(np.eye(3),Q@r+t-r); between(_p)
LIE.update({k:lie(p) for k,p in P_.items()})
D=pickle.load(open('fish2.pkl','rb')); NAME={7:'SummerFlounder',8:'SeaBass',0:'RainbowTrout',10:'SmoothDogfish',11:'ClearnoseSkate',12:'Bluefish',2:'Chinook',5:'Halibut',6:'Leviathan'}
def fishat(sp,L):
    a=np.radians(14); V=np.array([[1,0,0],[0,np.cos(a),-np.sin(a)],[0,np.sin(a),np.cos(a)]]); b=np.radians(-4); X4=np.array([[1,0,0],[0,np.cos(b),-np.sin(b)],[0,np.sin(b),np.cos(b)]]); LR=np.array([[0,0,-1],[0,1,0],[1,0,0.]]); M=V@LR@X4; at=V@np.array([0,-.10,.48+.06*min(max(L,.3),1.05)])
    _,P,T,m,names=D[NAME[sp]][0][0]; return P*L@M.T+at,T,m,names
def show(sp,L,out,mode,smp,w):
    reset(smp,(w,w*9//16)); fp.sea(); X,T,m,names=fishat(sp,L); n=f'{sp}_{round(L*100)}'; k=dict(Fin=(.16,.12,.07),Eye=(.02,.02,.02),Mouth=(.4,.1,.08))
    for i,nm in enumerate(names):
        c=next((v for q,v in k.items() if q in nm),(.20,.21,.19)); t=T[m==i]; u,inv=np.unique(t,return_inverse=True); add('f'+nm,X[u],inv.reshape(-1,3),mat('f'+nm,c,.4,coat=.3))
    arm('L_'+n,'Flat' if sp in(7,11,5) else 'Belly'); arm('R_'+n,'Flat' if sp in(7,11,5) else 'Tail'); sun2()
    if mode=='e': fp.eye(14)
    elif mode=='u': c=X.mean(0); cam(c+[.12,-.42,-.30],c+[.05,-.02,0],45)
    elif mode=='b': c=X.mean(0); cam(c+[.35,.02,.55],c+[.05,-.03,0],45)
    shot(out)
if __name__=='__main__': show(int(A[0]),float(A[1]),A[2],A[3],int(A[4]),int(A[5]))
