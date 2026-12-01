# Renders SOUL's character select animation: SOUL's model playing SENTRY's Mixamo clips (retargeted as in
# Tools/fighter3_arena_frames.py), with SENTRY's camera and lighting. He sits on the floor to AQUASTAR's right
# (placed by Tools/make_fighter3_menu_frames.py), turned toward the screen like her:
#   Wait_NNN     "Sitting Idle" (sitting on the floor), looped while he isn't picked
#   StandUp_NNN  picked: "Getting Up" off the floor, then eased into his fighting stance
#   Idle_NNN     "Ready Idle" (his arena stance), looped while he's picked
# No SitDown: when the pick is cleared, character select plays StandUp backward, so he sits back down.
#   Model:  SourceArt/Fighter3/soul_rigged.fbx + the material of SourceArt/Fighter3/soul_textured.fbx
#   Clips:  SourceArt/Fighter3/Sitting Idle.fbx, Getting Up.fbx (30 fps); SourceArt/Fighter1/Ready Idle.fbx (SENTRY's,
#           24 fps). Only their animation is used, retargeted per clip to SOUL's leg length.
# Run with Blender:
#   blender -b --factory-startup -P Tools/fighter3_menu_frames.py -- <out_dir> [test]
# then:  python Tools/make_fighter3_menu_frames.py <out_dir>
import bpy, sys, math, os, json
from mathutils import Matrix, Vector
from bpy_extras.object_utils import world_to_camera_view

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
CLIP_DIR = os.path.join(ROOT, "SourceArt", "Fighter1")   # SENTRY's Mixamo clips (outside Assets: Unity doesn't import them)
SOUL_DIR = os.path.join(ROOT, "SourceArt", "Fighter3")
MODEL = os.path.join(SOUL_DIR, "soul_rigged.fbx")
TEXTURED = os.path.join(SOUL_DIR, "soul_textured.fbx")
WAIT_CLIP = os.path.join(SOUL_DIR, "Sitting Idle.fbx")
GET_UP_CLIP = os.path.join(SOUL_DIR, "Getting Up.fbx")
READY_CLIP = "Ready Idle.fbx"              # SENTRY's (SourceArt/Fighter1)
FACE_SCREEN = 0.85                         # 0 = as he faces in the clips, 1 = straight at the camera (as AQUASTAR)

args = sys.argv[sys.argv.index('--') + 1:]
out_dir = args[0]
test = len(args) > 1 and args[1] == 'test'
os.makedirs(out_dir, exist_ok=True)

bpy.ops.wm.read_factory_settings(use_empty=True)
sc = bpy.context.scene

def import_fbx(name):
    before = set(bpy.data.objects)
    bpy.ops.import_scene.fbx(filepath=name if os.path.isabs(name) else os.path.join(CLIP_DIR, name))
    return [o for o in bpy.data.objects if o not in before]


def base_name(o):
    return o.name.split('.0')[0]           # "Superhero_Arm.L.001" -> "Superhero_Arm.L"


# The textured (unrigged) model's material, for the rigged mesh: same mesh, same UVs.
_tex = import_fbx(TEXTURED)
SOUL_MATERIALS = [s.material for o in _tex if o.type == 'MESH' for s in o.material_slots]
for o in _tex:
    bpy.data.objects.remove(o)

rig_objs = import_fbx(MODEL)
arm = [o for o in rig_objs if o.type == 'ARMATURE'][0]
for m in (o for o in rig_objs if o.type == 'MESH'):
    m.data.materials.clear()
    for mat in SOUL_MATERIALS:
        m.data.materials.append(mat)
arm.scale = (1, 1, 1)                      # Mixamo export is at 1/100 scale
if arm.animation_data is None:
    arm.animation_data_create()
arm.animation_data.action = None           # the rig's own one-frame T-pose action


def rest_hips_height(a):
    """Height (m) of the Hips bone in the rest pose, with the armature at full scale."""
    return (a.matrix_world @ a.data.bones['mixamorig:Hips'].head_local).z


bpy.context.view_layer.update()
SOUL_HIPS = rest_hips_height(arm)
HIPS_LOCATION = 'pose.bones["mixamorig:Hips"].location'


def fcurves(action):
    """An action's F-curves (Blender 4.4+ keeps them in layers / strips / channel bags per slot)."""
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


def load_action(name, keep=False):
    """One of SENTRY's clips as an action for SOUL's rig: the clip's armature and mesh are discarded, and the hips'
    movement is scaled to SOUL's leg length (see Tools/fighter3_arena_frames.py)."""
    objs = import_fbx(name)
    clip_arm = [o for o in objs if o.type == 'ARMATURE'][0]
    act = clip_arm.animation_data.action
    clip_arm.animation_data.action = None
    clip_arm.scale = (1, 1, 1)
    bpy.context.view_layer.update()
    ratio = SOUL_HIPS / rest_hips_height(clip_arm)       # each clip's own rig (SENTRY's clips and SOUL's differ)
    print(f"{os.path.basename(name)}: hip ratio {ratio:.3f}")
    for fc in fcurves(act):
        if fc.data_path == HIPS_LOCATION:
            for k in fc.keyframe_points:
                k.co.y *= ratio
                k.handle_left.y *= ratio
                k.handle_right.y *= ratio
    act.use_fake_user = True
    for o in objs:
        bpy.data.objects.remove(o)
    return objs, act



WAIT_ACT = load_action(WAIT_CLIP)[1]
GET_UP_ACT = load_action(GET_UP_CLIP)[1]
READY_ACT = load_action(READY_CLIP)[1]


def B(n):
    return arm.pose.bones['mixamorig:' + n]


def set_frame(action, frame):
    """Poses the rig at one frame of an animation, then detaches the animation so bones can be edited."""
    arm.location = Vector()
    ad = arm.animation_data
    ad.action = action
    if hasattr(ad, "action_slot") and getattr(action, "slots", None):
        ad.action_slot = action.slots[0]
    sc.frame_set(frame)
    ad.action = None
    bpy.context.view_layer.update()


def capture():
    return {pb.name: (pb.location.copy(), pb.rotation_quaternion.copy()) for pb in arm.pose.bones}


def apply_blend(pa, pb_, t):
    arm.location = Vector()
    for pb in arm.pose.bones:
        (la, qa), (lb, qb) = pa[pb.name], pb_[pb.name]
        pb.location = la.lerp(lb, t)
        pb.rotation_quaternion = qa.slerp(qb, t)
    bpy.context.view_layer.update()


def feet():
    M = arm.matrix_world
    return sum(((M @ B(n).tail) for n in ('LeftFoot', 'RightFoot')), Vector()) / 2


def ss(t):
    t = min(1.0, max(0.0, t)); return t * t * (3 - 2 * t)


def rng(action, last=None):
    a0, a1 = (int(v) for v in action.frame_range)
    return a0, min(a1, last) if last else a1


def facing():
    """The way he faces on the floor, from where his toes point."""
    M = arm.matrix_world
    v = sum(((M @ B(s + 'ToeBase').head) - (M @ B(s + 'Foot').head) for s in ("Left", "Right")), Vector())
    return math.atan2(v.y, v.x)


set_frame(READY_ACT, rng(READY_ACT)[0])
FACING = facing()                          # standing: the way he'll face (his feet point every which way sitting)
set_frame(WAIT_ACT, rng(WAIT_ACT)[0])
FEET_HOME = feet()                         # planted here in every frame


def plant():
    """Feet over the same spot (their height left alone)."""
    arm.location = Vector()
    bpy.context.view_layer.update()
    d = FEET_HOME - feet(); d.z = 0.0
    arm.location = d
    bpy.context.view_layer.update()


# --- render setup (2x size, downsampled later) ---
sc.render.engine = 'BLENDER_EEVEE'
sc.render.film_transparent = True
sc.render.resolution_x = sc.render.resolution_y = 1100 if test else 2200
sc.render.filter_size = 0.75
sc.eevee.taa_render_samples = 16 if test else 48
sc.view_settings.view_transform = 'Standard'
w = bpy.data.worlds.new("w"); sc.world = w; w.use_nodes = True
bg = w.node_tree.nodes['Background']; bg.inputs[0].default_value = (0.10, 0.10, 0.16, 1); bg.inputs[1].default_value = 0.8


def light(e, c, r):
    l = bpy.data.objects.new("L", bpy.data.lights.new("L", 'SUN')); l.data.energy = e; l.data.color = c
    l.rotation_euler = [math.radians(a) for a in r]; sc.collection.objects.link(l)


light(2.8, (1, 0.95, 0.9), (55, 0, -60)); light(3.4, (1.0, 0.25, 0.75), (75, 0, 150)); light(2.6, (0.2, 0.8, 1.0), (75, 0, -150))
cam = bpy.data.objects.new("C", bpy.data.cameras.new("C")); sc.collection.objects.link(cam); sc.camera = cam
ORTHO = 2.5
cam.data.type = 'ORTHO'; cam.data.ortho_scale = ORTHO
a = math.radians(-60)
look = Vector((FEET_HOME.x, FEET_HOME.y + 0.15, 1.0))
cam.location = look + Vector((math.sin(a) * 6, -math.cos(a) * 6, 0.52))
cam.rotation_euler = (math.radians(85), 0, a)
bpy.context.view_layer.update()

# Turn him toward the screen (as AQUASTAR): the shortest turn from his facing toward the camera, scaled by FACE_SCREEN.
# plant() keeps his feet on one spot, so the turn is about it.
view = cam.matrix_world.to_3x3() @ Vector((0.0, 0.0, -1.0))
to_camera = math.atan2(-view.y, -view.x)
TURN = ((to_camera - FACING + math.pi) % (2 * math.pi) - math.pi) * FACE_SCREEN
arm.matrix_world = Matrix.Rotation(TURN, 4, 'Z') @ arm.matrix_world
bpy.context.view_layer.update()
print(f"turn toward the screen: {math.degrees(TURN):.1f} degrees ({FACE_SCREEN:.0%} of the way)")


def render(name):
    sc.render.filepath = os.path.join(out_dir, name + ".png")
    bpy.ops.render.render(write_still=True)


def write_anchors():
    v = world_to_camera_view(sc, cam, FEET_HOME)
    with open(os.path.join(out_dir, "anchors.json"), "w") as fh:
        json.dump({"feet": [v.x * sc.render.resolution_x, (1 - v.y) * sc.render.resolution_y],
                   "pxPerMetre": sc.render.resolution_x / ORTHO}, fh)


STEP = 2                                   # every second frame: the 30 fps clips play at 15, Ready Idle (24 fps) at 12
BLEND = 6                                  # frames that ease the end of a loop back into its start
BRIDGE_IN = 4                              # frames easing from the sitting loop into Getting Up
BRIDGE_UP = 8                              # frames easing from the end of Getting Up into the stance

if test:
    set_frame(WAIT_ACT, rng(WAIT_ACT)[0]); plant(); write_anchors(); render("test_wait")
    set_frame(GET_UP_ACT, rng(GET_UP_ACT)[1]); plant(); render("test_got_up")
    set_frame(READY_ACT, rng(READY_ACT)[0]); plant(); render("test_ready")
    sys.exit(0)


def loop(action, prefix, last=None):
    """A looped clip (every STEP-th frame), its end blended back into its start. Returns its first pose."""
    a0, a1 = rng(action, last)
    set_frame(action, a0); start = capture()
    n = 0
    for f in range(a0, a1 + 1, STEP):
        set_frame(action, f); plant(); render(f"{prefix}_{n:03d}"); n += 1
    set_frame(action, a1); end = capture()
    for i in range(1, BLEND):
        apply_blend(end, start, ss(i / BLEND)); plant(); render(f"{prefix}_{n:03d}"); n += 1
    return start


def first(action):
    set_frame(action, rng(action)[0]); return capture()


def last(action):
    set_frame(action, rng(action)[1]); return capture()


wait_start = loop(WAIT_ACT, "Wait")
loop(READY_ACT, "Idle")
# StandUp: eased from the sitting loop's first pose into Getting Up, the clip, then eased into the stance.
n = 0
get_up = first(GET_UP_ACT)
for i in range(1, BRIDGE_IN):
    apply_blend(wait_start, get_up, ss(i / BRIDGE_IN)); plant(); render(f"StandUp_{n:03d}"); n += 1
g0, g1 = rng(GET_UP_ACT)
for f in range(g0, g1 + 1, STEP):
    set_frame(GET_UP_ACT, f); plant(); render(f"StandUp_{n:03d}"); n += 1
up, ready = last(GET_UP_ACT), first(READY_ACT)
for i in range(1, BRIDGE_UP + 1):
    apply_blend(up, ready, ss(i / BRIDGE_UP)); plant(); render(f"StandUp_{n:03d}"); n += 1
write_anchors()
print("done")
