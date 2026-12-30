"""The detailed hand: fine mesh, creases, knuckle folds, tendons, veins, separate nails, skin colour. Poses with the hand; folds open and close with the joints."""
from hand2 import *
import scipy.sparse as sp, os, trimesh
from scipy.ndimage import gaussian_filter
def cc(F,n):
    """One Catmull-Clark step as a matrix, so positions and weights go through the same step."""
    m=len(F); E=np.sort(np.stack([F,np.roll(F,-1,1)],2).reshape(-1,2),1); ue,ie,ct=np.unique(E,axis=0,return_inverse=True,return_counts=True); ie=ie.ravel(); ne=len(ue); fi=np.repeat(np.arange(m),4)
    Fp=sp.csr_matrix((np.full(4*m,.25),(fi,F.ravel())),(m,n)); A=sp.csr_matrix((np.ones(4*m),(ie,fi)),(ne,m)); V=sp.csr_matrix((np.ones(2*ne),(np.repeat(np.arange(ne),2),ue.ravel())),(ne,n)); b=ct==1
    Ep=sp.diags(np.where(b,.5,.25))@V+sp.diags(np.where(b,0,.25))@(A@Fp)
    val=np.bincount(ue.ravel(),minlength=n); bd=np.zeros(n,bool); bd[ue[b].ravel()]=True; VF=sp.csr_matrix((np.ones(4*m),(F.ravel(),fi)),(n,m)); nf=np.asarray(VF.sum(1)).ravel(); VV=V.T@V; VV=VV-sp.diags(VV.diagonal()); inv=1/np.maximum(val,1)
    Vi=sp.diags(np.where(bd,0,inv/np.maximum(nf,1)))@VF@Fp+sp.diags(np.where(bd,0,inv*inv))@VV+sp.diags(np.where(bd,0,(val-2)*inv)); Eb=V[b]; Vb=Eb.T@Eb; Vb=Vb-sp.diags(Vb.diagonal()); Vp=Vi+sp.diags(np.where(bd,.75,0))+sp.diags(np.where(bd,.125,0))@Vb
    e=ie.reshape(-1,4)+n; c=np.arange(m)+n+ne; Q=np.stack([F,e,np.repeat(c[:,None],4,1),np.roll(e,1,1)],2).reshape(-1,4); return sp.vstack([Vp,Ep,Fp]).tocsr(),Q
def refine(lv):
    V,W,F=HV,HW,HF
    for _ in range(lv): S,F=cc(F,len(V)); V,W=S@V,S@W
    return V,W/W.sum(1,keepdims=True),F
def normals(V,F):
    n=np.cross(V[F[:,2]]-V[F[:,0]],V[F[:,3]]-V[F[:,1]]); o=np.stack([np.bincount(F.ravel(),np.repeat(n[:,i],4),len(V)) for i in range(3)],1); return o/np.maximum(np.linalg.norm(o,axis=1,keepdims=True),1e-12)
def bump(x,s): return np.exp(-(x/s)**2)
def sm(a,b,x): t=np.clip((x-a)/(b-a),0,1); return t*t*(3-2*t)
def wob(P,f,seed):
    r=np.random.RandomState(seed); o=0
    for i in range(6): d=nrm(r.randn(3))*f*(1.7**(i%3)); o=o+np.sin(P@d+r.rand()*6.28)/(1.5**(i%3))
    return o/3.2
def poly(P2,pts,n=80):
    from scipy.interpolate import CubicSpline
    pts=np.array(pts,float); s=np.r_[0,np.cumsum(np.linalg.norm(np.diff(pts,axis=0),axis=1))]; t=np.linspace(0,s[-1],n); C=CubicSpline(s,pts)(t); d,i=cKDTree(C).query(P2,distance_upper_bound=.014); return np.where(np.isfinite(d),d,1.),np.minimum(i,n-1)/(n-1)
from scipy.spatial import cKDTree
def layout(V,W,F,n=None):
    """Every fold as a separate layer (height in metres, colour weights) in the resting hand."""
    n=normals(V,F) if n is None else n; q=V-K0; x,y,z=q@RA,q@H_,q@N; back=sm(-.05,.45,-(n@N)); palm=sm(.0,.55,n@N); hand=W[:,SEGH.index('hand')]; L={}; red=np.zeros(len(V)); dark=np.zeros(len(V)); vein=np.zeros(len(V))
    own={k:sum(W[:,SEGH.index(f'{b}{k}')] for b in CH[k]) for k in range(1,6)}
    for k in range(1,6):
        rng=np.random.RandomState(k); js=[(1,'p')] + [(2,'d')] 
        if k==1: js=[(1,'p'),(2,'d')]
        for i,nm in js:
            c=PT[k][i]; d1,d2=nrm(PT[k][i]-PT[k][i-1]),nrm(PT[k][i+1]-PT[k][i]); d=nrm(d1+d2); b=TB if k==1 else -N; b=nrm(b-d*(b@d)); s=np.cross(b,d); r=RAD[CH[k][i-1],k] if not(k==1 and i==1) else .013; u=V-c; a=u@d; e=u@s; th=(n@b); near=sm(.35,.75,own[k])*(np.linalg.norm(u-np.outer(a,d),axis=1)<r*2.2); cur=e*e/(r*2.2)
            big=(i==1 and k>1) or (k==1 and i==2); D_=sm(.0,.6,th)*near; h=0; nl=9 if big else 6; w0=.0085 if big else .005
            for j,o_ in enumerate(np.linspace(-1,1,nl)):
                off=o_*w0+rng.randn()*.0004; arch=(cur*(1.5*o_)+wob(V,420,k*20+j)*.0006+e*rng.randn()*.10); g_=(1-.55*o_*o_)*(.7+.5*rng.rand()); h=h-bump(a-off-arch,.00042+.00012*rng.rand())*g_*bump(e,r*(.95-.35*abs(o_)))
            L['folds',k,i]=D_*(h*.00052+.00055*bump(a,w0*.75)*bump(e,r*.8)); red+=D_*bump(a,w0*1.15)*bump(e,r)*(.8 if big else .5); dark+=D_*np.clip(-h,0,1)*.45
            P_=sm(.0,.5,-th)*near; g_=0; offs=(-.0013,.0014) if big and k>1 else (0,.0024)
            for j,o_ in enumerate(offs): g_=g_+bump(a-o_-wob(V,260,k*31+j+i)*.0006,.00055)*(1,.55)[j if not(big and k>1) else 0]
            L['crease',k,i]=-P_*g_*.0008; dark+=P_*np.clip(g_,0,1)*.6
        if k>1:                                             # crease where the finger meets the palm
            d=nrm(PT[k][1]-PT[k][0]); c=PT[k][0]+d*np.linalg.norm(PT[k][1]-PT[k][0])*.42; u=V-c; a=u@d; r=RAD['pp',k]; P_=sm(.1,.6,n@N)*sm(.3,.7,own[k])*(np.abs(u@RA)<r*1.25); g_=bump(a-wob(V,240,k+77)*.0006,.0006)+.5*bump(a-.0022-wob(V,240,k+78)*.0006,.0005); L['base',k,0]=-P_*g_*.0008; dark+=P_*np.clip(g_,0,1)*.6
        c=PT[k][3]; tipd=np.linalg.norm(V-c,axis=1); red+=.5*bump(tipd,.012)*own[k]
    kn={k:PT[k][0]-K0 for k in range(2,6)}; H2=np.c_[x,y]; ln=np.linalg.norm
    xs={k:(kn[k]@RA,kn[k]@H_) for k in kn}; A,B=xs[2],xs[5]; Y=A[1]
    curves={'heart':[(B[0]-.010,B[1]-.010),(xs[4][0],xs[4][1]-.017),(xs[3][0]+.001,xs[3][1]-.012),((A[0]+xs[3][0])/2,Y+.001)],'head':[(A[0]+.012,Y-.020),(xs[3][0]+.004,Y-.030),(xs[4][0]+.002,Y-.041),(B[0]-.004,Y-.056)],'life':[(A[0]+.012,Y-.021),(xs[3][0]+.006,Y-.036),(xs[3][0]-.002,Y-.058),(xs[3][0]+.003,Y-.078)],'fate':[(xs[3][0]-.006,Y-.066),(xs[3][0]-.005,Y-.045),(xs[3][0]-.003,Y-.026)]}
    hp=palm*sm(.25,.6,hand+W[:,2])
    for i,(nm,c) in enumerate(curves.items()): P2=H2+np.c_[wob(V,130,i+5),wob(V,130,i+9)]*.0011; d,t=poly(P2,c); g_=bump(d,.00075)*sm(0,.12,t)*sm(0,.2,1-t)*(1,.95,1,.4)[i]; L['palm',i]=-hp*g_*.0007; dark+=hp*g_*.42
    for i in range(16):
        r=np.random.RandomState(100+i); p0=np.array([r.uniform(B[0],A[0]),r.uniform(Y-.075,Y-.012)]); a=r.uniform(-.9,.9)+(1.57 if i%2 else 0); e=np.array([np.cos(a),np.sin(a)])*r.uniform(.006,.013); d,t=poly(H2+np.c_[wob(V,200,i),wob(V,200,i+40)]*.0009,[p0-e,p0+e*.1+r.randn(2)*.001,p0+e]); g_=bump(d,.0004)*np.sin(np.pi*t); L['fine',i]=-hp*g_*.00035; dark+=hp*g_*.18
    for j,(yy,s) in enumerate(((-.003,1),(-.009,.7),(.003,.4))): g_=bump(y-yy-x*x*(-6)-wob(V,120,j+60)*.0012,.0006)*sm(-.030,-.018,x)*sm(-.034,-.020,-x); w_=sm(0,.5,n@N); L['wristp',j]=-w_*g_*.0003*s; dark+=w_*g_*.2*s
    for j,yy in enumerate((.001,.006,-.005)): w_=sm(0,.5,-(n@N)); g_=bump(y-yy-wob(V,150,j+70)*.0015,.0007); L['wristb',j]=-w_*g_*.00012; dark+=w_*g_*.04
    hb=back*sm(.35,.8,hand+W[:,0])
    for k in range(2,6):
        c=[(.002+(k-3.4)*-.0035,-.010),(xs[k][0]*.55,Y*.42),(xs[k][0]*.93,xs[k][1]-.012),(xs[k][0],xs[k][1])]; d,t=poly(H2,c); L['tendon',k]=back*sm(.3,.7,hand+own[k])*(bump(d,.0026)*.0009-bump(d-.0056,.0030)*.00025)*sm(0,.25,t)*(1,1.1,.95,.8)[k-2]
        u=V-PT[k][0]; L['knuckle',k]=back*(bump(np.hypot(u@RA,u@H_+.001),.0075)*.0013); red+=back*bump(np.hypot(u@RA,u@H_),.009)*.85
        if k<5: m=(PT[k][0]+PT[k+1][0])/2-H_*.004; u=V-m; L['valley',k]=-back*bump(u@RA,.0040)*bump(u@H_,.011)*.0011
    X=lambda a,b:(xs[a][0]*(1-b)+xs[min(a+1,5)][0]*b)
    vs=[[(X(4,.5),Y-.010),(X(4,.35),Y-.030),(X(4,.2),Y-.050),(X(4,.6),Y-.072),(X(4,.9),Y-.105)],[(X(3,.5),Y-.012),(X(3,.65),Y-.028),(X(4,.1),Y-.043),(X(4,.2),Y-.050)],[(X(2,.5),Y-.014),(X(2,.45),Y-.034),(X(2,.75),Y-.052),(X(3,.2),Y-.070),(X(2,.6),Y-.100)],[(X(3,.65),Y-.028),(X(3,.2),Y-.040),(X(2,.75),Y-.052)],[(A[0]+.012,Y-.040),(X(2,.1),Y-.060),(X(2,.3),Y-.082),(X(2,.0),Y-.115)]]
    for i,c in enumerate(vs): d,t=poly(H2+np.c_[wob(V,110,i+80),wob(V,110,i+90)]*.0016,c); fade=sm(0,.35,t)*sm(0,.35,1-t)*(.55+.45*wob(V,60,i+30)); g_=bump(d,.0017)*fade; L['vein',i]=hb*g_*.0008; vein=np.maximum(vein,hb*bump(d,.0030)*fade)
    th=W[:,2]*palm; red+=.35*th*bump(ln(q-(PT[1][0]*.4+PT[1][1]*.6-K0),axis=1),.02)+.3*palm*bump(np.hypot(x-B[0],y-Y+.045),.018)
    return n,L,dict(red=np.clip(red,0,1),dark=np.clip(dark,0,1),vein=vein,palm=palm*sm(-.012,.008,y)+(1-sm(-.012,.008,y))*0,x=x,y=y)
def bedfaces(fs,c,nn,ar,tip,t,b,back):
    """The model already has a bed for each nail: broad faces ringed by narrow ones."""
    u=c-(tip-t*back); lat=ln(u-np.outer(u@b,b)); lat=np.where(nn@b>.5,lat,9); s0=int(lat.argmin()); got={s0}; go=[s0]; es=[{tuple(sorted((f[i],f[(i+1)%4]))) for i in range(4)} for f in fs]
    while go:
        a=go.pop()
        for j in range(len(fs)):
            if j not in got and es[a]&es[j] and ar[j]>.42*ar[s0] and nn[j]@nn[s0]>.75 and abs((c[j]-tip)@t+back)<back*.95: got.add(j); go.append(j)
    m=np.zeros(len(fs),bool); m[list(got)]=True; return m
def nails(M):
    """Five plates, each fitted to its own nail bed: (verts, faces, colour)."""
    o=[]
    for k in range(1,6):
        t=td[2] if k==1 else nrm(PT[k][3]-PT[k][2]); b=TB if k==1 else -N; b=nrm(b-t*(b@t)); fs=HF[(HW[HF].argmax(2)==SEGH.index(f'dp{k}')).all(1)]; c=HV[fs].mean(1); nn=np.cross(HV[fs[:,2]]-HV[fs[:,0]],HV[fs[:,3]]-HV[fs[:,1]]); ar=ln(nn); nn/=ar[:,None]; m=bedfaces(fs,c,nn,ar,PT[k][3],t,b,.009 if k==1 else .0072)
        P=HV[np.unique(fs[m])]; ct=P.mean(0); nb=nrm((nn[m]*ar[m,None]).sum(0)); tt=nrm(t-nb*(t@nb)); s=np.cross(nb,tt); u=(P-ct)@s; v=(P-ct)@tt; hw=(u.max()-u.min())/2*1.03; u0=(u.max()+u.min())/2; v0,v1=v.min()-.0004,v.max()+.0002; low=np.median((P-ct)@nb)
        R=hw*1.25; nu,nv=33,45; U,VV=np.meshgrid(np.linspace(-1,1,nu),np.linspace(0,1,nv)); base=1-np.abs(U)**2.4*.30; len_=v0+(v1-v0)*((1-(1-np.abs(U)**2.2*.22))+VV*(1-np.abs(U)**2.2*.22-(np.abs(U)**2.6)*.22)); X=U*hw*(.93+.07*np.sin(np.pi*np.clip(VV,0,1)))
        h=np.sqrt(np.maximum(R*R-X*X,0))-R; ridge=.000025*np.sin(U*34+k)*(1-VV*.3); lon=-.0009*(VV-.45)**2*1.6; Z=low+.00100+h*.85+lon+ridge-.0007*(1-sm(0,.10,VV))
        G=ct+s*(u0+X[...,None])+tt*len_[...,None]+nb*Z[...,None]; V=G.reshape(-1,3); i=np.arange(nu*nv).reshape(nv,nu); F=np.stack([i[:-1,:-1],i[:-1,1:],i[1:,1:],i[1:,:-1]],-1).reshape(-1,4); fn=np.cross(V[F[0,2]]-V[F[0,0]],V[F[0,3]]-V[F[0,1]]); F=F if fn@nb>0 else F[:,::-1]
        lun=1-sm(.75,1.0,np.hypot(U/.62,(VV-.02)/.24)); free=sm(.90,.93,VV+.02*np.abs(U)**2); C=np.array([.58,.30,.225])*np.ones((*U.shape,1)); C=C*(1-lun[...,None]*.6)+np.array([.68,.50,.42])*lun[...,None]*.6; C=C*(1-free[...,None])+np.array([.72,.58,.46])*free[...,None]
        A=M[f'dp{k}']; o.append((V@A[:3,:3].T+A[:3,3],F,C.reshape(-1,3)))
        BED[k]=(ct+s*u0,s,tt,nb,hw,v0,v1,low)
    return o
ln=lambda a,axis=1:np.linalg.norm(a,axis=axis)
BED={}
def quat(m):
    q=np.array([[m[0,0]-m[1,1]-m[2,2],0,0,0],[m[0,1]+m[1,0],m[1,1]-m[0,0]-m[2,2],0,0],[m[0,2]+m[2,0],m[1,2]+m[2,1],m[2,2]-m[0,0]-m[1,1],0],[m[2,1]-m[1,2],m[0,2]-m[2,0],m[1,0]-m[0,1],m[0,0]+m[1,1]+m[2,2]]])/3; w,v=np.linalg.eigh(q); return v[[3,0,1,2],np.argmax(w)]
PARH={'hand':'radius','mc1':'hand','pp1':'mc1','dp1':'pp1',**{f'pp{k}':'hand' for k in range(2,6)},**{f'mp{k}':f'pp{k}' for k in range(2,6)},**{f'dp{k}':f'mp{k}' for k in range(2,6)}}
def dq(V,W,M,mix=.75):
    Q={}
    for s in SEGH: q=quat(M[s][:3,:3]); Q[s]=-q if s in PARH and q@Q[PARH[s]]<0 else q
    q0=np.stack([Q[s] for s in SEGH]); t=np.stack([M[s][:3,3] for s in SEGH]); w0,v0=q0[:,0],q0[:,1:]; qe=np.c_[-(t*v0).sum(1),t*w0[:,None]+np.cross(t,v0)]/2; b=W@q0; e=W@qe; L=ln(b)[:,None]; b=b/L; e=e/L; c,u=b[:,:1],b[:,1:]; p=V+2*np.cross(u,np.cross(u,V)+c*V)+2*(c*e[:,1:]-e[:,:1]*u+np.cross(u,e[:,1:]))
    A=np.stack([M[s] for s in SEGH]); l=np.einsum('ns,sab,nb->na',W,A[:,:3],np.c_[V,np.ones(len(V))]); return p*mix+l*(1-mix)
_c={}
def fine(lv=4):
    fn=f'hand{lv}.pkl'
    if lv in _c: return _c[lv]
    if not os.path.exists(fn): V,W,F=refine(lv); pickle.dump((V,W,F,*layout(V,W,F)),open(fn,'wb'),4)
    _c[lv]=pickle.load(open(fn,'rb')); return _c[lv]
def posed(q,M,lv=4,V=None):
    """M: seg -> 4x4. Returns verts, faces, colour (0..1 linear), nails."""
    V0,W,F,n0_,L,C=fine(lv); X=dq(V0 if V is None else V,W,M); n=normals(X,F); nl=nails(M); h=np.zeros(len(X))
    for key,l in L.items():
        w=1.
        if key[0] in('folds','crease'): k,i=key[1:]; fl=np.degrees(q[k][i] if k>1 else q[1][2+i]); w=(1-.72*sm(15,75,fl)) if key[0]=='folds' else 1+.5*sm(10,60,fl)
        if key[0]=='knuckle': w=.35+.9*sm(5,60,np.degrees(q[key[1]][1]))
        if key[0]=='tendon': w=1.15-.35*sm(20,70,np.degrees(q[key[1]][1]))
        h+=l*w
    for k,(ct,s,tt,nb,hw,v0,v1,low) in BED.items():            # the skin rises into a small wall around each nail
        u=V0-ct; a,b_=u@s,u@tt; m=(W[:,SEGH.index(f'dp{k}')]>.6)&(n0_@nb>-.1); e=np.maximum(np.abs(a)/hw,np.abs((b_-(v0+v1)/2)/((v1-v0)/2))); r=(e-1)*hw; h+=m*(b_<v1-.0015)*bump(r-.0011,.0009)*.00035; C['red'][m]=np.maximum(C['red'][m],.45*bump(r[m]-.001,.0015))
    h+=wob(V0,900,3)*.00004+wob(V0,330,4)*.00007
    X=X+n*h[:,None]; base=np.array([.40,.205,.128]); pal=np.array([.52,.285,.200]); redc=np.array([.47,.165,.108]); mot=(wob(V0,95,11)*.5+wob(V0,260,12)*.5)[:,None]; c=base*(1-C['palm'][:,None])+pal*C['palm'][:,None]; r=C['red'][:,None]*.55; c=c*(1-r)+redc*r; c=c*(1+.13*mot*np.array([.5,1,1.1])); c=c*(1-C['vein'][:,None]*np.array([.22,.08,.0])); c=c*(1-C['dark'][:,None]*np.array([.30,.42,.45])); return X,F,np.clip(c,0,1),nl
