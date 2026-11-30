# Renders LANKYLEGS' character select animation (based on Tools/fighter1_menu_frames.py, SENTRY's):
#   Seated_NNN   waiting on the bench: the start of "Sitting Talking", blended back to its first frame so it loops
#   StandUp_NN   "Sit To Stand" (played when he is picked), eased in from the seated pose
#   SitDown_NN   "Stand To Sit" (played when the pick is cleared), eased back into the seated pose
#   Idle_NNN     "Idle 1", looped while he stays picked
# The body is the same as in his arena frames (Tools/fighter2_arena_frames.py): the mannequin his kick clips came
# with, legs stretched, cyborg colours. The sitting / standing clips are borrowed from SENTRY (SourceArt/Fighter1)
# until LANKYLEGS has his own. Rendered from SENTRY's camera angle; make_fighter2_menu_frames.py mirrors the frames,
# since he sits on the front-right bench facing into the room. Every frame is stood on one floor level (his longer
# legs would otherwise push his feet through it), with his feet planted and, while seated, his hips over one spot.
# The seated hip position goes to anchors.json.
# Run with Blender:
#   blender -b --factory-startup -P Tools/fighter2_menu_frames.py -- <out_dir> [test]
# then:  python Tools/make_fighter2_menu_frames.py <out_dir>
import bpy, sys, math, os, json
from mathutils import Vector
from bpy_extras.object_utils import world_to_camera_view

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OWN = os.path.join(ROOT, "SourceArt", "Fighter2")
BORROWED = os.path.join(ROOT, "SourceArt", "Fighter1")
BODY_CLIP = "kick 1.fbx"
SEATED_CLIP, SEATED_LAST = os.path.join(BORROWED, "Sitting Talking.fbx"), 240
STAND_UP = os.path.join(BORROWED, "Sit To Stand.fbx")
SIT_DOWN = os.path.join(BORROWED, "Stand To Sit.fbx")
IDLE, IDLE_LAST = os.path.join(BORROWED, "Idle 1.fbx"), 121
LEG_STRETCH = 1.22                  # as in fighter2_arena_frames.py
PX_PER_METRE = 440                  # render resolution (the frames end up about 1/1.7 of this)
ORTHO = 2.8

args = sys.argv[sys.argv.index('--') + 1:]
out_dir = args[0]
test = len(args) > 1 and args[1] == 'test'
os.makedirs(out_dir, exist_ok=True)

bpy.ops.wm.read_factory_settings(use_empty=True)
sc = bpy.context.scene


def import_fbx(path):
    before = set(bpy.data.objects)
    bpy.ops.import_scene.fbx(filepath=path)
    return [o for o in bpy.data.objects if o not in before]


def fcurves(action):
    if hasattr(action, "layers") and action.layers:
        out = []
        for layer in action.layers:
            for strip in layer.strips:
                for slot in action.slots:
                    bag = strip.channelbag(slot)
                    if bag:
                        out += list(bag.fcurves)
        return out
    return list(action.fcurves)


def hips_rest_height(armature):
    return armature.data.bones['mixamorig:Hips'].head_local.length


body_objs = import_fbx(os.path.join(OWN, BODY_CLIP))
arm = [o for o in body_objs if o.type == 'ARMATURE'][0]
OUR_HIPS = hips_rest_height(arm)


def load_borrowed(path):
    """Another fighter's clip, with its hip travel rescaled to this body."""
    objs = import_fbx(path)
    their = [o for o in objs if o.type == 'ARMATURE'][0]
    act = their.animation_data.action
    act.use_fake_user = True
    k = OUR_HIPS / hips_rest_height(their)
    for fc in fcurves(act):
        if fc.data_path == 'pose.bones["mixamorig:Hips"].location':
            for kp in fc.keyframe_points:
                kp.co[1] *= k
                kp.handle_left[1] *= k
                kp.handle_right[1] *= k
    for o in objs:
        bpy.data.objects.remove(o)
    return act


SEATED_ACT = load_borrowed(SEATED_CLIP)
STAND_ACT = load_borrowed(STAND_UP)
SIT_ACT = load_borrowed(SIT_DOWN)
IDLE_ACT = load_borrowed(IDLE)


def material(name, base, metallic, roughness, emission=None, strength=0.0):
    m = bpy.data.materials.new(name)
    try:
        m.use_nodes = True
    except Exception:
        pass
    bsdf = m.node_tree.nodes.get('Principled BSDF')
    bsdf.inputs['Base Color'].default_value = (*base, 1)
    bsdf.inputs['Metallic'].default_value = metallic
    bsdf.inputs['Roughness'].default_value = roughness
    if emission:
        bsdf.inputs['Emission Color'].default_value = (*emission, 1)
        bsdf.inputs['Emission Strength'].default_value = strength
    return m


SHELL = material("Shell", (0.10, 0.11, 0.14), 0.8, 0.32)
JOINTS = material("Joints", (0.02, 0.5, 0.65), 0.2, 0.3, emission=(0.1, 0.85, 1.0), strength=4.0)
for m in (o for o in body_objs if o.type == 'MESH'):
    m.data.materials.clear()
    m.data.materials.append(JOINTS if "Joint" in m.name else SHELL)


def B(n):
    return arm.pose.bones['mixamorig:' + n]


for side in ("Left", "Right"):
    arm.data.bones[f"mixamorig:{side}Leg"].inherit_scale = 'NONE'
    arm.data.bones[f"mixamorig:{side}Foot"].inherit_scale = 'NONE'


def stretch():
    for side in ("Left", "Right"):
        B(side + "UpLeg").scale = (1.0, LEG_STRETCH, 1.0)
        B(side + "Leg").scale = (1.0, LEG_STRETCH, 1.0)
        B(side + "Foot").scale = (1.0, 1.0, 1.0)


def world(n, tail=False):
    pb = B(n)
    return arm.matrix_world @ (pb.tail if tail else pb.head)


def set_frame(action, frame):
    arm.location = Vector()
    ad = arm.animation_data
    ad.action = action
    if hasattr(ad, "action_slot") and getattr(action, "slots", None):
        ad.action_slot = action.slots[0]
    sc.frame_set(frame)
    ad.action = None
    stretch()
    bpy.context.view_layer.update()


def capture():
    return {pb.name: (pb.location.copy(), pb.rotation_quaternion.copy()) for pb in arm.pose.bones}


def apply_blend(pa, pb_, t):
    arm.location = Vector()
    for pb in arm.pose.bones:
        (la, qa), (lb, qb) = pa[pb.name], pb_[pb.name]
        pb.location = la.lerp(lb, t)
        pb.rotation_quaternion = qa.slerp(qb, t)
    stretch()
    bpy.context.view_layer.update()


def feet():
    return (world('LeftFoot', True) + world('RightFoot', True)) / 2


def lowest_foot():
    return min(world(s + n).z for s in ("Left", "Right") for n in ("Foot", "ToeBase", "Toe_End"))


def ss(t):
    t = min(1.0, max(0.0, t)); return t * t * (3 - 2 * t)


def rng(action, last=None):
    a0, a1 = (int(v) for v in action.frame_range)
    return a0, min(a1, last) if last else a1


FLOOR = 0.0


def ground():
    arm.location.z += FLOOR - lowest_foot()
    bpy.context.view_layer.update()


set_frame(SEATED_ACT, rng(SEATED_ACT)[0])
FEET_HOME = feet()


def plant():
    """Feet over the same spot, standing on the floor."""
    arm.location = Vector()
    bpy.context.view_layer.update()
    d = FEET_HOME - feet(); d.z = 0.0
    arm.location = d
    bpy.context.view_layer.update()
    ground()


plant()
HIPS_HOME = world('Hips')
HIPS_REST = B('Hips').rotation_quaternion.copy()
HIP_ROCK = 0.4


def seat_pin():
    """Seated: damp the pelvis rocking, keep the hips over one spot, feet on the floor."""
    pb = B('Hips')
    pb.rotation_quaternion = HIPS_REST.slerp(pb.rotation_quaternion, HIP_ROCK)
    arm.location = Vector()
    bpy.context.view_layer.update()
    d = HIPS_HOME - world('Hips'); d.z = 0.0
    arm.location = d
    bpy.context.view_layer.update()
    ground()


try:
    sc.render.engine = 'BLENDER_EEVEE'
except TypeError:
    sc.render.engine = 'BLENDER_EEVEE_NEXT'
sc.render.film_transparent = True
sc.render.resolution_x = sc.render.resolution_y = int(ORTHO * PX_PER_METRE * (0.5 if test else 1))
sc.render.filter_size = 0.75
sc.eevee.taa_render_samples = 16 if test else 48
sc.view_settings.view_transform = 'Standard'
w = bpy.data.worlds.new("w"); sc.world = w
try:
    w.use_nodes = True
except Exception:
    pass
bg = w.node_tree.nodes['Background']; bg.inputs[0].default_value = (0.10, 0.10, 0.16, 1); bg.inputs[1].default_value = 0.8


def light(e, c, r):
    l = bpy.data.objects.new("L", bpy.data.lights.new("L", 'SUN')); l.data.energy = e; l.data.color = c
    l.rotation_euler = [math.radians(a) for a in r]; sc.collection.objects.link(l)


light(2.8, (1, 0.95, 0.9), (55, 0, -60)); light(3.0, (0.2, 0.8, 1.0), (75, 0, 150)); light(3.2, (1.0, 0.25, 0.75), (75, 0, -150))
cam = bpy.data.objects.new("C", bpy.data.cameras.new("C")); sc.collection.objects.link(cam); sc.camera = cam
cam.data.type = 'ORTHO'; cam.data.ortho_scale = ORTHO
a = math.radians(-60)
look = Vector((FEET_HOME.x, FEET_HOME.y + 0.15, 1.1))
cam.location = look + Vector((math.sin(a) * 6, -math.cos(a) * 6, 0.52))
cam.rotation_euler = (math.radians(85), 0, a)
bpy.context.view_layer.update()


def render(name):
    sc.render.filepath = os.path.join(out_dir, name + ".png")
    bpy.ops.render.render(write_still=True)


def write_hips():
    v = world_to_camera_view(sc, cam, world('Hips'))
    with open(os.path.join(out_dir, "anchors.json"), "w") as fh:
        json.dump({"hips": [v.x * sc.render.resolution_x, (1 - v.y) * sc.render.resolution_y],
                   "pxPerMetre": sc.render.resolution_x / ORTHO, "size": sc.render.resolution_x}, fh)


if test:
    set_frame(SEATED_ACT, 1); seat_pin(); write_hips(); render("test_seated")
    for act, f, nm in ((STAND_ACT, 35, "standMid"), (STAND_ACT, rng(STAND_ACT)[1], "standEnd"), (IDLE_ACT, 1, "idle")):
        set_frame(act, f); plant(); render("test_" + nm)
    sys.exit(0)

STEP = 2
BLEND = 6
STAND_BRIDGE = 4
SIT_BRIDGE = 8
SEAT_BLEND = 16


def clip(action, prefix, n, last=None, step=STEP, pin=plant):
    a0, a1 = rng(action, last)
    for f in range(a0, a1 + 1, step):
        set_frame(action, f); pin(); render(f"{prefix}_{n:03d}"); n += 1
    return n


def blend(pose_a, pose_b, prefix, n, frames=BLEND, pin=plant):
    for i in range(1, frames):
        apply_blend(pose_a, pose_b, ss(i / frames)); pin(); render(f"{prefix}_{n:03d}"); n += 1
    return n


def bridge(pose_a, loc_a, pose_b, loc_b, prefix, n, frames):
    for i in range(1, frames):
        t = ss(i / frames)
        apply_blend(pose_a, pose_b, t)
        arm.location = loc_a.lerp(loc_b, t)
        bpy.context.view_layer.update()
        ground()
        render(f"{prefix}_{n:03d}"); n += 1
    return n


def posed(action, frame, pin):
    set_frame(action, frame); pin()
    return capture(), arm.location.copy()


# Seated loop, its end blended back into its start.
n = clip(SEATED_ACT, "Seated", 0, SEATED_LAST, 1, seat_pin)
set_frame(SEATED_ACT, rng(SEATED_ACT, SEATED_LAST)[1]); pose_end = capture()
set_frame(SEATED_ACT, rng(SEATED_ACT)[0]); pose_start = capture()
blend(pose_end, pose_start, "Seated", n, SEAT_BLEND, seat_pin)
set_frame(SEATED_ACT, rng(SEATED_ACT)[0]); seat_pin(); write_hips()

# Stand up and sit down, eased to and from the seated pose.
seat_pose, seat_loc = posed(SEATED_ACT, rng(SEATED_ACT)[0], seat_pin)
s0, s1 = rng(STAND_ACT)
stand_pose, stand_loc = posed(STAND_ACT, s0, plant)
n = bridge(seat_pose, seat_loc, stand_pose, stand_loc, "StandUp", 0, STAND_BRIDGE)
clip(STAND_ACT, "StandUp", n)
n = clip(SIT_ACT, "SitDown", 0)
sit_pose, sit_loc = posed(SIT_ACT, rng(SIT_ACT)[1], plant)
bridge(sit_pose, sit_loc, seat_pose, seat_loc, "SitDown", n, SIT_BRIDGE)

# Idle loop while he stays picked.
i0, i1 = rng(IDLE_ACT, IDLE_LAST)
set_frame(IDLE_ACT, i0); idle_start = capture()
n = clip(IDLE_ACT, "Idle", 0, IDLE_LAST)
set_frame(IDLE_ACT, i1); idle_end = capture()
blend(idle_end, idle_start, "Idle", n)
print("done")
