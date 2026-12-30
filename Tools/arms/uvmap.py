"""A new unwrapping for the hand: back and palm as two flat pieces, thumb the same way, packed to fill the picture. Seams run down the sides."""
from sculpt import *; import scene; from scene import *; import bmesh
def unwrap():
    fn='uv2.npy'
    if os.path.exists(fn): return np.load(fn)
    reset(1); V,W,F=HV,HW,HF; n=np.cross(V[F[:,2]]-V[F[:,0]],V[F[:,3]]-V[F[:,1]]); n/=ln(n)[:,None]; th=W[:,[SEGH.index(s) for s in('pp1','dp1')]].sum(1)[F].mean(1); d=n@N; dt=n@(-TB); s=np.where(th>.5,dt,d)
    c=V[F].mean(1)
    # smooth the choice over neighbours so that the seams are clean lines
    E={}
    for i,f in enumerate(F):
        for a,b in zip(f,np.roll(f,-1)): E.setdefault((min(a,b),max(a,b)),[]).append(i)
    I=np.array([p for p in E.values() if len(p)==2]); A=sp.csr_matrix((np.ones(2*len(I)),(np.r_[I[:,0],I[:,1]],np.r_[I[:,1],I[:,0]])),(len(F),len(F))); deg=np.asarray(A.sum(1)).ravel(); x=s.copy()
    for _ in range(6): x=.5*x+.5*(A@x)/deg
    side=x>0
    for _ in range(12): v=(A@side.astype(float)); side=np.where(v>=3,True,np.where(v<=1,False,side))
    from scipy.sparse.csgraph import connected_components
    B=A.tocoo(); same=side[B.row]==side[B.col]; k,l=connected_components(sp.csr_matrix((B.data[same],(B.row[same],B.col[same])),A.shape)); sz=np.bincount(l); print('pieces',k,sz)
    for j in np.nonzero(sz<40)[0]: side[l==j]=~side[l==j]
    me=bpy.data.meshes.new('h'); me.from_pydata(V[:,[0,2,1]].tolist(),[],F[:,::-1].tolist()); ob=bpy.data.objects.new('h',me); bpy.context.collection.objects.link(ob); bpy.context.view_layer.objects.active=ob; ob.select_set(True); bm=bmesh.new(); bm.from_mesh(me); bm.faces.ensure_lookup_table()
    for e in bm.edges: e.seam=bool(len(e.link_faces)==2 and side[e.link_faces[0].index]!=side[e.link_faces[1].index])
    bm.to_mesh(me); me.uv_layers.new(name='UVMap'); bpy.ops.object.mode_set(mode='EDIT'); bpy.ops.mesh.select_all(action='SELECT'); bpy.ops.uv.unwrap(method='ANGLE_BASED',margin=.004); 
    try: bpy.ops.uv.minimize_stretch(iterations=60)
    except Exception as e: print(e)
    bpy.ops.uv.average_islands_scale(); bpy.ops.uv.pack_islands(rotate=True,margin=.004,shape_method='CONCAVE'); bpy.ops.object.mode_set(mode='OBJECT'); u=np.zeros(len(me.loops)*2,'f4'); me.uv_layers.active.data.foreach_get('uv',u); u=u.reshape(-1,4,2)[:,::-1].copy(); print('range',u.reshape(-1,2).min(0),u.reshape(-1,2).max(0)); np.save(fn,u); return u
if __name__=='__main__':
    u=unwrap(); p,q=u[:,2]-u[:,0],u[:,3]-u[:,1]; a=.5*np.abs(p[:,0]*q[:,1]-p[:,1]*q[:,0]); print('filled',a.sum()); from PIL import Image,ImageDraw; im=Image.new('RGB',(900,900)); d=ImageDraw.Draw(im); [d.polygon([(float(x*900),float(900-y*900)) for x,y in q],outline=(200,200,80)) for q in u]; im.save('uv2.png')
