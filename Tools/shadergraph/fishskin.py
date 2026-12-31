# python Tools/shadergraph/fishskin.py   Writes Assets/_Project/Shaders/FishSkin.shadergraph: skin with a wet film on top that has its own normal map.
# With the word fins behind it: FishFins.shadergraph, the same skin for fins. They are seen from both sides and let light through where the picture _ClearMap is white: a fine grain of holes that changes every frame, which TAA and DLSS
# turn into an even veil. That way fins stay solid things for depth, haze and movement, which a transparent material would not be.
# With the word cornea: FishCornea.shadergraph, the clear dome over an eye. Its mirror is never stronger than _MirrorMost, or the steep rim of the dome would show the surroundings as a bright crescent.
# It starts from the StackLit sample in Unity's HDRP package, keeps its outputs and settings, and puts one node with our maps in front of them.
import glob, json, os, sys, uuid
FINS = 'fins' in sys.argv[1:]; CORNEA = 'cornea' in sys.argv[1:]
root = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..')
src = glob.glob(os.path.join(root, 'Library/PackageCache/com.unity.render-pipelines.high-definition@*/Samples~/MaterialSamples/Materials/Stacklit/CoatedCarbonFiber_Stacklit.shadergraph'))[0]
text = open(src, encoding='utf8').read(); dec = json.JSONDecoder(); i = 0; objs = []
while i < len(text):
    while i < len(text) and text[i].isspace(): i += 1
    if i >= len(text): break
    o, i = dec.raw_decode(text, i); objs.append(o)
by = {o['m_ObjectId']: o for o in objs}; graph = objs[0]; SG = 'UnityEditor.ShaderGraph.'
CALLED = 'FishFins' if FINS else 'FishCornea' if CORNEA else 'FishSkin'
name = uuid.UUID('b2d6a3f0-9c1b-4d52-8a77-31e0c5d9e614' if FINS else 'd90b7c52-3f0e-4c1a-b6a4-7a52e8c1f0b3' if CORNEA else '6f1c1c1e-5b0f-4f43-9d0a-0f1a4c5e7d21'); count = 0
def new():
    global count; count += 1; return uuid.uuid5(name, str(count)).hex
kind = lambda o: o['m_Type'].split('.')[-1]
# Two outputs more than the sample has, for the thin film that makes silver fish shimmer. They are copies of an output that takes one number.
import copy
one = next(o for o in objs if kind(o) == 'BlockNode' and o['m_Name'] == 'SurfaceDescription.CoatMask')
for block, shown in (('IridescenceMask', 'Iridescence Mask'), ('IridescenceThickness', 'Iridescence Thickness')) + ((('AlphaClipThreshold', 'Alpha Clip Threshold'),) if FINS else ()):
    b, s = copy.deepcopy(one), copy.deepcopy(by[one['m_Slots'][0]['m_Id']]); b['m_ObjectId'], s['m_ObjectId'] = new(), new(); b['m_Name'] = b['m_SerializedDescriptor'] = 'SurfaceDescription.' + block; b['m_Slots'] = [{'m_Id': s['m_ObjectId']}]
    s.update(m_DisplayName=shown, m_ShaderOutputName=block, m_Value=0.0, m_DefaultValue=0.0); objs += [b, s]; by[b['m_ObjectId']], by[s['m_ObjectId']] = b, s; graph['m_FragmentContext']['m_Blocks'].append({'m_Id': b['m_ObjectId']})
if FINS:
    # Light that shines through from behind: how much, how thick the fin is there, and the kind of flesh. The last one stays unwired: then it reads the profile that HDMaterial.SetDiffusionProfile puts into the material.
    paint = next(o for o in objs if kind(o) == 'BlockNode' and o['m_Name'] == 'SurfaceDescription.BaseColor')
    for block, shown, like in (('TransmissionTint', 'Transmission Tint', paint), ('Thickness', 'Thickness', one), ('DiffusionProfileHash', 'Diffusion Profile', one)):
        b, s = copy.deepcopy(like), copy.deepcopy(by[like['m_Slots'][0]['m_Id']]); b['m_ObjectId'], s['m_ObjectId'] = new(), new(); b['m_Name'] = b['m_SerializedDescriptor'] = 'SurfaceDescription.' + block; b['m_Slots'] = [{'m_Id': s['m_ObjectId']}]; s.update(m_DisplayName=shown, m_ShaderOutputName=block)
        if block == 'DiffusionProfileHash': s = {'m_SGVersion': 0, 'm_Type': 'UnityEditor.Rendering.HighDefinition.DiffusionProfileInputMaterialSlot', 'm_ObjectId': s['m_ObjectId'], 'm_Id': 0, 'm_DisplayName': shown, 'm_SlotType': 0, 'm_Hidden': False, 'm_ShaderOutputName': block, 'm_StageCapability': 2, 'm_Value': 0.0, 'm_DefaultValue': 0.0, 'm_Labels': [], 'm_DiffusionProfile': {'selectedEntry': 0, 'popupEntries': []}, 'm_SerializedDiffusionProfile': '', 'm_Version': 0}
        objs += [b, s]; by[b['m_ObjectId']], by[s['m_ObjectId']] = b, s; graph['m_FragmentContext']['m_Blocks'].append({'m_Id': b['m_ObjectId']})
# Keep the outputs, the target and its settings.
drop = {'SurfaceDescription.Anisotropy'}; blocks = {o['m_Name']: o for o in objs if kind(o) == 'BlockNode' and o['m_Name'] not in drop}
keep = [graph] + [o for o in objs if kind(o) == 'HDTarget' or 'Rendering.HighDefinition.ShaderGraph' in o['m_Type'] and kind(o) != 'HDTarget'] + list(blocks.values()) + [by[s['m_Id']] for b in blocks.values() for s in b['m_Slots']]
for o in keep:
    if kind(o) == 'StackLitData': o['m_Anisotropy'] = False; o['m_Iridescence'] = True; o['m_RecomputeStackPerLight'] = False; o['m_Transmission'] = FINS; o['m_Coat'] = o['m_CoatNormal'] = o['m_Iridescence'] = not CORNEA
    if kind(o) == 'SystemData' and CORNEA: o['m_SurfaceType'] = 1; o['m_RenderingPass'] = 4  # transparent
    if kind(o) == 'LightingData': o['m_SpecularAA'] = True
    if kind(o) == 'SystemData' and FINS: o['m_AlphaTest'] = True; o['m_DoubleSidedMode'] = 2  # the normal turns with the side one sees
used = {o['m_ObjectId'] for o in keep}; target = next(o for o in keep if kind(o) == 'HDTarget'); target['m_Datas'] = [d for d in target['m_Datas'] if d['m_Id'] in used]

def value(o, out, id_, what, side, val=None, label=None):
    v = {'Vector1': 0.0, 'Vector2': {'x': 0.0, 'y': 0.0}, 'Vector3': {'x': 0.0, 'y': 0.0, 'z': 0.0}, 'Vector4': {'x': 0.0, 'y': 0.0, 'z': 0.0, 'w': 0.0}}[what]
    return {'m_SGVersion': 0, 'm_Type': SG + what + 'MaterialSlot', 'm_ObjectId': new(), 'm_Id': id_, 'm_DisplayName': label or out, 'm_SlotType': side, 'm_Hidden': False, 'm_ShaderOutputName': out, 'm_StageCapability': 3, 'm_Value': v, 'm_DefaultValue': v, 'm_Labels': []}
def node(type_, title, slots, x, y, **more):
    return {'m_SGVersion': 0, 'm_Type': SG + type_, 'm_ObjectId': new(), 'm_Group': {'m_Id': ''}, 'm_Name': title, 'm_DrawState': {'m_Expanded': True, 'm_Position': {'serializedVersion': '2', 'x': x, 'y': y, 'width': 200.0, 'height': 34.0}}, 'm_Slots': [{'m_Id': s['m_ObjectId']} for s in slots], 'synonyms': [], 'm_Precision': 0, 'm_PreviewExpanded': False, 'm_DismissedVersion': 0, 'm_PreviewMode': 0, 'm_CustomColors': {'m_SerializableColors': []}, **more}
def prop(ref, title, type_, **more):
    return {'m_SGVersion': 1 if type_ == 'Vector1' else 3 if type_ == 'Color' else 0, 'm_Type': SG + 'Internal.' + type_ + 'ShaderProperty', 'm_ObjectId': new(), 'm_Guid': {'m_GuidSerialized': str(uuid.UUID(new()))}, 'm_Name': title, 'm_DefaultRefNameVersion': 1, 'm_RefNameGeneratedByDisplayName': title, 'm_DefaultReferenceName': ref, 'm_OverrideReferenceName': ref, 'm_GeneratePropertyBlock': True, 'm_UseCustomSlotLabel': False, 'm_CustomSlotLabel': '', 'm_DismissedVersion': 0, 'm_Precision': 0, 'overrideHLSLDeclaration': False, 'hlslDeclarationOverride': 0, 'm_Hidden': False, 'm_PerRendererData': False, 'm_customAttributes': [], **more}
tex = lambda ref, title, kind_: prop(ref, title, 'Texture2D', m_Value={'m_SerializedTexture': '', 'm_Guid': ''}, isMainTexture=ref == '_BaseColorMap', useTilingAndOffset=False, useTexelSize=True, m_Modifiable=True, m_DefaultType=kind_)
num = lambda ref, title, v, lo=0.0, hi=1.0: prop(ref, title, 'Vector1', m_Value=v, m_FloatType=1, m_RangeValues={'x': lo, 'y': hi}, m_SliderType=0, m_SliderPower=3.0, m_EnumType=0, m_CSharpEnumString='', m_EnumNames=['Default'], m_EnumValues=[0])

props = [('BaseMap', tex('_BaseColorMap', 'Skin colour', 0)), ('NormalMap', tex('_NormalMap', 'Scales', 3)), ('MaskMap', tex('_MaskMap', 'Metal, occlusion, smoothness', 0)), ('FilmMap', tex('_CoatNormalMap', 'Wet film', 3)),
    ('ScaleDepth', num('_NormalScale', 'Scale depth', 1.0, 0, 2)), ('FilmDepth', num('_CoatNormalScale', 'Film depth', 1.0, 0, 2)), ('FilmShare', num('_CoatMask', 'Film strength', .3)), ('FilmSmooth', num('_CoatSmoothness', 'Film smoothness', .9)), ('FilmIor', num('_CoatIor', 'Film index of refraction', 1.34, 1, 2)), ('Lid', num('_LidFade', 'Eyelid', 0.0)),
    ('Shade', prop('_BaseColor', 'Shade', 'Color', m_Value={'r': 1.0, 'g': 1.0, 'b': 1.0, 'a': 1.0}, isMainColor=True, m_ColorMode=0)), ('ThinMap', tex('_ThinFilmMap', 'Thin film, 230 to 430 nm', 0)), ('Shimmer', num('_ThinFilm', 'Thin film strength', 0.0)),
    ('ToothMap', tex('_ToothNormalMap', 'Shark skin', 3)), ('ToothMask', tex('_ToothMaskMap', 'Shark skin, metal, occlusion, smoothness', 0)), ('Teeth', num('_ToothScale', 'Shark skin strength', 0.0, 0, 2)),
    ('ByScale', num('_CoatByScale', 'Film breaks up over the scales', 0.0)), ('GapAt', num('_ScaleGap', 'Skin smoothness that counts as a gap', .5)), ('MidAt', num('_ScaleMiddle', 'Skin smoothness that counts as a scale', .8)), ('Rim', num('_ThinFilmRim', 'Shimmer only at the rim', 0.0)), ('FromMask', num('_CoatFromMask', 'Film strength and smoothness from the mask, blue and alpha', 0.0))]
if CORNEA: props += [('MirrorIor', num('_MirrorIor', 'Index of refraction', 1.39, 1, 2)), ('MirrorMost', num('_MirrorMost', 'Strongest mirror', .055))]
if FINS: props += [('ClearMap', tex('_ClearMap', 'See-through, white lets light pass', 1)), ('ClearShare', num('_ClearShare', 'How see-through', 0.0)), ('ThickMap', tex('_FinThicknessMap', 'Thickness, white is thick', 0)), ('Through', num('_FinGlow', 'Light from behind', 0.0))]
outs = [('Base', 'Vector3', 'BaseColor'), ('Normal', 'Vector3', 'NormalTS'), ('Metal', 'Vector1', 'Metallic'), ('Occl', 'Vector1', 'Occlusion'), ('Smooth', 'Vector1', 'Smoothness'), ('Film', 'Vector3', 'CoatNormalTS'), ('Share', 'Vector1', 'CoatMask'), ('Gloss', 'Vector1', 'CoatSmoothness'), ('Ior', 'Vector1', 'CoatIor'), ('Thin', 'Vector1', 'IridescenceMask'), ('ThinNm', 'Vector1', 'IridescenceThickness')]
body = '''float4 c = SAMPLE_TEXTURE2D(BaseMap.tex, BaseMap.samplerstate, UV.xy), m = SAMPLE_TEXTURE2D(MaskMap.tex, MaskMap.samplerstate, UV.xy);
// An eyelid gets darker towards the eye. Its second coordinates say how close that is: 0 at the eye.
float dark = lerp(0.42, 1.0, smoothstep(0.0, 0.55, UV1.x));
Base = c.rgb * Shade.rgb * lerp(1.0, dark, Lid); Metal = m.r; Occl = m.g; Smooth = m.a;
Normal = UnpackNormalScale(SAMPLE_TEXTURE2D(NormalMap.tex, NormalMap.samplerstate, UV.xy), ScaleDepth);
Film = UnpackNormalScale(SAMPLE_TEXTURE2D(FilmMap.tex, FilmMap.samplerstate, UV.xy), FilmDepth);
// The newest fish say in their mask how strong and how smooth the film is, in blue and alpha. For the others it is worked out:
// over the scales the film is glossy, in the gaps between them it is dull, so a long glare breaks into glints: roughness 0.2 and 0.5.
Share = FilmShare * lerp(1.0, m.b, FromMask); Gloss = lerp(FilmSmooth, lerp(lerp(0.50, 0.80, smoothstep(GapAt, MidAt, m.a)), m.a, FromMask), ByScale); Ior = FilmIor;
// HDRP wants micrometres and takes the film for one with an index of 1.5 (path 3 x thickness). Slime has 1.33 (path 2.66 x thickness), hence the share. The picture says 230 nm at black and 430 at white.
float graze = 1.0 - saturate(abs(dot(Normal, normalize(View.xyz)))); Thin = Shimmer * lerp(1.0, graze * graze * graze, Rim); ThinNm = lerp(230.0, 430.0, SAMPLE_TEXTURE2D(ThinMap.tex, ThinMap.samplerstate, UV.xy).r) * 0.001 * 1.33 / 1.5;
// Shark skin: tiny teeth, 32 to a tile of the second coordinates. They fade out where a pixel holds more than one of them, and the simpler models without second coordinates have none.
float near = Teeth * step(1e-6, dot(UV1.xy, UV1.xy));
#ifndef SHADER_STAGE_RAY_TRACING
near *= saturate(2.0 - length(fwidth(UV1.xy)) * 48.0);
#endif
Normal = normalize(float3(Normal.xy + UnpackNormalScale(SAMPLE_TEXTURE2D(ToothMap.tex, ToothMap.samplerstate, UV1.xy), 1.0).xy * near, Normal.z));
Occl *= lerp(1.0, SAMPLE_TEXTURE2D(ToothMask.tex, ToothMask.samplerstate, UV1.xy).g, saturate(near));'''
if FINS:
    outs += [('Solid', 'Vector1', 'Alpha'), ('Cut', 'Vector1', 'AlphaClipThreshold'), ('Glow', 'Vector3', 'TransmissionTint'), ('Thick', 'Vector1', 'Thickness')]
    body += '''
Solid = 1.0 - SAMPLE_TEXTURE2D(ClearMap.tex, ClearMap.samplerstate, UV.xy).r * ClearShare; Cut = 0.5;
Glow = Through.xxx; Thick = SAMPLE_TEXTURE2D(ThickMap.tex, ThickMap.samplerstate, UV.xy).r;
#if !defined(SHADER_STAGE_RAY_TRACING) && !defined(SHADERGRAPH_PREVIEW)
Cut = clamp(InterleavedGradientNoise(Screen.xy * _ScreenSize.xy, (int)_TaaFrameInfo.z), 0.02, 0.98);
#endif'''
if CORNEA:
    outs += [('Solid', 'Vector1', 'Alpha'), ('Mirror', 'Vector1', 'DielectricIor')]
    body += '''
// HDRP makes the rim of a mirror 50 times as strong as its middle, but at most 1. Where that would come out above the limit, the middle is lowered until the sum hits it.
float edge = pow(1.0 - saturate(abs(dot(Normal, normalize(View.xyz)))), 5.0), f0 = (MirrorIor - 1.0) / (MirrorIor + 1.0); f0 *= f0; if (f0 + (1.0 - f0) * edge > MirrorMost) f0 = min(f0, MirrorMost / (1.0 + 49.0 * edge));
Mirror = (1.0 + sqrt(f0)) / (1.0 - sqrt(f0)); Solid = Shade.a;'''
made = []; edges = []; fslots = []; link = lambda a, ai, b, bi: edges.append({'m_OutputSlot': {'m_Node': {'m_Id': a}, 'm_SlotId': ai}, 'm_InputSlot': {'m_Node': {'m_Id': b}, 'm_SlotId': bi}})
pending = []; sid = 0
for k in range(2):
    s = value(None, 'UV' if k == 0 else 'UV1', sid, 'Vector4', 0); fslots.append(s); o = value(None, 'Out', 0, 'Vector4', 1); u = node('UVNode', 'UV', [o], -900.0, -200.0 + 130 * k, m_OutputChannel=k); made += [o, u]; pending.append((u['m_ObjectId'], sid)); sid += 1
# Where the eye is, seen from the skin itself (3 is tangent space).
s = value(None, 'View', sid, 'Vector3', 0); fslots.append(s); o = value(None, 'Out', 0, 'Vector3', 1); u = node('ViewDirectionNode', 'View Direction', [o], -900.0, -460.0, m_Space=3); u['m_SGVersion'] = 1; made += [o, u]; pending.append((u['m_ObjectId'], sid)); sid += 1
if FINS:
    s = value(None, 'Screen', sid, 'Vector4', 0); fslots.append(s); o = value(None, 'Out', 0, 'Vector4', 1); u = node('ScreenPositionNode', 'Screen Position', [o], -900.0, -330.0, m_ScreenSpaceType=0); made += [o, u]; pending.append((u['m_ObjectId'], sid)); sid += 1
for n, (arg, p) in enumerate(props):
    texture = p['m_Type'].endswith('Texture2DShaderProperty'); colour = p['m_Type'].endswith('ColorShaderProperty')
    s = {'m_SGVersion': 0, 'm_Type': SG + 'Texture2DInputMaterialSlot', 'm_ObjectId': new(), 'm_Id': sid, 'm_DisplayName': arg, 'm_SlotType': 0, 'm_Hidden': False, 'm_ShaderOutputName': arg, 'm_StageCapability': 3, 'm_BareResource': False, 'm_Texture': {'m_SerializedTexture': '', 'm_Guid': ''}, 'm_DefaultType': 0} if texture else value(None, arg, sid, 'Vector4' if colour else 'Vector1', 0)
    o = {'m_SGVersion': 0, 'm_Type': SG + 'Texture2DMaterialSlot', 'm_ObjectId': new(), 'm_Id': 0, 'm_DisplayName': p['m_Name'], 'm_SlotType': 1, 'm_Hidden': False, 'm_ShaderOutputName': 'Out', 'm_StageCapability': 3, 'm_BareResource': False} if texture else value(None, 'Out', 0, 'Vector4' if colour else 'Vector1', 1, label=p['m_Name'])
    q = node('PropertyNode', 'Property', [o], -900.0, 80.0 + 45 * n, m_Property={'m_Id': p['m_ObjectId']}); fslots.append(s); made += [p, o, q]; pending.append((q['m_ObjectId'], sid)); sid += 1
first = sid
for k, (out, what, _) in enumerate(outs): fslots.append(value(None, out, first + k, what, 1))
f = node('CustomFunctionNode', CALLED + ' (Custom Function)', fslots, -480.0, 60.0, m_SourceType=1, m_FunctionName=CALLED, m_FunctionSource='', m_FunctionSourceUsePragmas=True, m_FunctionBody=body); f['m_SGVersion'] = 1; f['synonyms'] = ['code', 'HLSL']; made += fslots + [f]
for a, s in pending: link(a, 0, f['m_ObjectId'], s)
for k, (_, _, block) in enumerate(outs): link(f['m_ObjectId'], first + k, blocks['SurfaceDescription.' + block]['m_ObjectId'], 0)

category = {'m_SGVersion': 0, 'm_Type': SG + 'CategoryData', 'm_ObjectId': new(), 'm_Name': '', 'm_ChildObjectList': [{'m_Id': p['m_ObjectId']} for _, p in props]}; ids = {o['m_ObjectId'] for o in blocks.values()}
graph.update(m_Properties=[{'m_Id': p['m_ObjectId']} for _, p in props], m_Keywords=[], m_Dropdowns=[], m_CategoryData=[{'m_Id': category['m_ObjectId']}], m_GroupDatas=[], m_StickyNoteDatas=[], m_Edges=edges, m_SubDatas=[], m_Path='Leviathan', m_Nodes=[{'m_Id': o['m_ObjectId']} for o in list(blocks.values()) + [x for x in made if x['m_Type'].endswith('Node')]])
for c in ('m_VertexContext', 'm_FragmentContext'): graph[c]['m_Blocks'] = [b for b in graph[c]['m_Blocks'] if b['m_Id'] in ids]
every = keep + made + [category]; have = {o['m_ObjectId'] for o in every}; assert len(have) == len(every), 'an id was used twice'
def check(x):
    if isinstance(x, dict):
        if list(x) == ['m_Id'] and x['m_Id'] and x['m_Id'] not in have: raise SystemExit('missing object ' + x['m_Id'])
        for v in x.values(): check(v)
    elif isinstance(x, list):
        for v in x: check(v)
for o in every: check(o)
out = os.path.join(root, 'Assets/_Project/Shaders', CALLED + '.shadergraph') if 'FISHSKIN_OUT' not in os.environ else os.environ['FISHSKIN_OUT']
open(out, 'w', encoding='utf8', newline='\n').write('\n\n'.join(json.dumps(o, indent=4) for o in every) + '\n'); print(len(every), 'objects,', len(edges), 'links ->', os.path.basename(out))
