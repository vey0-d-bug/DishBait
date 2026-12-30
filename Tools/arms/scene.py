import bpy, numpy as np, math
from mathutils import Matrix, Vector
def reset(samples=48,res=(1200,800)):
    bpy.ops.wm.read_factory_settings(use_empty=True); s=bpy.context.scene; s.render.engine='CYCLES'; s.cycles.device='CPU'; s.cycles.samples=samples; s.cycles.use_denoising=True
    try: s.cycles.denoiser='OPENIMAGEDENOISE'
    except Exception as e: print(e)
    s.render.resolution_x,s.render.resolution_y=res; s.view_settings.view_transform='AgX'; return s
def mat(name,col,rough=.5,sss=0,coat=0,metal=0,bump=None,scol=None):
    m=bpy.data.materials.get(name)
    if m: return m
    m=bpy.data.materials.new(name); m.use_nodes=True; n=m.node_tree.nodes; l=m.node_tree.links; b=n['Principled BSDF']; I=b.inputs
    I['Base Color'].default_value=(*col,1); I['Roughness'].default_value=rough; I['Metallic'].default_value=metal
    if sss: I['Subsurface Weight'].default_value=sss; I['Subsurface Radius'].default_value=scol or (1,.3,.15); I['Subsurface Scale'].default_value=.006
    if coat: I['Coat Weight'].default_value=coat; I['Coat Roughness'].default_value=.2
    if bump:
        sc,st=bump; t=n.new('ShaderNodeTexNoise'); t.inputs['Scale'].default_value=sc; t.inputs['Detail'].default_value=6; bp=n.new('ShaderNodeBump'); bp.inputs['Strength'].default_value=st; bp.inputs['Distance'].default_value=.0006; l.new(t.outputs[0],bp.inputs['Height']); l.new(bp.outputs[0],I['Normal'])
        r=n.new('ShaderNodeMapRange'); r.inputs['To Min'].default_value=.75; r.inputs['To Max'].default_value=1.2; l.new(t.outputs[0],r.inputs['Value']); mx=n.new('ShaderNodeVectorMath'); mx.operation='SCALE'; mx.inputs[0].default_value=col; l.new(r.outputs[0],mx.inputs['Scale']); l.new(mx.outputs[0],I['Base Color'])
    return m
def add(name,v,f,m,smooth=True,sub=0,colors=None):
    v=np.asarray(v,float); P=v[:,[0,2,1]]; F=np.asarray(f)[:,::-1]
    me=bpy.data.meshes.new(name); me.from_pydata(P.tolist(),[],F.tolist()); me.update(); o=bpy.data.objects.new(name,me); bpy.context.collection.objects.link(o)
    if smooth: me.polygons.foreach_set('use_smooth',[True]*len(F))
    if colors is not None: a=me.color_attributes.new('Col','FLOAT_COLOR','POINT'); a.data.foreach_set('color',np.c_[colors,np.ones(len(colors))].ravel().astype('f'))
    o.data.materials.append(m)
    if sub: x=o.modifiers.new('s','SUBSURF'); x.levels=x.render_levels=sub
    return o
def cam(eye,look,fov,up=(0,1,0),vert=True):
    s=bpy.context.scene; c=bpy.data.cameras.new('c'); o=bpy.data.objects.new('c',c); bpy.context.collection.objects.link(o); e=Vector((eye[0],eye[2],eye[1])); l=Vector((look[0],look[2],look[1])); o.location=e; o.rotation_euler=(l-e).to_track_quat('-Z','Y').to_euler(); c.sensor_fit='VERTICAL' if vert else 'AUTO'; c.angle=math.radians(fov); c.clip_start=.01; s.camera=o; return o
def light(p,look,size,power,col=(1,1,1)):
    d=bpy.data.lights.new('l','AREA'); d.size=size; d.energy=power; d.color=col; o=bpy.data.objects.new('l',d); bpy.context.collection.objects.link(o); e=Vector((p[0],p[2],p[1])); l=Vector((look[0],look[2],look[1])); o.location=e; o.rotation_euler=(l-e).to_track_quat('-Z','Y').to_euler(); return o
def world(col,st=1): w=bpy.data.worlds.new('w'); bpy.context.scene.world=w; w.use_nodes=True; w.node_tree.nodes['Background'].inputs[0].default_value=(*col,1); w.node_tree.nodes['Background'].inputs[1].default_value=st
def shot(path): s=bpy.context.scene; s.render.filepath=path; bpy.ops.render.render(write_still=True)
