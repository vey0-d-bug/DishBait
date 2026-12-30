import bpy,numpy as np,pickle
bpy.ops.wm.read_factory_settings(use_empty=True); D='tackle/'; o={}
for f in ('DriftRod/DriftRod','DriftReel/DriftReel'): bpy.ops.import_scene.fbx(filepath=D+f+'.fbx')
for x in bpy.data.objects:
    if x.type!='MESH' or not x.name.endswith('_LOD0'): continue
    M=np.array(x.matrix_world); L=x.matrix_world.to_3x3(); me=x.data; v=np.zeros(len(me.vertices)*3); me.vertices.foreach_get('co',v); v=v.reshape(-1,3); v=v@np.array(L).T   # turned and scaled, about the part's own origin, as ItemForge does
    fs=[tuple(p.vertices) for p in me.polygons]; mi=[p.material_index for p in me.polygons]; o[x.name[:-5]]=(v,fs,mi,[m.name for m in me.materials]); print(x.name,len(v),v.min(0).round(3),v.max(0).round(3),np.array(x.location).round(3),[m.name for m in me.materials])
pickle.dump(o,open('drift.pkl','wb'))
