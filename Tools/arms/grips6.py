"""Two grips more: the lower jaw of a fish between thumb and index finger, for jaws of three thicknesses, and the hand behind the reel with its thumb on the spool, on the lever, and lifted."""
from grips5 import *
def slab(p,a,n,t,w):
    """a jaw: an elliptic bar that runs on along -a from its rounded tip at p. t: half its thickness along n, w: half its width"""
    b=np.cross(a,n)
    def f(X): d=X-p; y=d@a; e=np.stack([d@n/t,d@b/w,np.maximum(y,0)/.012],-1); r=np.linalg.norm(e,axis=-1); return (r-1)*t*np.where(r>1,1.3,1)
    return f
def jaw(t,warm=None,w=.017,nst=8):
    def ob(x):
        n=nrm(RA*np.cos(x[3])*np.cos(x[4])+H_*np.sin(x[3])+N*np.sin(x[4])); d=nrm(H_*np.cos(x[5])+N*np.sin(x[5])); a=-nrm(d-n*(d@n)); p=K0+H_*x[0]+N*x[1]+RA*x[2]; return dict(a=a,p=p,n=n,c=p-a*.016,f=slab(p,a,n,t,w))
    def cost(o,M):
        P,m=pulp(M,1); e=[]
        for (Q_,m_),s,k in ((pulp(M,1),1,1.5),(pulp(M,2),-1,1.2),(pulp(M,3),-1,.8)): v=Q_-o['c']; h=v@o['n']-s*t; e+=[[h*700*k],(m_+s*o['n'])*(4 if k>1 else 2)*k,[(v@o['a'])*250*k,(v@np.cross(o['a'],o['n']))*150*k]]
        return np.concatenate([np.ravel(x) for x in e])
    return solve(ob,np.array([.105,.055,.030,.2,-.2,.9]),np.array([.06,.02,-.01,-.8,-.9,.2]),np.array([.15,.095,.06,.9,.7,1.5]),cost,[(45,45),(50,50),(58,62),(62,66)],{'dp1':1.5,'dp2':1.5,'dp3':.8},nst=nst,warm=warm)
UP=.0475; ROD=.0140
def reel(o):
    """the drift reel behind which the hand sits; o: a along the rod to the tip, u up to the reel, p on the rod's axis below the spool's"""
    a,u=o['a'],o['u']; s=-np.cross(u,a); C=o['c']+u*UP     # s: to the side of handle and lever, for the mirrored hand
    def f(X):
        d=X-C; z,y,x=d@a,d@u,np.abs(d@s); r=np.hypot(z,y); side=np.hypot(np.maximum(x-.034,0),np.maximum(r-.0335,0)); inn=np.where((x>.0165)|(y<-z*.0+.006)&(z<0),side+(np.maximum(r-.0335,-.005) if 0 else np.where((side==0),r-.0335,0)),1.); sp=np.where(x<.016,r-np.where(x<.0142,.0236,.0282),1.); v=d+u*UP; return np.minimum(np.minimum(inn,sp),np.linalg.norm(v-np.outer(v@a,a),axis=-1)-ROD)
    return s,C,f
def spool(nst=10,th=np.radians(62)):
    def ob(x):
        a=nrm(axisbar(x[0])+N*x[3]); p=K0+H_*x[1]+N*(x[2]+ROD); e=nrm(np.cross(a,N)); v=nrm(np.cross(e,a)); u=nrm(-v*np.cos(x[4])+e*np.sin(x[4])); o=dict(a=a,p=p,u=u,c=p+a*x[5]); o['s'],o['C'],o['f']=reel(o); return o
    def cost(o,M):
        P,n=pulp(M,1); r=nrm(o['u']*np.sin(th)-o['a']*np.cos(th)); T=o['C']+r*.0236; d=M['dp1'][:3,:3]@td[2]; e=[(P-T)*900,(n+r)*5,(d-nrm(o['a']+o['u']*.45))*3]
        for k in range(2,6): Pk,nk=pulp(M,k); w=Pk-o['p']; w=w-o['a']*(w@o['a']); e+=[(nk+nrm(w))*1.0]
        return np.concatenate(e)
    best=None
    for roll in (1.0,1.6,2.2):
        R=solve(ob,np.array([.65,.072,.012,0,roll,.085]),np.array([.2,.04,.0,-.35,roll-.6,.055]),np.array([1.1,.1,.045,.35,roll+.6,.125]),cost,[(55,60),(58,62),(60,62),(60,60)],{**{f'mp{k}':1.2 for k in range(2,6)},**{f'dp{k}':1. for k in range(2,6)},'palm':1.2},nst=nst)
        print('roll',roll,round(R[2],1),flush=True)
        if best is None or R[2]<best[2]: best=R
    return best
def thumbs(o,q):
    """the other places of the thumb: harder on the spool, on the lever, and lifted off"""
    out={}; s,C,f=o['s'],o['C'],o['f']; base=np.array(q[1])
    def go(T,face,w,name,lean=None):
        def res(x): M=chain({**q,1:tuple(x)}); P,n=pulp(M,1); r=[(P-T)*900,(n-face)*w,clash(M)*2000,(x-base)*[2,2,2,2,2]]; r+=[np.minimum(f(X)+(.003 if name=='press' else .0008),0).sum()*(20 if name=='press' else 60) for X in pads(['pp1','dp1'],M)]; return np.concatenate([np.ravel(a) for a in r])
        b=None; rs=np.random.RandomState(3)
        for i in range(12): z=least_squares(res,LO*.9+(HI-LO)*.9*rs.rand(5) if i else np.clip(base,LO+1e-3,HI-1e-3),bounds=(LO-.1,HI+.1),diff_step=.01,max_nfev=60); b=z if b is None or z.cost<b.cost else b
        M=chain({**q,1:tuple(b.x)}); print(name,round(b.cost,1),'miss mm',(np.linalg.norm(pulp(M,1)[0]-T)*1000).round(1)); out[name]=tuple(b.x)
    r=lambda d:nrm(o['u']*np.sin(np.radians(d))-o['a']*np.cos(np.radians(d)))
    go(C+r(66)*.0216,-r(80),4,'press'); go(C+r(75)*.034,-r(70),3,'lift'); go(C+s*.0305+o['u']*.030-o['a']*.024,-nrm(o['u']*.8-o['a']*.6),2,'lever'); return out
def do(j):
    if j=='jaw': R=jaw(.011); o_=[(.011,R)]; [o_.append((t,jaw(t,warm=o_[-1][1][4]))) for t in (.0095,.008,.0065,.005,.0035)]; return [pack(t,R) for t,R in o_]
    return [pack(j,spool())]
def pack(j,R):
    o,q,c,M,x=R; f=o.pop('f'); gap={a:round(float(f(X).min())*1000,1) for a,X in zip(PAD,pads(list(PAD),M)) if a[:2] in('mp','dp','pa')}; o['f']=f; t=thumbs(o,q) if j=='spool' else None; o.pop('f'); return j,(o,q,c,x,inside(M),gap,t)
if __name__=='__main__':
    from multiprocessing import Pool; import time; t0=time.time()
    with Pool(2) as P: R=dict(sum(P.map(do,['spool','jaw'],1),[]))
    for k,(o,q,c,x,ins,gap,t) in R.items(): print(k,'cost',round(c,1),'inside',ins,'gap',gap,'x',np.round(x[:6],3),{a:np.degrees(b).round().astype(int).tolist() for a,b in q.items()})
    pickle.dump(R,open('grips6.pkl','wb')); print(round(time.time()-t0),'s')
