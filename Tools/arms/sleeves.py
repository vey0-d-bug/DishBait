"""A jacket sleeve cut to the arm's own size, then draped by simulation while the arm moves from hanging to the rod."""
import sys; from poses import *; from scene import *
from scipy.ndimage import gaussian_filter1d, uniform_filter1d
PIV={'humerus':S,'ulna':E,'radius':RH,'hand':Wr,'mc1':J['mc1'],**{f'pp{k}':J[f'pp{k}'] for k in range(1,6)},**{f'mp{k}':J[f'mp{k}'] for k in range(2,6)},**{f'dp{k}':J[f'dp{k}'] for k in range(1,6)}}
def tween(M,t):
    o={'torso':M['torso']}
    for s in SEG[1:]:
        p=PAR[s]; Lr=np.linalg.inv(M[p])@M[s]; q=quat(Lr); q=q if q[0]>0 else -q; a=2*np.arccos(np.clip(q[0],-1,1)); ax=q[1:]/max(np.linalg.norm(q[1:]),1e-9); c=PIV[s]; end=(Lr@np.r_[c,1])[:3]; o[s]=o[p]@tr(rotm(ax,a*t),c,c+(end-c)*t)
    return o
NA,NL=88,140
def pattern(ease=(.017,.013,.010)):
    """Rings along shoulder, elbow, wrist; each a little wider than the arm it goes round."""
    wrist=Wr+(E-Wr)*.02; L1,L2=np.linalg.norm(E-S),np.linalg.norm(wrist-E); s=np.linspace(.055,L1+L2,NL); C=np.where((s<L1)[:,None],S+(E-S)/L1*s[:,None],E+(wrist-E)/L2*(s-L1)[:,None]); C=gaussian_filter1d(C,6,axis=0,mode='nearest'); T=np.gradient(C,axis=0); T/=np.linalg.norm(T,axis=1,keepdims=True)
    ref=np.array([0,0,1.]); u=ref-T*(T@ref)[:,None]; u/=np.linalg.norm(u,axis=1,keepdims=True); w=np.cross(T,u); arm_=SW[:,[SEG.index(x) for x in ('humerus','ulna','radius','hand')]].sum(1)>.8; P=SV[arm_]; Rr=np.zeros((NL,NA)); ang=np.arange(NA)*2*np.pi/NA
    for i in range(NL):
        d=P-C[i]; k=np.abs(d@T[i])<.007; d=d[k]; a=np.arctan2(d@w[i],d@u[i]); r_=np.linalg.norm(d-np.outer(d@T[i],T[i]),axis=1); k=r_<.085; a,r_=a[k],r_[k]
        df=np.abs((a[None]-ang[:,None]+np.pi)%(2*np.pi)-np.pi); Rr[i]=np.array([r_[q<.12].max() if (q<.12).any() else np.nan for q in df])
    for i in range(NL): x=Rr[i]; b=np.isnan(x); x[b]=np.interp(ang[b],ang[~b],x[~b],period=2*np.pi) if (~b).any() else .05
    Rr=gaussian_filter1d(gaussian_filter1d(Rr,5,axis=0,mode='nearest'),6,axis=1,mode='wrap'); f=s/s[-1]; e=np.interp(f,[0,.55,.9,.955,1],[ease[0],ease[1],ease[2]+.002,.004,.0035]); Rr=Rr+e[:,None]
    v=C[:,None]+Rr[...,None]*(np.cos(ang)[None,:,None]*u[:,None]+np.sin(ang)[None,:,None]*w[:,None]); F=[(i*NA+j,i*NA+(j+1)%NA,(i+1)*NA+(j+1)%NA,(i+1)*NA+j) for i in range(NL-1) for j in range(NA)]; return v.reshape(-1,3),np.array(F),np.repeat(f,NA)
def drape(o,q,out,move=24,settle=10):
    G,M=scanM(o); reset(1); sc=bpy.context.scene; v,F,f=pattern(); w=weights(v); idm={s:np.eye(4) for s in SEG}; keys=9
    arm_=np.isin(np.arange(len(SV)),np.unique(SF[(SW[:,[SEG.index(x) for x in SEG if x!='torso']].sum(1)>.35)[SF].any(1)])); FA=SF[arm_[SF].all(1)]; used=np.unique(FA); mp=np.full(len(SV),-1); mp[used]=np.arange(len(used)); FA=mp[FA]
    def make(nm,V,W_,F_):
        me=bpy.data.meshes.new(nm); fr=[skin(V,W_,G,tween(M,t)) for t in np.linspace(0,1,keys)]; me.from_pydata(fr[0][:,[0,2,1]].tolist(),[],F_[:,::-1].tolist()); ob=bpy.data.objects.new(nm,me); sc.collection.objects.link(ob); ob.shape_key_add(name='b')
        for i,X in enumerate(fr[1:],1): k=ob.shape_key_add(name=str(i)); k.data.foreach_set('co',X[:,[0,2,1]].astype('f4').ravel())
        for i in range(1,keys):
            k=ob.data.shape_keys.key_blocks[i]; c=1+move*i/(keys-1); st=move/(keys-1)
            for fr_,val in ((c-st,0),(c,1),(c+st,0 if i<keys-1 else 1)): k.value=val; k.keyframe_insert('value',frame=fr_)
        ad=ob.data.shape_keys.animation_data.action
        try: cs=ad.fcurves
        except AttributeError: cs=[c for l in ad.layers for st_ in l.strips for cb in st_.channelbags for c in cb.fcurves]
        for c in cs:
            for p in c.keyframe_points: p.interpolation='LINEAR'
        return ob
    a=make('arm',SV[used],SW[used],FA); m=a.modifiers.new('c','COLLISION'); a.collision.thickness_outer=.004; a.collision.cloth_friction=12
    s=make('sleeve',v,w,F); g=s.vertex_groups.new(name='pin'); pin=np.where(f<f.min()+.02,1,0)+np.where(f>.985,.9,0)+np.where((f>.93)&(f<=.985),.5,0)+np.where((f<=.93)&(f>=f.min()+.02),.28,0)
    for x in np.unique(pin): g.add(np.nonzero(pin==x)[0].tolist(),float(x),'REPLACE')
    m=s.modifiers.new('cloth','CLOTH'); c=m.settings; c.quality=5; c.mass=.32; c.tension_stiffness=c.compression_stiffness=28; c.shear_stiffness=9; c.bending_stiffness=3.5; c.tension_damping=c.compression_damping=12; c.shear_damping=6; c.bending_damping=.8; c.air_damping=2; c.vertex_group_mass='pin'; c.pin_stiffness=1.
    k=m.collision_settings; k.collision_quality=2; k.distance_min=.003; k.use_self_collision=True; k.self_distance_min=.002; m.point_cache.frame_start=1; m.point_cache.frame_end=1+move+settle; sc.frame_end=1+move+settle
    import time; T0=time.time()
    for fr_ in range(1,2+move+settle):
        sc.frame_set(fr_)
        if fr_%4==0: print("frame",fr_,round(time.time()-T0),flush=True)
    e=s.evaluated_get(bpy.context.evaluated_depsgraph_get()).to_mesh(); X=np.zeros(len(e.vertices)*3,'f4'); e.vertices.foreach_get('co',X); X=X.reshape(-1,3)[:,[0,2,1]]; np.savez(out,v=X,f=F,s=f); print('draped',out,X.min(0),X.max(0),np.isfinite(X).all())
if __name__=='__main__':
    import time; t0=time.time(); k=sys.argv[1]; drape(load()[k],None,f'sl6_{k}.npz'); print(round(time.time()-t0),'s')
