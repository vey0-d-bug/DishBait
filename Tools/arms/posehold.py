"""Both arms on the rod: where the hands go, how the elbows hang, and what every joint reads."""
from hands import *
from armik import ache
GR=pickle.load(open('grips.pkl','rb')); SEATZ=.36
BUTT={15:(-.10,-.42,.06),43:(-.10,-.58,.13),78:(-.10,-.66,.27)}
def butt(l): return np.array([np.interp(l,list(BUTT),[b[i] for b in BUTT.values()]) for i in range(3)])
def rodR(lift): z=np.array([0,np.sin(R(lift)),np.cos(R(lift))]); x=np.array([1.,0,0]); return np.stack([x,np.cross(z,x),z],1)
def score(a): 
    q=dict(elbow=a['elbow'],twist=a['twist'],flex=a['flex'],dev=a['dev'],over=a['over'],up=np.array([0,-1.,0]),E=np.array([1.,-1.,0]),S=np.array([1.,0,0])); return ache(q)
MIR=np.array([-1,1,1])
def solve_left(lift,s=.47,x0=None):
    sh=np.array([.01,0,np.interp(lift,[15,43,78],[.055,.04,.015])])   # the shoulder blade slides forward with the reach
    B,Q=butt(lift),rodR(lift); p,a,q=GR['bar']; P=B+Q[:,2]*s; z=Q[:,2]
    ref=nrm(np.array([0,1.,0])-z*z[1]); n0p=nrm(n0-a*(n0@a)); L=frame(a,n0p)
    def at(v): Rw=frame(z,rot3(ref,z,v[0]))@L.T; W=P-Rw@(p-W0); return arm(W,Rw@h0,Rw@n0,v[1],sh)
    best=None
    for s0 in ([x0] if x0 is not None else [(1.6,.3),(-1.6,.3),(.6,.3),(3.,.3)]):
        r=minimize(lambda v:score(at(v)[2])+3*max(0,-v[1]-.0)**2+2*max(0,v[1]-.8)**2+.15*(v[1]-.35)**2*4,s0,method='Nelder-Mead',options=dict(maxfev=90,xatol=.004,fatol=.003)); best=r if best is None or r.fun<best.fun else best
    return at(best.x),q,best.x,best.fun
def solve_right(lift,t,x0=None):
    B,Q=butt(lift),rodR(lift); p,a,q=GR['knob']; c=B+Q@np.array([0,.0585,SEATZ])+Q[:,0]*.0435; k=c+Q[:,0]*(.032)+(Q[:,1]*np.cos(t)-Q[:,2]*np.sin(t))*.062; kl=k*MIR; ax=nrm(-Q[:,0]*MIR)
    def at(v):
        h=np.array([np.sin(v[0])*np.cos(v[1]),np.sin(v[1]),np.cos(v[0])*np.cos(v[1])]); e=nrm(np.cross([0,1.,0],h)); n=rot3(np.cross(h,e),h,v[2]); Rw=frame(h,n)@frame(h0,n0).T; W=kl-Rw@(p-W0); return Rw,arm(W,h,n,v[3])
    def f(v): Rw,o=at(v); W=o[1]['hand']; clear=max(0,.0-(kl[0]-(-.0))); return score(o[2])+25*max(0,.2-v[3])**2+2*max(0,v[3]-.8)**2+.6*(v[3]-.35)**2+1.5*(1-abs((Rw@a)@ax))
    best=None
    for s0 in ([x0] if x0 is not None else [(.5,.2,r_,.35) for r_ in (-1.5,0,1.5,3)]):
        r=minimize(f,s0,method='Nelder-Mead',options=dict(maxfev=170,xatol=.004,fatol=.003)); best=r if best is None or r.fun<best.fun else best
    return at(best.x)[1],q,best.x,best.fun
def full(o,q): G,M,ang=o; M=dict(M); M.update(fingers(M['hand'],q)); return G,M,ang
if __name__=='__main__':
    from multiprocessing import Pool; f=lambda a:{k:np.round(v,2).tolist() for k,v in a.items()}
    with Pool(4) as Po:
        L=[Po.apply_async(solve_left,(l,)) for l in (15,43,78)]; Rr=[[Po.apply_async(solve_right,(l,t)) for t in (0,1.57,3.14,4.71)] for l in (15,43,78)]; res={}
        for l,a,rs in zip((15,43,78),L,Rr):
            o,q,x,c=a.get(); print(l,'L',round(c,2),f(o[2]),x.round(2)); res[l,'L']=(o,q)
            for t,b in zip((0,90,180,270),rs): o,q,x,c=b.get(); print('  R',t,round(c,2),f(o[2]),x.round(2)); res[l,t]=(o,q)
    pickle.dump(res,open('poses.pkl','wb'))
