# Renders the eight campaign enemies as black silhouettes (placeholder art until each enemy has its own), one stance
# per rank, from a Mixamo mannequin (SourceArt/Fighter2's kick clips carry one) bulked up a little and posed with
# clips already in SourceArt. Higher ranks stand a little taller. Pure black on transparent; Unity lights them from
# behind. Writes <out_dir>/Silhouette_<RANK>.png (2x size, facing the camera three-quarters right); then:
#   python Tools/make_campaign_art.py <out_dir>
# which crops them, mirrors them to face left (they stand on the right of the VS screen) and draws the insignia.
# Run with Blender:
#   blender -b --factory-startup -P Tools/campaign_silhouettes.py -- <out_dir>
import bpy, sys, os, math
from mathutils import Vector

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
F1 = os.path.join(ROOT, "SourceArt", "Fighter1")
F2 = os.path.join(ROOT, "SourceArt", "Fighter2")
BODY = os.path.join(F2, "kick 1.fbx")
# Rank, pose (clip, frame; frame -1 = the last), height scale. Order matches Assets/Scripts/Core/CampaignRoster.cs.
RANKS = [("GRUNT", (F1, "Idle 1.fbx", 1), 0.95),
         ("SOLDIER", (F1, "Ready Idle.fbx", 1), 0.97),
         ("CORPORAL", (F2, "kick 2.fbx", 1), 0.98),
         ("SERGEANT", (F1, "Body Block.fbx", 27), 1.0),
         ("LIEUTENANT", (F2, "forward kick.fbx", 1), 1.01),
         ("CAPTAIN", (F1, "Ready Idle.fbx", 40), 1.03),
         ("COMMANDER", (F1, "Sit To Stand.fbx", -1), 1.05),
         ("GENERAL", (F1, "Stand To Sit.fbx", 1), 1.08)]
BULK = 1.15          # wider than the mannequin: soldiers, not dancers

out_dir = sys.argv[sys.argv.index('--') + 1]
os.makedirs(out_dir, exist_ok=True)
bpy.ops.wm.read_factory_settings(use_empty=True)
sc = bpy.context.scene


def import_fbx(path):
    before = set(bpy.data.objects)
    bpy.ops.import_scene.fbx(filepath=path)
    return [o for o in bpy.data.objects if o not in before]


body = import_fbx(BODY)
arm = [o for o in body if o.type == 'ARMATURE'][0]
black = bpy.data.materials.new("Black")
black.diffuse_color = (0, 0, 0, 1)
for m in (o for o in body if o.type == 'MESH'):
    m.data.materials.clear()
    m.data.materials.append(black)
base_scale = arm.scale.copy()

sc.render.engine = 'BLENDER_WORKBENCH'
sc.display.shading.light = 'FLAT'
sc.display.shading.color_type = 'MATERIAL'
sc.render.film_transparent = True
sc.render.resolution_x, sc.render.resolution_y = 1024, 1024
sc.view_settings.view_transform = 'Standard'
cam = bpy.data.objects.new("C", bpy.data.cameras.new("C")); sc.collection.objects.link(cam); sc.camera = cam
cam.data.type = 'ORTHO'; cam.data.ortho_scale = 2.6
a = math.radians(-40)
cam.location = Vector((0, 0, 1.15)) + Vector((math.sin(a) * 6, -math.cos(a) * 6, 0.3))
cam.rotation_euler = (math.radians(87), 0, a)

clips = {}
for rank, (folder, clip, frame), height in RANKS:
    path = os.path.join(folder, clip)
    if path not in clips:
        objs = import_fbx(path)
        act = [o for o in objs if o.type == 'ARMATURE'][0].animation_data.action
        act.use_fake_user = True
        for o in objs:
            bpy.data.objects.remove(o)
        clips[path] = act
    act = clips[path]
    ad = arm.animation_data or arm.animation_data_create()
    ad.action = act
    if getattr(act, "slots", None):
        ad.action_slot = act.slots[0]
    sc.frame_set(int(act.frame_range[1]) if frame < 0 else frame)
    arm.scale = (base_scale.x * BULK * height, base_scale.y * BULK * height, base_scale.z * height)
    arm.location = Vector()
    bpy.context.view_layer.update()
    hips = arm.matrix_world @ arm.pose.bones['mixamorig:Hips'].head
    arm.location = Vector((-hips.x, -hips.y, 0))       # centred on the camera; feet stay on the floor
    bpy.context.view_layer.update()
    sc.render.filepath = os.path.join(out_dir, f"Silhouette_{rank}.png")
    bpy.ops.render.render(write_still=True)
print("done")
