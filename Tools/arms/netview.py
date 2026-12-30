"""The landing net in the hand: netview.py owndeep|ownup|ownaside <view down, degrees> <out.png> <samples> <width>. Needs tackle/LandingNet/LandingNet.fbx."""
import sys; A=sys.argv[1:]
from gameview import *
H=dict(owndeep=(.4,-2.85,1.5),ownup=(.4,-1.2,1.5),ownaside=(1.2,-2.7,1.4))
import os
if not os.path.exists('net.pkl'):
    bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.import_scene.fbx(filepath='tackle/LandingNet/LandingNet.fbx'); o_=[]
    for o in bpy.data.objects:
        if o.type=='MESH':
            print('PART',o.name,len(o.data.vertices),[m.name for m in o.data.materials])
            if o.name.endswith('LOD1') or 'LOD' not in o.name:
                o.data.calc_loop_triangles(); o_.append((o.name,np.array([o.matrix_world@v.co for v in o.data.vertices])[:,[0,2,1]]*[-1,1,-1],np.array([t.vertices[:] for t in o.data.loop_triangles]),np.array([t.material_index for t in o.data.loop_triangles]),[m.name for m in o.data.materials]))
    pickle.dump(o_,open('net.pkl','wb'))
N=pickle.load(open('net.pkl','rb'))
def net(n,ext):
    hoop=np.array(H[n]); g=np.array([0,-.53,0]); d=np.linalg.norm(hoop-g); w=(hoop-g)/d; dn=np.array([0,-1,0.]); ax=dn-w*(dn@w); ax/=np.linalg.norm(ax); y=-ax; x=np.cross(y,w); M=np.stack([x,y,w],1); e=np.clip(d-2.35,-.8,.72) if ext else 0; print(n,'d',d.round(2),'handle longer by',e.round(2))
    for nm,P,T,m,names in N:
        P=P.copy(); P[P[:,2]<-1.205,2]-=e
        for i,k in enumerate(names):
            t=T[m==i]
            if len(t): u,inv=np.unique(t,return_inverse=True); add(k,P[u]@M.T+hoop,inv.reshape(-1,3),mat('n'+k,(.05,.05,.05) if 'Grip' in k else (.35,.36,.38),.45,metal=0 if 'Grip' in k else 1))
if __name__=='__main__':
    n,p,out=A[0],float(A[1]),A[2]; reset(int(A[3]),(int(A[4]),int(A[4])*9//16)); fp.sea(); rod(43,0); net(n,True); arm('L_rod43','Bar'); arm('R_'+n,'Bar'); sun2(); fp.eye(p); shot(out)
