"""Makes one MetaHuman from one of Epic's ready-made characters and exports it for Unity.
Runs inside Unreal 5.9 (run.ps1 starts it). Settings come from the environment:
ANGLER_NAME, ANGLER_PRESET, ANGLER_OUT, ANGLER_STEPS (comma list, default all)."""
import json, os, time, traceback, unreal

NAME = os.environ.get("ANGLER_NAME", "TestAngler")
PRESET = os.environ.get("ANGLER_PRESET", "Walter")
OUT = os.environ["ANGLER_OUT"].replace("\\", "/").rstrip("/")
STEPS = os.environ.get("ANGLER_STEPS", "make,rig,textures,outfit,build,geometry,dcc,files,hair").split(",")
ROOT = "/Game/Anglers"
OPT = "/MetaHumanCharacter/Optional"
HAIR = [("Hair", "Hair_S_Casual"), ("Beards", "Beard_S_Full"), ("Eyebrows", "Eyebrows_M_Dense"), ("Eyelashes", "Eyelashes_S_Fine")]

E = unreal.EditorAssetLibrary
sub = unreal.get_editor_subsystem(unreal.MetaHumanCharacterEditorSubsystem)
log = {"name": NAME, "preset": PRESET, "steps": {}, "files": []}
os.makedirs(OUT, exist_ok=True)


def save_log():
    with open(OUT + "/report.json", "w") as f:
        json.dump(log, f, indent=1)


def step(name, work):
    """Runs one step, writes down how long it took, and keeps going after an error so that one run shows every problem."""
    if name not in STEPS:
        return
    t = time.time(); entry = {}
    try:
        entry["result"] = str(work())
        entry["ok"] = True
    except Exception as e:
        entry.update(ok=False, error=str(e), trace=traceback.format_exc())
        unreal.log_error("ANGLER %s failed: %s" % (name, e))
    entry["seconds"] = round(time.time() - t, 1)
    log["steps"][name] = entry
    unreal.log("ANGLER %s %s" % (name, entry))
    save_log()


path = ROOT + "/" + NAME
if not E.does_asset_exist(path):
    if not E.duplicate_asset(OPT + "/Presets/" + PRESET, path):
        raise RuntimeError("Could not copy the ready-made character " + PRESET)
who = unreal.load_asset(path)
if not sub.try_add_object_to_edit(who):
    raise RuntimeError("Could not open the character")


def rig():
    p = unreal.MetaHumanCharacterAutoRiggingRequestParams()
    p.blocking = True; p.report_progress = False; p.rig_type = unreal.MetaHumanRigType.JOINTS_AND_BLENDSHAPES
    sub.request_auto_rigging(who, p)
    E.save_loaded_asset(who, False)


def textures():
    p = unreal.MetaHumanCharacterTextureRequestParams()
    p.blocking = True; p.report_progress = False
    sub.request_texture_sources(who, p)
    E.save_loaded_asset(who, False)
    if not who.has_high_resolution_textures:
        raise RuntimeError("No high resolution textures came back. Is the editor signed in to Epic?")


def wear(slot, item):
    key = who.internal_collection.try_add_item_from_wardrobe_item(slot, unreal.load_asset(item))
    s = unreal.MetaHumanPipelineSlotSelection(slot_name=slot, selected_item=key)
    return who.internal_collection.default_instance.try_add_slot_selection(s)


def outfit():
    done = wear("Outfits", OPT + "/Clothing/WI_DefaultGarment")
    E.save_loaded_asset(who, False)
    return done


def build():
    if not sub.can_build_meta_human(who):
        raise RuntimeError("Unreal says that this character can't be built yet")
    p = unreal.MetaHumanCharacterEditorBuildParameters()
    p.pipeline_type = unreal.MetaHumanDefaultPipelineType.OPTIMIZED
    p.pipeline_quality = unreal.MetaHumanQualityLevel.HIGH
    p.absolute_build_path = ROOT + "/Built"
    p.common_folder_path = ROOT + "/Built/Common"
    p.enable_wardrobe_item_validation = False
    sub.build_meta_human(who, p)
    return len(E.list_assets(ROOT + "/Built", recursive=True))


def geometry():
    p = unreal.MetaHumanGeometryExportParams()
    p.project_path = ROOT + "/Geometry"
    p.head_skeletal_mesh = p.body_skeletal_mesh = p.full_body_skeletal_mesh = p.overwrite_existing_assets = True
    unreal.MetaHumanCharacterExportBlueprintLibrary.export_geometry(who, p)
    # The hair was made on the head that every new character starts with, so that head is needed to move the hair onto this one.
    plain = ROOT + "/Plain"
    base = unreal.load_asset(plain) if E.does_asset_exist(plain) else unreal.AssetToolsHelpers.get_asset_tools().create_asset(
        "Plain", ROOT, unreal.MetaHumanCharacter, unreal.new_object(type=unreal.MetaHumanCharacterFactoryNew))
    if not sub.try_add_object_to_edit(base):
        raise RuntimeError("Could not open the plain character")
    try:
        p.full_body_skeletal_mesh = False
        unreal.MetaHumanCharacterExportBlueprintLibrary.export_geometry(base, p)
    finally:
        sub.remove_object_to_edit(base)
    return E.list_assets(ROOT + "/Geometry", recursive=True)


def dcc():
    p = unreal.MetaHumanDCCExportParams()
    p.external_path = OUT + "/dcc"; p.bake_make_up = False; p.compress_in_zip_file = False
    os.makedirs(p.external_path, exist_ok=True)
    unreal.MetaHumanCharacterExportBlueprintLibrary.export_dcc(who, p)
    found = sorted(os.listdir(p.external_path))
    if not found:
        raise RuntimeError("The export wrote no files")
    return found


def write(asset, folder):
    """Meshes to FBX, textures to PNG. Anything else is skipped."""
    mesh = isinstance(asset, (unreal.SkeletalMesh, unreal.StaticMesh))
    if not mesh and not isinstance(asset, unreal.Texture2D):
        return False
    os.makedirs(folder, exist_ok=True)
    t = unreal.AssetExportTask()
    t.object = asset; t.filename = "%s/%s.%s" % (folder, asset.get_name(), "fbx" if mesh else "png")
    t.automated = True; t.prompt = False; t.replace_identical = True
    if mesh:
        o = unreal.FbxExportOption()
        o.ascii = False; o.level_of_detail = False; o.collision = False; o.vertex_color = True; o.export_morph_targets = True
        t.options = o
    good = unreal.Exporter.run_asset_export_task(t) and os.path.exists(t.filename)
    log["files"].append({"file": t.filename[len(OUT) + 1:], "ok": good, "bytes": os.path.getsize(t.filename) if good else 0})
    if not good:
        unreal.log_error("ANGLER could not export " + asset.get_path_name())
    return good


def write_all(folder, to, wanted=lambda name: True):
    n = 0
    for a in E.list_assets(folder, recursive=True):
        if wanted(a.rsplit("/", 1)[-1].split(".")[0]):
            n += bool(write(unreal.load_asset(a), to))
    return n


def files():
    n = write_all(ROOT + "/Built", OUT + "/built") + write_all(ROOT + "/Geometry", OUT + "/geometry")
    if not n:
        raise RuntimeError("There was nothing to export")
    return n


def hair():
    counts = {}
    for kind, name in HAIR:
        folder = "%s/Grooms/GroomAssets/%s/%s" % (OPT, kind, name)
        # Only the finest cards. The coarser ones can be made later if the game needs them.
        counts[name] = write_all(folder, OUT + "/hair/" + name, lambda n: "Mesh" not in n and "Helmet" not in n or n.endswith("LOD0"))
    return counts


for name, work in (("rig", rig), ("textures", textures), ("outfit", outfit), ("build", build),
                   ("geometry", geometry), ("dcc", dcc), ("files", files), ("hair", hair)):
    step(name, work)
sub.remove_object_to_edit(who)
E.save_directory(ROOT, only_if_is_dirty=True, recursive=True)
bad = [k for k, v in log["steps"].items() if not v["ok"]]
unreal.log("ANGLER finished, failed steps: %s" % (bad or "none"))
save_log()
