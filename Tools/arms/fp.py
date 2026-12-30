import sys; from posehold import *; from scene import *
def rodmat(m):
    return {'BoatReelGold':mat('gold',(.55,.32,.09),.25,metal=1),'EvaFoam':mat('eva',(.022,.021,.02),.75,bump=(900,.4)),'BlackRubber':mat('rub',(.02,.02,.02),.6),'LineBraid':mat('braid',(.16,.2,.05),.7),'Steel':mat('steel',(.6,.6,.62),.25,metal=1),'Chrome':mat('chrome',(.6,.6,.62),.15,metal=1),'ReelDark':mat('rdark',(.03,.03,.034),.3,metal=.6),'ThreadWrap':mat('wrap',(.02,.10,.09),.4)}.get(m) or mat('x',(.1,.1,.1),.5)
def putrod(lift,t):
    B,Q=butt(lift),rodR(lift); rod=pickle.load(open('rod.pkl','rb')); pl=lambda v,o=np.zeros(3),A=np.eye(3):(v@A.T+o)@Q.T+B
    # rows are points, Q's columns are the rod's own axes
    c,s=np.cos(t),np.sin(t); C=np.array([[1,0,0],[0,c,s],[0,-s,c]])
    for n,o,A in (('HandleBoat',np.zeros(3),np.eye(3)),('BoatReel',np.array([0,.0585,SEATZ]),np.eye(3)),('BoatCrank',np.array([.0435,.0585,SEATZ]),C)):
        for m,L in rod[n].items():
            for v,f in L: add(n,pl(v,o,A),f[:,::-1] if n=='x' else f,rodmat(m))
    import trimesh; k=24; a=np.linspace(0,2*np.pi,k,endpoint=False); z=np.linspace(.70,2.1,40); rr=np.interp(z,[.70,2.1],[.0115,.003]); V=np.stack([np.outer(rr,np.cos(a)),np.outer(rr,np.sin(a)),np.outer(z,np.ones(k))],-1).reshape(-1,3); F=[(i*k+j,i*k+(j+1)%k,(i+1)*k+(j+1)%k) for i in range(39) for j in range(k)]+[(i*k+j,(i+1)*k+(j+1)%k,(i+1)*k+j) for i in range(39) for j in range(k)]; add('blank',pl(V),np.array(F),mat('blank',(.03,.028,.025),.25,coat=1))
def muscmat():
    m=bpy.data.materials.get('muscle')
    if m: return m
    m=mat('muscle',(.4,.05,.04),.36,.18,.35,bump=(420,.5)); n=m.node_tree.nodes; l=m.node_tree.links; a=n.new('ShaderNodeVertexColor'); a.layer_name='Col'; l.new(a.outputs[0],n['Principled BSDF'].inputs['Base Color']); return m
def sea():
    s=bpy.context.scene; w=bpy.data.worlds.new('w'); s.world=w; w.use_nodes=True; n=w.node_tree.nodes; l=w.node_tree.links; g=n.new('ShaderNodeTexCoord'); x=n.new('ShaderNodeSeparateXYZ'); r=n.new('ShaderNodeValToRGB'); l.new(g.outputs['Generated'],x.inputs[0]); mp=n.new('ShaderNodeMapRange'); mp.inputs['From Min'].default_value=-1; l.new(x.outputs[2],mp.inputs[0]); l.new(mp.outputs[0],r.inputs[0]); c=r.color_ramp; c.elements[0].position=.0; c.elements[0].color=(.012,.03,.045,1); c.elements[1].position=1; c.elements[1].color=(.25,.36,.55,1); e=c.elements.new(.497); e.color=(.05,.09,.12,1); e=c.elements.new(.503); e.color=(.75,.62,.5,1); e=c.elements.new(.6); e.color=(.42,.5,.62,1); l.new(r.outputs[0],n['Background'].inputs[0]); n['Background'].inputs[1].default_value=.9
def flesh(res,hide=()):
    P=pickle.load(open('parts.pkl','rb')); bone=mat('bone',(.74,.62,.43),.42,.15)
    for (o,q),mir in res:
        G,M,ang=full(o,q)
        for k,(v,f,w,t) in P.items():
            if k in hide: continue
            X=skin(v,w,G,M); F=f
            if mir: X=X*MIR; F=f[:,::-1]
            if k.startswith('b_'): add(k,X,F,bone)
            else: c=np.clip((t*1000-1.6)/2.4,0,1)[:,None]; add(k,X,F,muscmat(),colors=(1-c)*[.72,.62,.48]+c*[.36,.035,.028])
HIDE=['m_FJ1446','m_FJ1447','m_FJ1464','b_scapula','m_FJ1500','m_FJ1504','m_FJ1506','m_FJ1507','m_FJ1508']
def eye(pitch): cam((0,0,0),(0,-np.sin(R(pitch)),np.cos(R(pitch))),62)
def sun(): light((-1.6,1.8,.2),(0,-.3,.5),.5,55,(1,.86,.7)); light((1.8,.6,1.8),(0,-.3,.4),1.2,22,(.75,.86,1))
if __name__=='__main__':
    lift,t,pitch,out,smp=int(sys.argv[1]),int(sys.argv[2]),float(sys.argv[3]),sys.argv[4],int(sys.argv[5]); w=int(sys.argv[6]) if len(sys.argv)>6 else 1280
    res=pickle.load(open('poses.pkl','rb')); reset(smp,(w,w*9//16)); sea(); putrod(lift,R(t)); flesh([(res[lift,'L'],False),(res[lift,t],True)],HIDE); sun(); eye(pitch); shot(out)
