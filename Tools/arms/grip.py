"""Close the hand on the rod or the knob until the skin touches it."""
from rig import *
from scipy.optimize import minimize, least_squares
import pickle, os
if not os.path.exists('skinw.npz'):
    v,f=raw['skin_v'],raw['skin_f']; c=v[f].mean(1); lab,_=None,None
    keep=(c[:,0]<-.03)&(c[:,1]>.62)&(c[:,1]<1.42)&~((c[:,0]>-.165)&(c[:,1]<1.10)); 
    import trimesh; m=trimesh.Trimesh(v,f[keep],process=False); comps=trimesh.graph.connected_components(m.face_adjacency,nodes=np.arange(len(m.faces))); big=[k for k in sorted(comps,key=len,reverse=True)[:4]]
    print([(len(k),m.triangles_center[k].min(0).round(3),round(float((np.cross(m.triangles[k][:,1]-m.triangles[k][:,0],m.triangles[k][:,2]-m.triangles[k][:,0])*m.triangles[k][:,0]).sum()/6*1e6))) for k in big])
    F=m.faces[big[0]]; u,i=np.unique(F,return_inverse=True); v=v[u]; F=i.reshape(-1,3); np.savez('skinw.npz',v=v,f=F,w=weights(v))
z=np.load('skinw.npz'); SV,SF,SW=z['v'],z['f'],z['w']
import trimesh; SN=trimesh.Trimesh(SV,SF,process=False).vertex_normals.copy()
top=SW.argmax(1); PAD={}
for k in range(1,6):
    for b in (['pp','mp','dp'] if k>1 else ['mc','pp','dp']):
        s=np.nonzero((top==SEG.index(f'{b}{k}'))&(SW.max(1)>.6))[0]; PAD[f'{b}{k}']=s[np.random.RandomState(0).permutation(len(s))[:160]]
s=np.nonzero((top==SEG.index('hand'))&(SN@n0>.2))[0]; PAD['palm']=s[np.random.RandomState(0).permutation(len(s))[:400]]
I4=np.diag([S0,S0,S0,1.])
def pads(names,M): 
    i=np.concatenate([PAD[n] for n in names]); c=np.cumsum([0]+[len(PAD[n]) for n in names]); 
    A=np.stack([M.get(s,np.eye(4)) for s in SEG]); w=SW[i]; X=np.einsum('ns,sab,nb->na',w,A[:,:3],np.c_[SV[i],np.ones(len(i))])*S0; return [X[c[j]:c[j+1]] for j in range(len(names))]
# objects are described in the scan's own hand space, in metres after scaling
def bar(p,a,rad): a=nrm(a); return lambda X:(lambda d:np.linalg.norm(d-np.outer(d@a,a),axis=1)-rad)(X-p)
def egg(p,a,r1,r2): a=nrm(a); return lambda X:(lambda d:(np.sqrt((d@a/r2)**2+((d-np.outer(d@a,a))**2).sum(1)/r1**2)-1)*min(r1,r2))(X-p)
def close(sd,start,firm,want):
    """want: pads that should touch. Returns finger angles."""
    q=dict(start); M0={s:np.eye(4) for s in SEG}
    def touch(ds,ws): return [ (min(d.min(),.02)*1000)*w for d,w in zip(ds,ws)]+[np.minimum(d,0).sum()*60 for d in ds]
    for k in range(2,6):
        c=start[k]
        def res(x):
            M=fingers(M0['hand'],{**q,k:(x[0],x[1],x[2],x[2]*.62+c[3]-c[2]*.62)}); P=pads([f'pp{k}',f'mp{k}',f'dp{k}'],{**M0,**M}); return np.r_[touch([sd(p) for p in P],want[k]),(x[0]-c[0])*12,(x[1]-c[1])*firm,(x[2]-c[2])*firm]
        s=least_squares(res,[c[0],c[1],c[2]],bounds=([-.28,-.5,0],[.28,1.6,1.8]),diff_step=.02,max_nfev=40); x=s.x; q[k]=(x[0],x[1],x[2],x[2]*.62+c[3]-c[2]*.62)
    c=start[1]
    def res(x): M=fingers(M0['hand'],{**q,1:tuple(x)}); P=pads(['mc1','pp1','dp1'],{**M0,**M}); return np.r_[touch([sd(p) for p in P],want[1]),(np.array(x)-c)*[6,6,8,5,5]]
    s=least_squares(res,c,bounds=([-1.0,-.9,-.7,-.5,-.5],[1.0,.9,.7,1.1,1.2]),diff_step=.02,max_nfev=60); q[1]=tuple(s.x); return q
def report(sd,q):
    M={s:np.eye(4) for s in SEG}; M.update(fingers(np.eye(4),q)); return {n:round(float(sd(X).min()*1000),1) for n,X in zip(PAD,pads(list(PAD),M))}
