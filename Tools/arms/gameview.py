"""What the game will show: only the exported meshes, their four weights a point, their shapes and their 4K maps, posed by the game's own solver. Nothing of the workshop's detailed hand is used."""
import io,contextlib,struct
with contextlib.redirect_stdout(io.StringIO()):
    from export import *
    import fp; from scene import *
def sun2(): light((-1.6,1.5,.9),(0,-.3,.4),.35,130,(1,.84,.66)); light((1.6,1.2,1.6),(0,-.3,.4),1.4,55,(.72,.84,1))
def load_arm(nm):
    b=open(OUT+nm+'.arm','rb').read(); nv,nt,ns=struct.unpack_from('<iii',b,4); p=16; o=[]
    def arr(t,n,w):
        nonlocal p; a=np.frombuffer(b,t,n*w,p).reshape(n,w); p+=n*w*4; return a.astype(float if t=='<f4' else int)
    V,N_,U,i,w,T=arr('<f4',nv,3),arr('<f4',nv,3),arr('<f4',nv,2),arr('<i4',nv,4),arr('<f4',nv,4),arr('<i4',nt,3); S_=[]
    for _ in range(ns): k,=struct.unpack_from('<i',b,p); p+=4; n=b[p:p+k].decode(); p+=k; l=np.frombuffer(b,'<f4',3,p); p+=12; S_.append((n,l,arr('<f4',nv,3),arr('<f4',nv,3)))
    assert p==len(b); return V,N_,U,i,w,T,S_
def turned(P,right):
    m=np.array([-1,1,1.]) if right else np.ones(3); o={n:(Q*m[:,None]*m[None],t*m) for n,(Q,t) in P.items()}; return o
def folds(l,S_): d=np.array([(l-x[1])/[.5,.7,.5] for x in S_]); w=1/((d**2).sum(1)+1e-4)**2; return w/w.sum()
def mapped(nm,sss=0,coat=0):
    m=bpy.data.materials.get('g'+nm)
    if m: return m
    m=mat('g'+nm,(1,1,1),.5,sss,coat,scol=(1,.32,.16)); n=m.node_tree.nodes; l=m.node_tree.links; b=n['Principled BSDF']; b.inputs['Subsurface Scale'].default_value=.0035
    def tex(k,data): t=n.new('ShaderNodeTexImage'); t.image=bpy.data.images.load(OUT+f'{nm}_{k}.png',check_existing=True); t.image.colorspace_settings.name='Non-Color' if data else 'sRGB'; t.interpolation='Cubic'; return t
    a,c,k=tex('BaseColor',0),tex('Normal',1),tex('Mask',1); s=n.new('ShaderNodeSeparateColor'); l.new(k.outputs['Color'],s.inputs[0]); l.new(a.outputs['Color'],b.inputs['Base Color']); q=n.new('ShaderNodeMath'); q.operation='SUBTRACT'; q.inputs[0].default_value=1; l.new(k.outputs['Alpha'],q.inputs[1]); l.new(q.outputs[0],b.inputs['Roughness']); nm_=n.new('ShaderNodeNormalMap'); nm_.uv_map='UVMap'; l.new(c.outputs['Color'],nm_.inputs['Color']); l.new(nm_.outputs[0],b.inputs['Normal']); return m
def place(nm,P,w_,m):
    """A mesh as Unity would skin it, its normals included."""
    V,N_,U,i,w,T,S_=load_arm(nm); X,Y=V.copy(),N_.copy()
    for a,(_,_,dv,dn) in zip(w_,S_): X+=a*dv; Y+=a*dn
    A,t=blend(P,i,w); X=np.einsum('nab,nb->na',A,X)+t; Y=nrm_(np.einsum('nab,nb->na',A,Y)); me=bpy.data.meshes.new(nm); me.from_pydata(X[:,[0,2,1]].tolist(),[],T[:,::-1].tolist()); vi=T[:,::-1].ravel(); uv=me.uv_layers.new(name='UVMap'); uv.data.foreach_set('uv',U[vi].ravel().astype('f4')); me.polygons.foreach_set('use_smooth',[True]*len(T)); me.normals_split_custom_set_from_vertices(Y[:,[0,2,1]].tolist()); o=bpy.data.objects.new(nm,me); bpy.context.collection.objects.link(o); me.materials.append(m); return X
def arm(k,shape):
    r=k[0]=='R'; P=turned(P_[k],r); c='LR'[r]; H=load_arm('Hand'+c); place('Hand'+c,P,[float(x[0]==shape) for x in H[6]],mapped('ArmSkin',.30)); place('Nails'+c,P,[],mapped('ArmNail',.15,.35)); place('Sleeve'+c,P,folds(LIE[k],load_arm('Sleeve'+c)[6]),mapped('ArmCloth')); return P
B2U=np.array([[-1,0,0],[0,0,1],[0,-1,0.]])
def rod(lift,crank):
    t=lift; a=lambda x,y,z:np.array([x,y,z]); lo,re,hi=a(-.08,-.50,.05),a(-.10,-.58,.13),a(-.10,-.66,.27); p=(re-lo)/28; q=((hi-re)/35-p)/63; B=lo+(t-15)*(p+(t-43)*q); Q=rodR(lift); D_=pickle.load(open('drift.pkl','rb')); reel=a(0,.0475,.37); cr=reel+a(.0375,-.0075,-.0095); C=rotm(np.array([1.,0,0]),np.radians(crank)); I=np.eye(3)
    col={'DriftRodHandle':mat('eva2',(.028,.027,.026),.72,bump=(900,.35)),'DriftReelBody':mat('rb',(.05,.055,.06),.32,metal=1),'DriftReelTrim':mat('rt',(.42,.43,.45),.28,metal=1),'DriftReelLine':mat('rl',(.16,.2,.05),.7),'DriftRodGuide':mat('rg',(.35,.35,.37),.2,metal=1)}
    parts=[('DriftRodHandle',a(0,0,0),I),('DriftBody',reel,I),('DriftSpool',reel,I),('DriftLine',reel,I),('DriftStar',cr,I),('DriftLever',reel+a(.0262,.0155,-.0155),I),('DriftHandle',cr,C)]+[(f'DriftGuide{i}',a(0,0,z),I) for i,z in enumerate((.88,1.07,1.24,1.39,1.525,1.645,1.755,1.855,1.95,2.04))]
    for n,o,A in parts:
        v,fs,mi,ms=D_[n]; X=((v@B2U.T)@A.T+o)@Q.T+B
        for j,mn in enumerate(ms):
            f=[f for f,m in zip(fs,mi) if m==j]; me=bpy.data.meshes.new(n); me.from_pydata(X[:,[0,2,1]].tolist(),[],f); me.update(); me.polygons.foreach_set('use_smooth',[True]*len(f)); ob=bpy.data.objects.new(n,me); bpy.context.collection.objects.link(ob); me.materials.append(col[mn]); e=ob.modifiers.new('e','EDGE_SPLIT'); e.split_angle=.7
    k=24; an=np.linspace(0,2*np.pi,k,endpoint=False); z=np.linspace(.60,2.13,40); rr=np.interp(z,[.60,.78,2.13],[.0068,.0068,.0025]); V=np.stack([np.outer(rr,np.cos(an)),np.outer(rr,np.sin(an)),np.outer(z,np.ones(k))],-1).reshape(-1,3); F=np.array([(i*k+j,i*k+(j+1)%k,(i+1)*k+(j+1)%k,(i+1)*k+j) for i in range(39) for j in range(k)]); add('blank',V@Q.T+B,F,mat('blank',(.05,.05,.055),.5,coat=.3)); return B,Q,cr+C@a(.0405,-.061,0)
if __name__=='__main__':
    lift,crank,mode,pitch,out,smp,w=int(sys.argv[1]),int(sys.argv[2]),sys.argv[3],float(sys.argv[4]),sys.argv[5],int(sys.argv[6]),int(sys.argv[7]); reset(smp,(w,w*9//16)); fp.sea(); B,Q,k=rod(lift,crank); arm(f'L_rod{lift}','Bar'); arm(f'R_knob{lift}_{crank}','Knob'); sun2(); lh=B+Q[:,2]*.47; kn=B+Q@k
    if mode=='e': fp.eye(pitch)
    if mode=='l': cam(lh*.35+[.02,0,0],lh,40)
    if mode=='k': cam(kn*.35+[.05,0,0],kn,40)
    if mode=='o': cam(kn+[.20,.22,-.22],kn+[.13,-.02,-.06],30)
    shot(out)
