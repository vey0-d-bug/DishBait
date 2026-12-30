"""Close the separate hand on the rod and on the knob: skin on the object, thumb outside the fingers."""
from hand2 import *
import sys,time,trimesh
from scipy.spatial import cKDTree
I=np.arange(5)
def axisbar(al): return nrm(RA*np.cos(al)+H_*np.sin(al))
def finger(sd,k,c,want,q,firm):
    def res(x):
        M=chain({**q,k:(x[0],x[1],x[2],x[2]*.6+x[3])}); P=pads([f'pp{k}',f'mp{k}',f'dp{k}'],M); d=[sd(p) for p in P]
        return np.r_[[min(e.min(),.03)*1000*w for e,w in zip(d,want)],[np.minimum(e+.0008,0).sum()*80 for e in d],(x[0]-c[0])*14,(x[1]-c[1])*firm,(x[2]-c[2])*firm,x[3]*6]
    x=least_squares(res,[c[0],c[1],c[2],0],bounds=([-.25,-.2,0,-.3],[.25,1.57,1.85,.35]),diff_step=.02,max_nfev=40).x; return (x[0],x[1],x[2],x[2]*.6+x[3])
LO=np.array([-.75,-.45,-.7,-.35,-.35]); HI=np.array([.75,.9,.7,.95,1.2])
def thumb(sd,q,target,face,along,wa=6,starts=20,V=None):
    """target: where the pulp goes; face: which way it looks; along: which way the thumb points"""
    def res(x,full=True):
        M=chain({**q,1:tuple(x)}); p,n=pulp(M,1); d=M['dp1'][:3,:3]@td[2]; t=target(p); P=[sd(X) for X in pads(['pp1','dp1'],M)]
        return np.r_[t*1000*.8,(n-face(p))*7,(d-along)*wa,clash(M)*1000*2.5,[np.minimum(e+.0008,0).sum()*80 for e in P],x*[1.5,1.5,2.5,1.5,1.5]]
    rs=np.random.RandomState(1); best=None
    for i in range(starts):
        s=least_squares(res,LO*.8+(HI-LO)*.8*rs.rand(5) if i else np.zeros(5),bounds=(LO,HI),diff_step=.01,max_nfev=50)
        if best is None or s.cost<best.cost: best=s
    M=chain({**q,1:tuple(best.x)}); return tuple(best.x),best.cost,M
def solve(obj,x0,xl,xh,cost,pre,wt,nst=10,seed=2,warm=None):
    """Object placement, four fingers and thumb together. x: object, then (spread,knuckle,middle,end extra) for 2..5, then thumb."""
    n=len(x0); f0=np.concatenate([[0,g(p[0]),g(p[1]),0] for p in pre]) if warm is None else warm[n:n+16]; lo=np.r_[xl,np.tile([-.2,-.1,.05,-.3],4),LO]; hi=np.r_[xh,np.tile([.2,1.55,1.85,.3],4),HI]; names=[f'{b}{k}' for k in range(1,6) for b in CH[k]]+['palm']
    def un(x): q={k:(y[0],y[1],y[2],y[2]*.6+y[3]) for k,y in zip(range(2,6),x[n:n+16].reshape(4,4))}; q[1]=tuple(x[n+16:]); return q
    def res(x):
        o=obj(x[:n]); q=un(x); M=chain(q); D_=dict(zip(names,[o['f'](X) for X in pads(names,M)])); r=[(x[:n]-(x0 if warm is None else warm[:n]))/(xh-xl)*2]
        for m,d in D_.items(): r.append([min(0,d.min()+.0005)*3000, min(0,np.partition(d,5)[5]+.0002)*3000, np.clip(d.min(),0,.03)*1000*wt.get(m,0)])
        y=x[n:n+16].reshape(4,4); y0=f0.reshape(4,4); r+= [((y-y0)*[8,1.5,1.5,5]).ravel(),(np.diff(y[:,1:3],axis=0)*3).ravel(),clash(M)*2500,x[n+16:]*[1.5,1.5,2.5,1.5,1.5],cost(o,M)]
        return np.concatenate([np.ravel(a) for a in r])
    rs=np.random.RandomState(seed); best=None
    for i in range(nst if warm is None else 1):
        t=(rs.rand(5)*.8+.1)*(HI-LO)+LO if i else np.zeros(5); s=least_squares(res,np.clip(np.r_[x0,f0,t] if warm is None else warm,lo+1e-4,hi-1e-4),bounds=(lo,hi),diff_step=.004,x_scale=np.r_[(xh-xl)/2,np.full(21,.5)],max_nfev=60)
        if best is None or s.cost<best.cost: best=s
    o=obj(best.x[:n]); q=un(best.x); return o,q,best.cost,chain(q),best.x
def bargrip(r=.020,al0=.35,warm=None,nst=10):
    def ob(x): a=nrm(axisbar(x[0])+N*x[3]); p=K0+H_*x[1]+N*(x[2]+r); return dict(a=a,p=p,f=dist_bar(p,a,r),sd=('bar',r))
    def cost(o,M):
        P,n=pulp(M,1); u=P-o['p']; u=u-o['a']*(u@o['a']); d=M['dp1'][:3,:3]@td[2]; al=nrm(o['a']*.85+H_*.35); 
        e=[]
        for k in range(2,6): Pk,nk=pulp(M,k); w=Pk-o['p']; w=w-o['a']*(w@o['a']); e+=[(nk+nrm(w))*1.2,[max(0,.012-w@N)*700]]
        return np.r_[(np.linalg.norm(u)-r)*800,(n+nrm(u))*5,(d-al)*7,np.concatenate(e)]
    return solve(ob,np.array([al0,.072,.014,0]),np.array([al0-.06,.045,.0,-.25]),np.array([al0+.06,.095,.045,.25]),cost,[(55,60),(58,62),(60,62),(60,60)],{**{f'pp{k}':.8 for k in range(2,6)},**{f'mp{k}':1.3 for k in range(2,6)},**{f'dp{k}':1. for k in range(2,6)},'palm':1.5,'dp1':1},nst=nst,warm=warm)
def knobgrip(r=.0185,l=.021):
    def ob(x): a=nrm(RA*np.cos(x[3])+H_*np.sin(x[3])+N*x[4]); p=K0+H_*x[0]+N*x[1]+RA*x[2]; return dict(a=a,p=p,f=dist_egg(p,a,r,l),sd=('egg',r,l))
    def cost(o,M):
        P,n=pulp(M,1); t=[pulp(M,k) for k in (2,3)]; e=[]
        for (Q_,m),w in zip([(P,n)]+t,(1.5,1,.8)): c=nrm(o['p']-Q_); e+=[(m-c)*4*w,o['f'](Q_[None])*500*w]
        u=nrm(P-o['p']); v=nrm((t[0][0]+t[1][0])/2-o['p']); return np.r_[np.concatenate(e),(u+v)*4,(u@o['a'])*3,(v@o['a'])*3]
    return solve(ob,np.array([.105,.050,.030,.3,-.2]),np.array([.07,.025,.0,-.6,-.7]),np.array([.14,.085,.055,.9,.5]),cost,[(42,45),(48,50),(58,60),(62,62)],{'dp1':1.5,'dp2':1.5,'dp3':1.2})
def fine0():
    m=trimesh.Trimesh(HV,np.r_[HF[:,[0,1,2]],HF[:,[0,2,3]]],process=False); return m
def inside(M):
    """mm that skin of one digit sits inside another"""
    m=fine0(); A=np.stack([M[s] for s in SEGH]); X=np.einsum('ns,sab,nb->na',HW,A[:,:3],np.c_[HV,np.ones(len(HV))]); m.vertices=X; n=m.vertex_normals; dig=np.array([0,0]+[1]*3+sum([[k]*3 for k in range(2,6)],[]))[top]; seg3=np.array([0,0,0,1,1]+[0,1,1]*4)[top]; o={}
    for a in range(1,6):
        for b in range(1,6):
            if a==b: continue
            i=np.nonzero((dig==a)&(seg3==1))[0]; j=np.nonzero((dig==b)&(seg3==1))[0]; d,k=cKDTree(X[j]).query(X[i],k=3); dp=-(((X[i][:,None]-X[j][k])*n[j][k]).sum(-1)).max(1); dp=np.where(d[:,0]<.012,dp,0); 
            if dp.max()>.0008: o[a,b]=round(dp.max()*1000,1)
    return o
def wrap(k,p,a,r):
    """Try every way finger k can close and keep the one that goes round the rod."""
    S_=g(np.array([-9,-3,3,9.])); A_=g(np.arange(-5,92,6.)); B_=g(np.arange(5,106,6.)); best=(1e9,None); d_=PT[k]
    nm=[f'{b}{k}' for b in CH[k]]; X=[HV[PAD[n]] for n in nm]
    for s_ in S_:
        for x in A_:
            A=tr(rot(N,s_)@rot(AX[k],x),d_[0]); Q=X[0]@A[:3,:3].T+A[:3,3]-p; g0=np.linalg.norm(Q-np.outer(Q@a,a),axis=1).min()-r
            if g0<-.003: continue
            for y in B_:
                M=A@tr(rot(AX[k],y),d_[1]); Q=X[1]@M[:3,:3].T+M[:3,3]-p; g1=np.linalg.norm(Q-np.outer(Q@a,a),axis=1).min()-r
                if g1<-.003: continue
                L=M@tr(rot(AX[k],.6*y),d_[2]); Q=X[2]@L[:3,:3].T+L[:3,3]-p; g2=np.linalg.norm(Q-np.outer(Q@a,a),axis=1).min()-r
                if g2<-.003: continue
                t=(L@np.r_[d_[3],1])[:3]-p; t=t-a*(t@a); c=(np.array([g0*.4,g1,g2])*1000)@(np.array([g0*.4,g1,g2])*1000)+(max(0,.016-t@N)*600)**2+abs(s_)*20+(x-1.0)**2*3
                if c<best[0]: best=(c,(s_,x,y,0))
    return best
def bar_at(al,r=.020):
    best=(1e9,)
    for along in (.054,.062,.070,.078):
        for tilt in (-.12,.05,.2):
            a=nrm(axisbar(al)+N*tilt); q0=HV[PAD['palm']]-(K0+H_*along); q0=q0-np.outer(q0@a,a); n=nrm(N-a*(N@a)); lo_,hi_=0,.08
            for _ in range(20): m=(lo_+hi_)/2; lo_,hi_=(m,hi_) if np.linalg.norm(q0-n*m,axis=1).min()<r else (lo_,m)
            p=K0+H_*along+n*hi_; W_=[wrap(k,p,a,r) for k in range(2,6)]; c=sum(w[0] for w in W_)+(tilt/.2)**2*4
            if c<best[0]: best=(c,along,tilt,p,a,[w[1] for w in W_])
    c,along,tilt,p,a,f=best; dp_=((p-K0-H_*along)@N)-r; R=None; rs=np.random.RandomState(0)
    for i in range(5):
        t=(rs.rand(5)*.8+.1)*(HI-LO)+LO if i else np.array([.2,.3,.2,0,0]); w=np.r_[al,along,min(.034,max(.001,dp_)),tilt,np.ravel(f),t]; Q=bargrip(al0=al,warm=w)
        if R is None or Q[2]<R[2]: R=Q
    print('al',al,'wrap cost',[round(wrap(k,p,a,r)[0],1) for k in range(2,6)],'along',along,'tilt',tilt,'deep',round(dp_,3)); return R
def run(f): o,q,c,M,x=bar_at(.65) if f=='bar_' else globals()[f](); o.pop('f'); return o,q,c,M,x
if __name__=='__main__':
    from multiprocessing import Pool; o={}; t=time.time()
    with Pool(2) as P: R=[P.apply_async(run,(f,)) for f in ('bar_','knobgrip')]; R=[r.get() for r in R]
    for nm,(ob,q,c,M,x) in zip(('bar','knob'),R):
        o[nm]={k:v for k,v in ob.items()}; o[nm]['q']=q; sd=dist_bar(ob['p'],ob['a'],*ob['sd'][1:]) if nm=='bar' else dist_egg(ob['p'],ob['a'],*ob['sd'][1:]); print(nm,round(c,1),round(time.time()-t),'s',x.round(3),{k:np.degrees(v).round().tolist() for k,v in q.items()}); print('  gap mm',{n:round(float(sd(X).min())*1000,1) for n,X in zip(PAD,pads(list(PAD),M))}); print('  clash',(clash(M)*1000).max().round(1),'inside',inside(M))
    pickle.dump(o,open('grips2.pkl','wb'))
