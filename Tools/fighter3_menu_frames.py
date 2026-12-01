# Renders SOUL's character select animation: the same frames, camera and lighting as SENTRY's
# (Tools/fighter1_menu_frames.py, which documents every frame group), with SOUL's model playing SENTRY's Mixamo clips
# (retargeted as in Tools/fighter3_arena_frames.py):
#   Model:  SourceArt/Fighter3/soul_rigged.fbx + the material of SourceArt/Fighter3/soul_textured.fbx
#   Clips:  SourceArt/Fighter1/*.fbx (only their animation is used)
# Run with Blender:
#   blender -b --factory-startup -P Tools/fighter3_menu_frames.py -- <out_dir> [test | seated | transitions]
# then:  python Tools/make_fighter3_menu_frames.py <out_dir>
import bpy, sys, math, os, json
from mathutils import Vector
from bpy_extras.object_utils import world_to_camera_view

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
CLIP_DIR = os.path.join(ROOT, "SourceArt", "Fighter1")   # SENTRY's Mixamo clips (outside Assets: Unity doesn't import them)
SOUL_DIR = os.path.join(ROOT, "SourceArt", "Fighter3")
MODEL = os.path.join(SOUL_DIR, "soul_rigged.fbx")
TEXTURED = os.path.join(SOUL_DIR, "soul_textured.fbx")
SEATED_CLIPS = [("Sitting Talking.fbx", 300)]   # (clip, last frame): Talking is 1323 frames; 12.5 s is plenty
STAND_UP, SIT_DOWN, IDLE = "Sit To Stand.fbx", "Stand To Sit.fbx", "Idle 1.fbx"
IDLE_LAST = 121                            # Idle 1 is 251 frames long; its first 5 s are plenty for the loop

args = sys.argv[sys.argv.index('--') + 1:]
out_dir = args[0]
test = len(args) > 1 and args[1] == 'test'
only_seated = len(args) > 1 and args[1] == 'seated'   # re-render just the seated loop
only_transitions = len(args) > 1 and args[1] == 'transitions'   # re-render just StandUp and SitDown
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
HIP_RATIO = None
HIPS_LOCATION = 'pose.bones["mixamorig:Hips"].location'


def load_action(name, keep=False):
    """One of SENTRY's clips as an action for SOUL's rig: the clip's armature and mesh are discarded, and the hips'
    movement is scaled to SOUL's leg length (see Tools/fighter3_arena_frames.py)."""
    global HIP_RATIO
    objs = import_fbx(name)
    clip_arm = [o for o in objs if o.type == 'ARMATURE'][0]
    act = clip_arm.animation_data.action
    clip_arm.animation_data.action = None
    clip_arm.scale = (1, 1, 1)
    bpy.context.view_layer.update()
    if HIP_RATIO is None:
        HIP_RATIO = SOUL_HIPS / rest_hips_height(clip_arm)
        print(f"hip ratio {HIP_RATIO:.3f}")
    for fc in act.fcurves:
        if fc.data_path == HIPS_LOCATION:
            for k in fc.keyframe_points:
                k.co.y *= HIP_RATIO
                k.handle_left.y *= HIP_RATIO
                k.handle_right.y *= HIP_RATIO
    act.use_fake_user = True
    for o in objs:
        bpy.data.objects.remove(o)
    return objs, act


STAND_ACT = load_action(STAND_UP)[1]
_, SIT_ACT = load_action(SIT_DOWN)
_, IDLE_ACT = load_action(IDLE)
SEATED = [(load_action(n)[1], last) for n, last in SEATED_CLIPS]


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


first_seated = SEATED[0][0]
set_frame(first_seated, rng(first_seated)[0])
FEET_HOME = feet()                         # planted here in every frame


def plant():
    d = FEET_HOME - feet(); d.z = 0.0      # keep the feet over the same spot, leave their height alone
    arm.location = d
    bpy.context.view_layer.update()


def hips_world():
    return arm.matrix_world @ B('Hips').head


plant()
HIPS_HOME = hips_world()                   # seated: the hips stay exactly here
HIPS_REST = B('Hips').rotation_quaternion.copy()
HIP_ROCK = 0.4                             # keep 40% of the clips' pelvis rocking


def seat_pin():
    """Seated frames: damp the pelvis rotation, then move the rig so the hips sit on the same spot."""
    pb = B('Hips')
    pb.rotation_quaternion = HIPS_REST.slerp(pb.rotation_quaternion, HIP_ROCK)
    arm.location = Vector()
    bpy.context.view_layer.update()
    arm.location = HIPS_HOME - hips_world()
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
cam.data.type = 'ORTHO'; cam.data.ortho_scale = 2.5
a = math.radians(-60)
look = Vector((FEET_HOME.x, FEET_HOME.y + 0.15, 1.0))
cam.location = look + Vector((math.sin(a) * 6, -math.cos(a) * 6, 0.52))
cam.rotation_euler = (math.radians(85), 0, a)


def render(name):
    sc.render.filepath = os.path.join(out_dir, name + ".png")
    bpy.ops.render.render(write_still=True)


STEP = 2                                   # 24 fps clips stored at 12 fps
BLEND = 6                                  # frames (half a second) to blend between clips
SEAT_STEP = 1                              # the seated loop keeps every frame (24 fps)
SEAT_BLEND = 16                            # two-thirds of a second between seated clips


def write_hips():
    v = world_to_camera_view(sc, cam, arm.matrix_world @ B('Hips').head)
    with open(os.path.join(out_dir, "anchors.json"), "w") as fh:
        json.dump({"hips": [v.x * sc.render.resolution_x, (1 - v.y) * sc.render.resolution_y]}, fh)


if test:
    for act, f, nm in ((SEATED[0][0], 1, "seatA"), (SEATED[0][0], 60, "seatB"), (SEATED[0][0], 100, "seatC"),
                       (STAND_ACT, 35, "standMid"), (STAND_ACT, 69, "standEnd"), (IDLE_ACT, 1, "idle"),
                       (SIT_ACT, 68, "sitEnd")):
        set_frame(act, f); (seat_pin if nm.startswith("seat") else plant)(); render("test_" + nm)
    sys.exit(0)


def clip(action, prefix, n, last=None, step=STEP, pin=plant):
    """Renders every step-th frame of a clip; returns the next frame number."""
    a0, a1 = rng(action, last)
    for f in range(a0, a1 + 1, step):
        set_frame(action, f); pin(); render(f"{prefix}_{n:03d}"); n += 1
    return n


def blend(pose_a, pose_b, prefix, n, frames=BLEND, pin=plant):
    for i in range(1, frames):
        apply_blend(pose_a, pose_b, ss(i / frames)); pin(); render(f"{prefix}_{n:03d}"); n += 1
    return n


STAND_BRIDGE = 4                           # frames easing from the seated pose into Sit To Stand
SIT_BRIDGE = 8                             # frames easing from the end of Stand To Sit into the seated pose


def bridge(pose_a, loc_a, pose_b, loc_b, prefix, n, frames):
    """Eases pose and placement between two poses (the in-between frames only)."""
    for i in range(1, frames):
        t = ss(i / frames)
        apply_blend(pose_a, pose_b, t)
        arm.location = loc_a.lerp(loc_b, t)
        bpy.context.view_layer.update()
        render(f"{prefix}_{n:03d}"); n += 1
    return n


def posed(action, frame, pin):
    set_frame(action, frame); pin()
    return capture(), arm.location.copy()


def transitions():
    seat_pose, seat_loc = posed(first_seated, rng(first_seated, SEATED[0][1])[0], seat_pin)
    s0, s1 = rng(STAND_ACT)
    stand_pose, stand_loc = posed(STAND_ACT, s0, plant)
    n = bridge(seat_pose, seat_loc, stand_pose, stand_loc, "StandUp", 0, STAND_BRIDGE)
    clip(STAND_ACT, "StandUp", n)
    n = clip(SIT_ACT, "SitDown", 0)
    sit_pose, sit_loc = posed(SIT_ACT, rng(SIT_ACT)[1], plant)
    bridge(sit_pose, sit_loc, seat_pose, seat_loc, "SitDown", n, SIT_BRIDGE)


if only_transitions:
    transitions()
    sys.exit(0)

# Seated loop: each clip, blended into the next, the last blended back into the first.
n = 0
for k, (act, last) in enumerate(SEATED):
    n = clip(act, "Seated", n, last, SEAT_STEP, seat_pin)
    end = rng(act, last)[1]
    set_frame(act, end); pose_end = capture()
    nxt, nlast = SEATED[(k + 1) % len(SEATED)]
    set_frame(nxt, rng(nxt, nlast)[0]); pose_next = capture()
    n = blend(pose_end, pose_next, "Seated", n, SEAT_BLEND, seat_pin)
set_frame(first_seated, rng(first_seated)[0]); seat_pin(); write_hips()
if only_seated:
    sys.exit(0)

# Stand up and sit down (own clips, eased to and from the seated pose), then the idle loop.
transitions()
i0, i1 = rng(IDLE_ACT, IDLE_LAST)
set_frame(IDLE_ACT, i0); idle_start = capture()
n = clip(IDLE_ACT, "Idle", 0, IDLE_LAST)
set_frame(IDLE_ACT, i1); idle_end = capture()
blend(idle_end, idle_start, "Idle", n)
