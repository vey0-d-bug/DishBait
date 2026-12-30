"""Pictures of the later grips: moveview.py jaw <56|33|80> or bass <43|28|60> <e|c|d> <out.png> <samples> <width>, or moveview.py spool <ride|press|off|lever> <e|c|t> ... with the finished meshes. Needs SummerFlounder.fbx in $FLOUNDER for the first and poses.txt from armtests/run.sh."""
import os,sys; A=sys.argv[1:]; sys.argv=sys.argv[:1]+['43','0','e','0','x','1','2']
from gameview import *; import subprocess
from mathutils import Matrix
def hang(k,bass=False):
    l=next(l for l in open('hang.txt') if l.startswith(('bass ' if bass else 'fish ')+str(float(k)/100).rstrip('0').rstrip('.')+' ')); v=list(map(float,l.split()[2:])); L=float(k)/100; bpy.ops.import_scene.fbx(filepath=os.environ['SEABASS' if bass else 'FLOUNDER']); arm_=[o for o in bpy.data.objects if o.type=='ARMATURE'][0]
    for o in list(bpy.data.objects):
        if o.type=='MESH' and 'LOD' in o.name and 'LOD0' not in o.name: bpy.data.objects.remove(o)
    for m in {m for o in bpy.data.objects if o.type=='MESH' for m in o.data.materials if m and m.node_tree}:      # maps that are not here become plain colours
        c=next((v for q,v in dict(Fin=(.13,.095,.055),EyeS=(1,1,1),Cornea=(1,1,1),Iris=(.10,.07,.02),Pupil=(.004,.004,.004),Eyelid=(.12,.09,.055),Eye=(.012,.010,.008),Mouth=(.55,.33,.30),Tooth=(.8,.78,.7),Teeth=(.8,.78,.7)).items() if q in m.name),None); print('material',m.name)
        if c is None and not bass or 'Body' in m.name and not bass or 'Principled BSDF' not in m.node_tree.nodes: continue
        if bass and 'Body' in m.name: c=(.075,.078,.085)
        i=m.node_tree.nodes['Principled BSDF'].inputs
        for q in ('Base Color','Roughness','Normal','Metallic','Alpha'):
            for l in list(i[q].links): m.node_tree.links.remove(l)
        i['Base Color'].default_value=(*c,1); i['Roughness'].default_value=.12 if 'Eye' in m.name and 'lid' not in m.name else .42; i['Metallic'].default_value=0; i['Alpha'].default_value=0 if 'Cornea' in m.name else 1
    b=arm_.pose.bones['Jaw']; h=arm_.matrix_world@b.bone.head_local; b.matrix=arm_.matrix_world.inverted()@Matrix.Translation(h)@(Matrix.Rotation(np.radians(27),4,'X') if bass else Matrix.Rotation(np.radians(21),4,'Z'))@Matrix.Translation(-h)@arm_.matrix_world@b.bone.matrix_local
    x,y,z,w=v[3:]; R=np.array([[1-2*(y*y+z*z),2*(x*y-z*w),2*(x*z+y*w)],[2*(x*y+z*w),1-2*(x*x+z*z),2*(y*z-x*w)],[2*(x*z-y*w),2*(y*z+x*w),1-2*(x*x+y*y)]]); G=np.array([[-1,0,0],[0,0,1],[0,-1,0.]]); S_=np.array([[1,0,0],[0,0,1],[0,1,0.]]); M=np.eye(4); M[:3,:3]=S_@R@G*L; M[:3,3]=S_@np.array(v[:3])
    root=[o for o in bpy.data.objects if o.parent is None and (o is arm_ or arm_ in o.children_recursive)][0]; root.matrix_world=Matrix(M.tolist())@root.matrix_world; return np.array(v[:3])
def loops(at,Q,loose,spin):
    """The loose line of RodView.ReelFrom."""
    m=mat('loop',(.20,.26,.07),.6)
    for j in range(5):
        size=np.clip((loose-j*.9)/1.6,0,1)
        if size<.02: continue
        u=np.linspace(-1,1,40); a=.5+j*1.9-.13*spin+u*(1.15+.12*j); sw=np.cos(u*np.pi/2)**2; op=np.clip(.35+.95*np.cos(a)+.45*np.sin(a),0,1); r=.0233+size*(.017+.004*j)*sw*op+.0016*np.sin(5*u+j)*sw; X=np.stack([.95*(.004*(j-2)+(1-2*(j%2))*.010*np.sin(u*2.6)*sw),r*np.cos(a),r*np.sin(a)],-1)@Q.T+at; c=bpy.data.curves.new('l','CURVE'); c.dimensions='3D'; c.bevel_depth=.00042; p=c.splines.new('POLY'); p.points.add(39); p.points.foreach_set('co',np.c_[X[:,[0,2,1]],np.ones(40)].ravel()); c.materials.append(m); o=bpy.data.objects.new('l',c); bpy.context.collection.objects.link(o)
if __name__=='__main__':
    kind,k,mode,out,smp,w=A[0],A[1],A[2],A[3],int(A[4]),int(A[5]); reset(smp,(w,w*9//16)); fp.sea()
    if kind in('jaw','bass'):
        c=hang(k,kind=='bass'); arm(('L_bassjaw' if kind=='bass' else 'L_jaw')+k,'Jaw'); sun2(); at=np.array([-.11,max(0,min(.04,(float(k)/100-.4)*.08)),.42])
        if mode=='e': fp.eye(20)
        if mode=='c': cam(at+[.10,.10,-.34],at+[0,-.03,0],38)
        if mode=='d': cam(at+[-.30,.02,.05],at+[0,-.03,0],38)
        if mode=='u': cam(at+[.12,.10,.30],at+[0,-.03,0],38)
    else:
        B,Q,_=rod(43,0); arm('L_rod43','Bar'); arm(f'R_{k}43','Knob' if k=='star' else 'Spool'); sun2(); s=B+Q@np.array([0,.0475,.37])
        if len(A)>6: loops(s,Q,float(A[6]),0)
        if mode=='e': fp.eye(25)
        if mode=='c': cam(s*.45+[.03,.05,0],s,34)
        if mode=='t': cam(s+[.16,.16,-.06],s,40)
        if mode=='l': cam(s+[-.16,.16,-.06],s,40)
    shot(out)
