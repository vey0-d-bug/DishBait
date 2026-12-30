"""Reads the game's fish models for reveal.py and writes fish2.pkl: fishmesh.py <file.fbx or file.lvm> ... The name of a file, without _LOD, is the name of the fish."""
import sys,os,re,struct,pickle,numpy as np
def lvm(p):
    b=open(p,'rb').read(); nv,ns,nb=struct.unpack_from('<iii',b,4); o=16; V=np.frombuffer(b,'<f4',nv*3,o).reshape(-1,3); o+=nv*32; T,M,N=[],[],[]
    for i in range(ns): k,=struct.unpack_from('<i',b,o); o+=4; N.append(b[o:o+k].decode()); o+=k; c,=struct.unpack_from('<i',b,o); o+=4; t=np.frombuffer(b,'<i4',c,o).reshape(-1,3); o+=4*c; T.append(t); M.append(np.full(len(t),i))
    return V.astype(float),np.concatenate(T),np.concatenate(M),N
def fbx(p):
    import bpy; bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.import_scene.fbx(filepath=os.path.abspath(p)); o=next(o for o in bpy.data.objects if o.type=='MESH' and 'LOD1' in o.name); o.data.calc_loop_triangles(); t=o.data.loop_triangles
    return np.array([o.matrix_world@v.co for v in o.data.vertices])[:,[0,2,1]]*[-1,1,-1],np.array([x.vertices[:] for x in t]),np.array([x.material_index for x in t]),[x.name for x in o.data.materials]
if __name__=='__main__':
    D={}
    for p in sys.argv[1:]: n=re.sub(r'_LOD\d$','',os.path.splitext(os.path.basename(p))[0]); D[n]=([(n,*(lvm if p.endswith('.lvm') else fbx)(p))],{}); print(n,len(D[n][0][0][1]))
    pickle.dump(D,open('fish2.pkl','wb'))
