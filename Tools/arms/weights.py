"""How much every point of flesh follows every bone: heat flowing between the bones through the inside of the arm."""
import numpy as np, trimesh, sys
from scipy import ndimage as ndi, sparse as sp
from scipy.sparse.linalg import cg
from multiprocessing import Pool
r=np.load('raw.npz'); H=.0025; lo=np.array([-.345,.645,-.045]); hi=np.array([-.02,1.42,.235]); N=np.ceil((hi-lo)/H).astype(int)
SEG=['torso','humerus','ulna','radius','hand','mc1']+[f'pp{k}' for k in range(1,6)]+[f'mp{k}' for k in range(2,6)]+[f'dp{k}' for k in range(1,6)]
OF={'scapula':'torso','clavicle':'torso',**{c:'hand' for c in ('capitate','hamate','lunate','pisiform','scaphoid','trapezium','trapezoid','triquetral','mc2','mc3','mc4','mc5')}}
def vox(v,f,n):
    m=trimesh.Trimesh(v,f,process=False); P,_=trimesh.sample.sample_surface(m,n,seed=0); i=np.floor((P-lo)/H).astype(int); k=((i>=0)&(i<N)).all(1); g=np.zeros(N,bool); g[tuple(i[k].T)]=1; return g
def solve(a): A,b=a; x,_=cg(A,b,rtol=1e-4,maxiter=600); return x.astype('f4')
if __name__=='__main__':
    v,f=r['skin_v'],r['skin_f']; c=v[f].mean(1); k=((c>lo-.02)&(c<hi+.02)).all(1); g=vox(v,f[k],3000000); pad=g.copy(); pad[-1]=1  # close the cut at the chest
    fill=np.stack([ndi.binary_fill_holes(pad[:,j]) for j in range(N[1])],1); 
    lab=np.full(N,-1,np.int16); 
    for n in [k[2:-2] for k in r.files if k.startswith('b_') and k.endswith('_v')]:
        b=vox(r[f'b_{n}_v'],r[f'b_{n}_f'],200000); b=ndi.binary_fill_holes(b); lab[b]=SEG.index(OF.get(n,n))
    dom=fill|(lab>=0)
    for q in r.files:
        if q.startswith('m_') and q.endswith('_v'): dom|=vox(r[q],r[q[:-2]+'_f'],60000)
    X=lo[0]+(np.arange(N[0])+.5)*H; Y=lo[1]+(np.arange(N[1])+.5)*H; t=dom&(X[:,None,None]>-.075)&(Y[None,:,None]>1.05); lab[t]=0
    t=dom&(X[:,None,None]>-.165)&(Y[None,:,None]<1.12); dom&=~(t&(lab<0)&(X[:,None,None]>-.17)&(Y[None,:,None]<1.10))
    L,nl=ndi.label(dom); big=np.bincount(L[lab>=0]).argmax(); print('in one piece:',(L[lab>=0]==big).mean()); dom&=L==big; lab[~dom]=-1
    ix=np.full(N,-1); un=dom&(lab<0); ix[un]=np.arange(un.sum()); n=un.sum(); print('cells',n); diag=np.zeros(n); I=[];Jj=[]; Bs=np.zeros((n,len(SEG)),'f4')
    for ax in range(3):
        a=[slice(None)]*3; b=[slice(None)]*3; a[ax]=slice(0,-1); b[ax]=slice(1,None); a,b=tuple(a),tuple(b)
        for p,q in ((a,b),(b,a)):
            m=un[p]&dom[q]; i=ix[p][m]; j=ix[q][m]; l=lab[q][m]; np.add.at(diag,i,1); s=j>=0; I.append(i[s]); Jj.append(j[s]); np.add.at(Bs,(i[~s],l[~s]),1)
    I=np.concatenate(I); Jj=np.concatenate(Jj); d=1/np.sqrt(diag); A=sp.identity(n,format='csr')-sp.csr_matrix((d[I]*d[Jj],(I,Jj)),(n,n))
    with Pool(4) as P: S=P.map(solve,[(A,Bs[:,s]*d) for s in range(len(SEG))],1)
    W=np.zeros((*N,len(SEG)),'f4'); W[un]=np.clip(np.stack(S,1)*d[:,None],0,1); k=lab>=0; W[k]=np.eye(len(SEG),dtype='f4')[lab[k]]
    # outside the body: copy the nearest cell inside
    _,near=ndi.distance_transform_edt(~dom,return_indices=True); W=W[tuple(near)]; W/=np.maximum(W.sum(-1,keepdims=True),1e-6); np.save('W.npy',W); print('mean sum ok',W.shape)
