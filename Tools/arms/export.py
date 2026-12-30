"""The hands, nails and sleeves as moving meshes for the game: bones as in ArmSolver.Pose, four weights a point, and shapes that put back what plain bone skinning loses."""
import sys, struct; from scipy.ndimage import gaussian_filter1d, maximum_filter; import sleeves as cl
from poses import *; from sculpt import *; from sculpt import normals as qn; import sculpt, join; from join import A_,Ai
from bake import uvs,GEO,weightof,QM,BED,OUT
EXTRA=[('chest','humerus',(S-Wr)*S0,(.25,.5,.75)),('humerus','ulna',(E-Wr)*S0,(.25,.5,.75)),('ulna','radius',(RH-Wr)*S0,(1/3,2/3))]; NAMES=NAMES+['chest']+[f'{a}{i}' for a,_,_,t in EXTRA for i in range(len(t))]; BONE={n:i for i,n in enumerate(NAMES)}; P_=load()
for _p in P_.values(): Q,t=_p['humerus']; r=(S-Wr)*S0; _p['chest']=(np.eye(3),Q@r+t-r)
def between(P):
    """Bones that turn part of the way from one bone to the next, so that no point has to blend two that lie far apart."""
    for a,b,j,ts in EXTRA:
        Qa,Qb=P[a][0],P[b][0]; q=quat(Qa.T@Qb); q=q if q[0]>0 else -q; an=2*np.arccos(np.clip(q[0],-1,1)); ax=q[1:]/max(np.linalg.norm(q[1:]),1e-9); at=Qa@j+P[a][1]
        for i,t in enumerate(ts): R=Qa@rotm(ax,an*t); P[f'{a}{i}']=(R,at-R@j)
for _p in P_.values(): between(_p)
def lie(P):
    """ArmSolver.Lie: bend of the elbow, turn of the forearm, height of the upper arm, in radians."""
    e=quat(P['humerus'][0].T@P['ulna'][0]); t=quat(P['ulna'][0].T@P['radius'][0]); turn=2*np.arctan2(t[1:]@nrm(PA),t[0]); turn=(turn+np.pi)%(2*np.pi)-np.pi; turn-=2*np.pi*(turn>0); return np.array([2*np.arccos(min(1,abs(e[0]))),turn,np.arcsin((P['humerus'][0]@nrm(E-S))[1])])
LIE={k:lie(p) for k,p in P_.items()}
G5=pickle.load(open('grips5.pkl','rb')); lnn=lambda a:np.linalg.norm(a,axis=-1)
SLEEVES=['L_rod15','L_rod29','L_rod43','L_rod60','L_rod78','L_cradle','L_cradlebig','L_jaw56','R_knob43_0','R_knob43_90','R_knob43_180','R_knob78_180','R_owndeep','R_ownup','R_ownaside']
HANDS={'Bar':('L_rod43',('bar',.016)),'Knob':('R_knob43_0',('knob',)),'Belly':('L_8_43',('belly',)),'Tail':('R_8_43',('tail',)),'Flat':('L_7_56',('flat',)),'Jaw':('L_jaw56',('jaw',)),'Spool':('R_ride43',('spool',))}
_c={l.split()[0]:list(map(float,l.split()[1:])) for l in open('poses.txt.fingers')}
for _k,_n in (('belly','L_8_43'),('tail','R_8_43'),('flat','L_7_56'),('jaw','L_jaw56'),('spool','R_ride43')): _f=_c[_n]; G5[_k,]=(None,{1:tuple(_f[:5]),**{d:tuple(_f[5+(d-2)*4:9+(d-2)*4]) for d in range(2,6)}})
def four(W): i=np.argsort(-W,1)[:,:4]; w=np.take_along_axis(W,i,1); return i,w/w.sum(1,keepdims=True)
def blend(P,idx,w): Q=np.stack([P[n][0] for n in NAMES]); t=np.stack([P[n][1] for n in NAMES]); return np.einsum('nk,nkab->nab',w,Q[idx]),np.einsum('nk,nka->na',w,t[idx])
def back(P,idx,w,X,N_):
    """What the resting mesh has to look like for the bones alone to bring it to X."""
    A,t=blend(P,idx,w); B=np.linalg.inv(A); V=np.einsum('nab,nb->na',B,X-t); n=np.einsum('nab,nb->na',B,N_); return V,n/lnn(n)[:,None]
def write(nm,V,N_,U,T,idx,w,shapes,mats=0):
    with open(OUT+nm+'.arm','wb') as f:
        f.write(b'ARM2'); f.write(struct.pack('<iii',len(V),len(T),len(shapes))); [f.write(np.asarray(a,'<f4').tobytes()) for a in(V,N_,U)]; f.write(np.asarray(idx,'<i4').tobytes()); f.write(np.asarray(w,'<f4').tobytes()); f.write(np.asarray(T,'<i4').tobytes())
        for k,(a,b) in shapes.items(): f.write(struct.pack('<i',len(k))); f.write(k.encode()); f.write(np.asarray(LIE.get(k,(0,0,0)),'<f4').tobytes()); f.write(np.asarray(a,'<f4').tobytes()); f.write(np.asarray(b,'<f4').tobytes())
    print(nm,'points',len(V),'triangles',len(T),'shapes',list(shapes))
rest=lambda X:(X-K0)@R_.T                     # hand's own frame -> metres from the wrist
def geo(V,W,F,q):
    n=qn(V,F); return n
def hand():
    V0,W,F4,n0_,L,C=fine(4); E4=join.eased(4); n_=len(HV); D0=(E4-V0)[:n_]; Fi=HF; Adj=sp.csr_matrix((np.ones(8*len(Fi)),(np.r_[Fi.ravel(),np.roll(Fi,-1,1).ravel()],np.r_[np.roll(Fi,-1,1).ravel(),Fi.ravel()])),(n_,n_)); Adj.data[:]=1; k_=np.asarray(Adj.sum(1)).ravel()[:,None]
    for _ in range(2): D0=.5*D0+.5*(Adj@D0)/k_
    for _ in range(4): S_,Fi=cc(Fi,len(D0)); D0=S_@D0      # the way over to the scan's forearm as one smooth surface
    E4=V0+D0;
    # The skin of the forearm follows both of its bones: the share of each comes from the scan, as for the sleeve.
    j=SEGH.index('radius'); sc=weights(E4@A_[:3,:3].T+A_[:3,3]); u=sc[:,SEG.index('ulna')]; r=sc[:,SEG.index('radius')]+sc[:,SEG.index('hand')]; u=u/np.maximum(u+r,1e-6); W=np.c_[W,W[:,j]*u]; W[:,j]*=1-u
    if 'ulna' not in SEGH: SEGH.append('ulna'); sculpt.PARH['ulna']='radius'
    V2,_,F2=refine(2); m=len(V2); names=[BONE[s] for s in SEGH]
    def shaped(X,q): n=qn(X,F4); h=sum(l*weightof(k,q) for k,l in L.items() if k[0] in GEO); X=X+n*(h-.007*sm(.016,.040,-(E4-K0)@H_))[:,None]; return X[:m],qn(X,F4)[:m]
    B,Bn=shaped(E4,QM); V=rest(B); N_=Bn@R_.T; i4,w4=four(W[:m]); idx=np.array(names)[i4]; print('weight dropped by keeping four',(1-np.sort(W[:m],1)[:,-4:].sum(1)).max().round(3)); 
    def target(P,q):
        G,M=scanM(P); C_=chain(q); C_['radius'],C_['ulna']=[np.linalg.inv(M['hand']@A_)@M[b]@A_ for b in('radius','ulna')]; X,n=shaped(sculpt.dq(E4,W,C_),q); Q,t=P['hand']; return rest(X)@Q.T+t,n@R_.T@Q.T
    sh={}
    for k,(p,g_) in HANDS.items(): X,n=target(P_[p],G5[g_][1]); v,nn=back(P_[p],idx,w4,X,n); sh[k]=(v-V,nn-N_); print(k,'largest correction mm',(lnn(v-V).max()*1000).round(1))
    # how far off the shapes are for grips they were not made for
    for p,g_,s in (('R_ownaside',('bar',.020),'Bar'),('L_rod15',('bar',.016),'Bar'),('L_rod78',('bar',.016),'Bar'),('R_knob43_180',('knob',),'Knob')):
        X,n=target(P_[p],G5[g_][1]); PP=dict(P_[p]); C_=chain(G5[g_][1]); Q,t=PP['hand']
        for nm in NAMES[4:19]: A=C_[nm]; r=R_@A[:3,:3]@R_.T; tt=R_@(A[:3,:3]@K0+A[:3,3]-K0); PP[nm]=(Q@r,Q@tt+t)
        A,t=blend(PP,idx,w4); Y=np.einsum('nab,nb->na',A,V+sh[s][0])+t; e=lnn(X-Y)*1000; print('  check',p,'mean %.2f worst %.2f mm'%(e.mean(),e.max()))
    U=uvs(2); keep=(((V@R_)@H_)[F2]>-.048).any(1); F2,U=F2[keep],U[keep]; flat=F2.ravel(); uu=U.reshape(-1,2); key=np.c_[flat,np.round(uu*1e6).astype(int)]; k,first,inv=np.unique(key,axis=0,return_index=True,return_inverse=True); inv=inv.ravel(); o=k[:,0]; Q4=inv.reshape(-1,4); T=np.r_[Q4[:,[0,1,2]],Q4[:,[0,2,3]]]
    return V[o],N_[o],uu[first],T,idx[o],w4[o],{a:(b[o],c[o]) for a,(b,c) in sh.items()}
def nailmesh():
    v,n,u,t,ix=[],[],[],[],[]; off=0
    for k,(V,F,_) in enumerate(nails(chain(FREE)),1):
        nu,nv=33,45; N_=qn(V,F); X,Y=np.meshgrid(np.linspace(-1,1,nu),np.linspace(0,1,nv)); uu=np.c_[(k-1+.5+X.ravel()*.48)/5,Y.ravel()*.98+.01]; g_=np.arange(nu*nv).reshape(nv,nu); rim=np.r_[g_[0],g_[1:,-1],g_[-1,-2::-1],g_[-2:0,0]]; c=V.mean(0); out=V[rim]-c; out=out-N_[rim]*(out*N_[rim]).sum(1)[:,None]; out/=lnn(out)[:,None]
        a=nrm_(N_[rim]+out); lo_=V[rim]-N_[rim]*.0006+out*.00005; X_=np.r_[V,V[rim]+out*.00005,lo_]; nn=np.r_[N_,a,out]; uv=np.r_[uu,uu[rim],uu[rim]]; r=len(rim); i=np.arange(r); j=(i+1)%r; p=len(V); q=np.stack([p+i,p+j,p+r+j,p+r+i],1); T=np.r_[F[:,[0,1,2]],F[:,[0,2,3]]]; s=np.r_[q[:,[0,1,2]],q[:,[0,2,3]]]; fn=np.cross(X_[s[:,1]]-X_[s[:,0]],X_[s[:,2]]-X_[s[:,0]]); s=np.where(((fn*nn[s[:,0]]).sum(1)<0)[:,None],s[:,::-1],s)
        v.append(rest(X_)); n.append(nn@R_.T); u.append(uv); t.append(np.r_[T,s]+off); ix.append(np.full(len(X_),BONE[f'dp{k}'])); off+=len(X_)
    v,n,u,t,ix=map(np.concatenate,(v,n,u,t,ix)); idx=np.zeros((len(v),4),int); idx[:,0]=ix; w=np.zeros((len(v),4)); w[:,0]=1; return v,n,u,t,idx,w,{}
nrm_=lambda a:a/lnn(a)[:,None]
CAP=20
def shoulder(X,joint):
    """The shirt from the end of the sleeve over the shoulder, closed behind the player's eye. X is a sleeve, joint its shoulder joint. Without this the player looks into an open sleeve when they look far down."""
    g=X.reshape(-1,NA2,3).copy(); c=40; soft=gaussian_filter1d(gaussian_filter1d(g,15,axis=1,mode='wrap'),7,axis=0,mode='nearest'); k=np.clip((c+40-np.arange(len(g)))/36,0,1); k=(k*k*(3-2*k))[:,None,None]; g=g*(1-k)+soft*k   # the pinned end of the cloth is crumpled: calm it, and start a little below it
    a=g[c]; go=nrm_(gaussian_filter1d(a-g[c+14],9,axis=0,mode='wrap')); at=joint-np.array([-.168,-.19,-.085]); m=a.mean(0); u=a-m; an=np.arctan2(u[:,2],-u[:,0])   # 0 on the outside of the arm, a quarter turn at the front
    end=np.stack([-.075-.006*np.cos(an),-.205+.012*np.cos(an),-.17+.012*np.sin(an)],1)+at; t=np.linspace(0,1,CAP+c+1)[1:,None,None]; far=lnn(end-a)[:,None]
    h=(2*t**3-3*t**2+1)*a+(t**3-2*t**2+t)*go*far*.45+(-2*t**3+3*t**2)*end+(t**3-t**2)*np.array([.5,0,-.6])*far*.5; return np.r_[h[::-1],g[c:]].reshape(-1,3)
NA2,NL2=cl.NA*2,cl.NL*2-1
def calm(X,n=14):
    """Takes the zigzag of single threads out of a simulated sleeve and leaves its folds (Taubin's filter), then doubles the rows both ways with smooth curves."""
    X=X.reshape(cl.NL,cl.NA,-1).copy()
    def lap(Y): up,dn=np.r_[Y[:1],Y[:-1]],np.r_[Y[1:],Y[-1:]]; L=(up+dn+np.roll(Y,1,1)+np.roll(Y,-1,1))/4-Y; L[0]=(np.roll(Y,1,1)+np.roll(Y,-1,1))[0]/2-Y[0]; L[-1]=(np.roll(Y,1,1)+np.roll(Y,-1,1))[-1]/2-Y[-1]; return L
    for _ in range(n): X=X+.55*lap(X); X=X-.58*lap(X)
    return double(X)
def double(X):
    from scipy.interpolate import CubicSpline
    X=X.reshape(cl.NL,cl.NA,-1); X=CubicSpline(np.arange(cl.NL),X,axis=0)(np.arange(NL2)/2); Y=np.concatenate([X,X[:,:1]],1); return CubicSpline(np.arange(cl.NA+1),Y,axis=1,bc_type='periodic')(np.arange(NA2)/2).reshape(NL2*NA2,-1)
def sleeve(H):
    v,F,f=cl.pattern(); v=double(v); f=np.repeat(np.interp(np.arange(NL2)/2,np.arange(cl.NL),f.reshape(cl.NL,-1)[:,0]),NA2); NA,NL=NA2,NL2; F=np.array([(i*NA+j,i*NA+(j+1)%NA,(i+1)*NA+(j+1)%NA,(i+1)*NA+j) for i in range(NL-1) for j in range(NA)]); W=weights(v); g_=np.zeros((len(v),len(NAMES))); s=lambda n:W[:,SEG.index(n)]; fo=s('ulna')+(1-s('torso')-s('humerus')-s('ulna'))
    chainb=['chest','chest0','chest1','chest2','humerus','humerus0','humerus1','humerus2','ulna','ulna0','ulna1','radius']; at=np.array([0,.25,.5,.75,1,1.25,1.5,1.75,2,2+1/3,2+2/3,3]); p=s('humerus')+2*s('ulna')+3*(fo-s('ulna')); i=np.clip(np.searchsorted(at,p,'right')-1,0,10); t_=(p-at[i])/(at[i+1]-at[i]); b_=np.array([BONE[x] for x in chainb]); g_[np.arange(len(v)),b_[i]]=1-t_; g_[np.arange(len(v)),b_[i+1]]=t_; idx,w=four(np.maximum(g_,0)); R0=(v-Wr)*S0; hv,hn,hi,hw,hs=H
    n0=qn(R0,F); out=(n0*(R0-R0.reshape(NL,NA,3).mean(1).repeat(NA,0))).sum(1).mean(); fl=1 if out>0 else -1; print('faces',fl)
    band=np.clip((f-.90)/.045,0,1); band=(band*band*(3-2*band))[:,None]; near=np.nonzero(f>.72)[0]
    def settle(P,X,name):
        A,t=blend(P,idx,w); Y=np.einsum('nab,nb->na',A,R0)+t if False else None; G,M=scanM(P); wt=W.copy(); wt[:,SEG.index('radius')]+=wt[:,SEG.index('hand')]; wt[:,SEG.index('hand')]=0; Y=skin(v,wt,G,M); X=X*(1-band)+Y*band
        A,t=blend(P,hi,hw); k='Bar' if name[2:5] in('rod','own') else 'Knob' if 'knob' in name else 'Belly' if 'cradle' in name else 'Bar'; Hx=np.einsum('nab,nb->na',A,hv+hs[k][0])+t; Hn=nrm_(np.einsum('nab,nb->na',A,hn+hs[k][1])); tree=cKDTree(Hx)
        # only the last stretch can touch the hand's own skin: lift the cloth there as one smooth swelling, not point by point
        low=np.nonzero(f>.88)[0]; r_=X.reshape(NL,NA,3); u=r_-r_.mean(1,keepdims=True); u=(u/lnn(u)[...,None]).reshape(-1,3); lift=np.zeros(NL*NA)
        for _ in range(6):
            Y_=X[low]+u[low]*lift[low,None]; d,q=tree.query(Y_); gap=((Y_-Hx[q])*Hn[q]).sum(1); need=np.zeros(NL*NA); need[low]=np.where(d<.02,np.clip(.0034-gap,0,.012),0); need=maximum_filter(need.reshape(NL,NA),(7,9),mode=('nearest','wrap')); need=gaussian_filter1d(gaussian_filter1d(need,5,axis=0,mode='nearest'),6,axis=1,mode='wrap'); lift=np.minimum(lift+need.ravel(),.017)
        X=X+u*lift[:,None]; near=low
        d,q=tree.query(X[near]); c=((X[near]-Hx[q])*Hn[q]).sum(1); print('  ',name,'clear of skin mm',(c[d<.02].min()*1000).round(1),'lifted at most',(lift.max()*1000).round(1)); return X
    done={k:shoulder(settle(P_[k],calm(np.load(f'sl6_{k}.npz')['v'].astype(float)),k),P_[k]['chest'][1]+(S-Wr)*S0) for k in SLEEVES}
    R0=shoulder(R0,(S-Wr)*S0); more=CAP*NA; NL+=CAP; f=np.r_[np.zeros(more),f]; idx=np.r_[np.full((more,4),BONE['chest']),idx]; w=np.r_[np.tile([1.,0,0,0],(more,1)),w]; F=np.array([(i*NA+j,i*NA+(j+1)%NA,(i+1)*NA+(j+1)%NA,(i+1)*NA+j) for i in range(NL-1) for j in range(NA)]); n0=qn(R0,F)
    sh={}; Rn=n0*fl
    for k in SLEEVES: X=done[k]; a,b=back(P_[k],idx,w,X,qn(X,F)*fl); sh[k]=(a-R0,b-Rn); print(k,'correction mm, by quarter',[round(lnn(a-R0)[(f>=x)&(f<=x+.25)].max()*1000) for x in(.0,.25,.5,.75)])
    # the seam runs along the body side; the inside of the cuff folds back 5 cm
    ring=R0.reshape(NL,NA,3); jj=int(((ring-ring.mean(1,keepdims=True))[:,:,0]).mean(0).argmax()); col=(np.arange(NA+1)+jj)%NA; full=(np.arange(NL)[:,None]*NA+col[None]); circ=lnn(np.diff(ring[:,np.r_[np.arange(NA),0]],axis=1)).sum(1); circ=__import__('scipy.ndimage',fromlist=['x']).gaussian_filter1d(circ,6,mode='nearest'); ax=ring.mean(1); step=lnn(np.diff(ax,axis=0)); k_=CAP+40; step[:k_]=lnn(np.diff(ring[:k_+1],axis=0)).mean(1); run=np.r_[0,np.cumsum(step)]
    uo=np.stack([np.broadcast_to(np.linspace(-.5,.5,NA+1),full.shape)*circ[:,None],np.broadcast_to(run[:,None],full.shape)],-1)/.12
    rows=[(i,0.,0.) for i in range(NL)]+[(NL-1,a_,b_) for a_,b_ in((.00023,.0003),(.0008,.00055),(.00137,.0003))]+[(i,.0016,0) for i in range(NL-1,NL-15,-1)]
    def lay(Q,Qn):
        """outer cloth, a rounded hem, and the inside; from the plain rings"""
        q=Q.reshape(NL,NA,3); n=Qn.reshape(NL,NA,3); edge=nrm(1.)if 0 else None; a=q[-1]-q[-2]; a/=lnn(a)[:,None]; V,N_=[],[]
        for r,(i,d,e) in enumerate(rows):
            V.append(q[i]-n[i]*d+(a*e if e else 0)); th=0 if d==0 else np.pi if e==0 else np.pi*(d/.0016)
            N_.append(n[i]*np.cos(th)+a*np.sin(th) if e else n[i]*(1 if d==0 else -1))
        V=np.stack(V)[:,col]; N_=np.stack(N_)[:,col]; return V.reshape(-1,3),N_.reshape(-1,3)
    V,N_=lay(R0,Rn); S_={}
    for k,(a,b) in sh.items(): x,y=lay(R0+a,nrm_(Rn+b)); S_[k]=(x-V,y-N_)
    m=len(rows); src=np.array([full[r[0]] for r in rows]); cum=np.r_[0,np.cumsum([.0006 if rows[i][2] or rows[i+1][2] else run[max(rows[i][0],rows[i+1][0])]-run[min(rows[i][0],rows[i+1][0])] for i in range(m-1)])]; uu=np.stack([uo[[r[0] for r in rows],:,0],np.repeat(cum[:,None],NA+1,1)/.12],-1).reshape(-1,2); g=np.arange(m*(NA+1)).reshape(m,NA+1); q=np.stack([g[:-1,:-1],g[:-1,1:],g[1:,1:],g[1:,:-1]],-1).reshape(-1,4); q=q if fl>0 else q[:,::-1]; T=np.r_[q[:,[0,1,2]],q[:,[0,2,3]]]
    fn=np.cross(V[T[:,1]]-V[T[:,0]],V[T[:,2]]-V[T[:,0]]); print('sleeve facing out',((fn*N_[T[:,0]]).sum(1)>0).mean().round(3)); s_=src.ravel(); return V,N_,uu,T,idx[s_],w[s_],S_
def flip(a): V,N_,U,T,i,w,sh=a; m=np.array([-1,1,1]); return V*m,N_*m,U,T[:,::-1],i,w,{k:(x*m,y*m) for k,(x,y) in sh.items()}
if __name__=='__main__':
    h=hand(); n=nailmesh(); s=sleeve((h[0],h[1],h[4],h[5],h[6])); pickle.dump((h,n,s),open('export.pkl','wb'),4)
    for nm,a in(('Hand',h),('Nails',n),('Sleeve',s)):
        for side,b in(('L',a),('R',flip(a))): write(nm+side,*b)
