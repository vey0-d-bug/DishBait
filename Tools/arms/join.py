"""Joins the separate hand to the scanned forearm: below the wrist its surface eases onto the scan's, so both meet in one skin."""
from sculpt import *; from hold3 import *; import hold3
from sculpt import quat as _q
A_=np.eye(4); A_[:3,:3]=R_/S0; A_[:3,3]=Wr-R_@K0/S0; Ai=np.linalg.inv(A_)     # hand's own frame -> scan's rest frame
def eased(lv=4):
    fn=f'joined{lv}.pkl'
    if os.path.exists(fn): return pickle.load(open(fn,'rb'))
    V,W,F,*_=fine(lv); sc=SV@Ai[:3,:3].T+Ai[:3,3]; y=(V-K0)@H_; sy=(sc-K0)@H_; near=(sy<.03)&(sy>-.12)&(ln(sc-K0)<.13); m=trimesh.Trimesh(sc,SF[near[SF].all(1)],process=False); m.remove_unreferenced_vertices(); i=np.nonzero(y<-.004)[0]
    # along each ring: same direction from the middle of the wrist, distance taken from the scan
    P=m.triangles.reshape(-1,3); P=np.r_[P,m.triangles_center]; Vn=V.copy(); 
    def ax_(X,Y): 
        ys=np.linspace(-.080,.0,17); c=np.array([ (lambda q:(q.max(0)+q.min(0))/2)(np.c_[(X-K0)@RA,(X-K0)@N][np.abs(Y-t)<.006]) for t in ys]); return ys,c
    yh,ch=ax_(V,y); ps=(P-K0)@H_; ys,cs=ax_(P,ps); print('forearm middle, hand vs scan (mm)',(ch[::4]*1000).round(1).tolist(),(cs[::4]*1000).round(1).tolist())
    def ctr(ys_,c,t): return np.stack([np.interp(t,ys_,c[:,j]) for j in range(2)],1)
    q=np.c_[(V[i]-K0)@RA,(V[i]-K0)@N]; ce=ctr(yh,ch,y[i]); d=q-ce; th=np.arctan2(d[:,1],d[:,0]); r0=ln(d); qs=np.c_[(P-K0)@RA,(P-K0)@N]-ctr(ys,cs,ps); ts=np.arctan2(qs[:,1],qs[:,0]); rs=ln(qs)
    T=cKDTree(np.c_[np.cos(ts)*.025,np.sin(ts)*.025,ps]); dd,k=T.query(np.c_[np.cos(th)*.025,np.sin(th)*.025,y[i]],k=8); w=1/(dd+1e-3); r1=(rs[k]*w).sum(1)/w.sum(1); t=1-sm(-.050,-.006,y[i]); c1=ctr(ys,cs,y[i]); e=np.stack([np.cos(th),np.sin(th)],1); new=(ce*(1-t[:,None])+c1*t[:,None])+e*(r0*(1-t)+r1*t)[:,None]
    Vn[i]=K0+np.outer(y[i],H_)+np.outer(new[:,0],RA)+np.outer(new[:,1],N); print('wrist ring sizes (mm)',[(round(a*1000),round(r0[np.abs(y[i]-a)<.002].mean()*1000,1),round(r1[np.abs(y[i]-a)<.002].mean()*1000,1)) for a in(-.01,-.03,-.06)]); pickle.dump(Vn,open(fn,'wb')); return Vn
def onarm(o,q,lv=4):
    """verts, faces, colours, nails in the eye frame"""
    G,M,_=o; GH=G@M['hand']@A_; C_=chain(q); rel=np.linalg.inv(M['hand']@A_)@M['radius']@A_; C_['radius']=rel; X,F,c,nl=posed(q,C_,lv,V=eased(lv)); ap=lambda P:P@GH[:3,:3].T+GH[:3,3]; return ap(X),F,c,[(ap(a),b,d) for a,b,d in nl]
if __name__=='__main__': eased(4)
