# Renders AQUASTAR's character select animation (based on Tools/fighter2_menu_frames.py, LANKYLEGS'). She stands on
# the floor in front of the back-left bench; picking her drops her into a kneel:
#   Wait_NNN     "Rifle Idle", looped while she isn't picked
#   StandUp_NN   picked: eased from the rifle idle into "Pistol Stand To Kneel", then eased into the kneeling loop
#   Idle_NNN     "Pistol Kneeling Idle", looped while she's picked
#   SitDown_NN   pick cleared: "Pistol Kneel To Stand", eased back into the rifle idle's first pose
# (The names follow the seated fighters' StandUp / SitDown, so character select plays her the same way.)
# The body is her own Mixamo-rigged FBX (SourceArt/Fighter4/AquaStar.fbx, downloaded "With Skin"), sized and
# textured by Tools/fighter4_body.py. The clips are in SourceArt/Fighter4 (30 fps).
# She is turned toward the screen: FACE_SCREEN is how far she turns from the way she faces in the clip (toward the
# room, as in the arena) to straight at the camera, e.g. 0.85 = 85% of the way. Her feet stay planted on one spot,
# and the turn is about that spot. Rendered from SENTRY's camera angle (so she is lit and seen like the others);
# make_fighter4_menu_frames.py crops the frames and places her feet on the floor in the locker-room art. The feet
# position goes to anchors.json.
# She holds the blaster of Tools/fighter4_gun.py in her right hand. Run with the "test" argument first and check
# test_wait.png and test_kneel.png (and the "turn" it prints).
# Run with Blender:
#   blender -b --factory-startup -P Tools/fighter4_menu_frames.py -- <out_dir> [test]
# then:  python Tools/make_fighter4_menu_frames.py <out_dir>
import bpy, sys, math, os, json
from mathutils import Matrix, Vector
from bpy_extras.object_utils import world_to_camera_view

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
sys.dont_write_bytecode = True               # (no __pycache__ in Tools)
import fighter4_body, fighter4_gun
OWN = os.path.join(ROOT, "SourceArt", "Fighter4")
BODY_CLIP = "AquaStar.fbx"
WAIT = os.path.join(OWN, "Rifle Idle.fbx")
KNEEL_DOWN = os.path.join(OWN, "Pistol Stand To Kneel.fbx")
KNEEL_IDLE = os.path.join(OWN, "Pistol Kneeling Idle.fbx")
KNEEL_UP = os.path.join(OWN, "Pistol Kneel To Stand.fbx")
FACE_SCREEN = 0.85                  # 0 = as she faces in the arena, 1 = straight at the camera (100% aims at the viewer)
STEP = 2                            # clip frames per rendered frame (a 30 fps clip plays back at 15 fps)
BLEND = 6                           # frames that ease the end of a loop back into its start
BRIDGE = 4                          # frames easing between two clips
BRIDGE_BACK = 8                     # frames easing from standing back up into the rifle idle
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


def hips_rest_height(armature):
    return armature.data.bones['mixamorig:Hips'].head_local.length


body_objs = import_fbx(os.path.join(OWN, BODY_CLIP))
arm = [o for o in body_objs if o.type == 'ARMATURE'][0]
fighter4_body.prepare(body_objs)
OUR_HIPS = hips_rest_height(arm)
GUN = fighter4_gun.Blaster(arm)


def load_borrowed(path):
    """A clip made on another skeleton, with its hip travel rescaled to this body (rotations carry over as they are)."""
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


WAIT_ACT = load_borrowed(WAIT)
KNEEL_DOWN_ACT = load_borrowed(KNEEL_DOWN)
KNEEL_IDLE_ACT = load_borrowed(KNEEL_IDLE)
KNEEL_UP_ACT = load_borrowed(KNEEL_UP)


def B(n):
    return arm.pose.bones['mixamorig:' + n]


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
    return (world('LeftFoot', True) + world('RightFoot', True)) / 2


def lowest_foot():
    return min(world(s + n).z for s in ("Left", "Right") for n in ("Foot", "ToeBase", "Toe_End"))


def ss(t):
    t = min(1.0, max(0.0, t)); return t * t * (3 - 2 * t)


def rng(action):
    a0, a1 = (int(v) for v in action.frame_range)
    return a0, a1


FLOOR = 0.0


def ground():
    arm.location.z += FLOOR - lowest_foot()
    bpy.context.view_layer.update()


def facing():
    """The way she faces on the floor, from where her toes point."""
    v = sum((world(s + 'ToeBase') - world(s + 'Foot') for s in ("Left", "Right")), Vector())
    return math.atan2(v.y, v.x)


set_frame(WAIT_ACT, rng(WAIT_ACT)[0])
FEET_HOME = feet()
FACING = facing()


def plant():
    """Feet over the same spot, standing on the floor."""
    arm.location = Vector()
    bpy.context.view_layer.update()
    d = FEET_HOME - feet(); d.z = 0.0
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

# Turn her toward the screen: the shortest turn from her facing to the direction pointing back at the camera
# (counterclockwise positive, as Blender's Z rotation), scaled by FACE_SCREEN. plant() keeps her feet on one spot, so
# the turn is about it.
view = cam.matrix_world.to_3x3() @ Vector((0.0, 0.0, -1.0))
to_camera = math.atan2(-view.y, -view.x)
TURN = ((to_camera - FACING + math.pi) % (2 * math.pi) - math.pi) * FACE_SCREEN
arm.matrix_world = Matrix.Rotation(TURN, 4, 'Z') @ arm.matrix_world
print(f"turn toward the screen: {math.degrees(TURN):.1f} degrees ({FACE_SCREEN:.0%} of the way)")


def render(name):
    GUN.sync()
    sc.render.filepath = os.path.join(out_dir, name + ".png")
    bpy.ops.render.render(write_still=True)


def write_anchors():
    v = world_to_camera_view(sc, cam, FEET_HOME)
    with open(os.path.join(out_dir, "anchors.json"), "w") as fh:
        json.dump({"feet": [v.x * sc.render.resolution_x, (1 - v.y) * sc.render.resolution_y],
                   "pxPerMetre": sc.render.resolution_x / ORTHO, "size": sc.render.resolution_x}, fh)


if test:
    set_frame(WAIT_ACT, rng(WAIT_ACT)[0]); plant(); write_anchors(); render("test_wait")
    set_frame(KNEEL_IDLE_ACT, rng(KNEEL_IDLE_ACT)[0]); plant(); render("test_kneel")
    sys.exit(0)


def loop(action, prefix):
    """A looped clip (every STEP-th frame), its end blended back into its start. Returns its first pose."""
    a0, a1 = rng(action)
    set_frame(action, a0); start = capture()
    n = 0
    for f in range(a0, a1 + 1, STEP):
        set_frame(action, f); plant(); render(f"{prefix}_{n:03d}"); n += 1
    set_frame(action, a1); end = capture()
    for i in range(1, BLEND):
        apply_blend(end, start, ss(i / BLEND)); plant(); render(f"{prefix}_{n:03d}"); n += 1
    return start


def clip(action, prefix, n):
    """Every STEP-th frame of a clip, numbered from n; returns the next number."""
    a0, a1 = rng(action)
    for f in range(a0, a1 + 1, STEP):
        set_frame(action, f); plant(); render(f"{prefix}_{n:02d}"); n += 1
    return n


def bridge(pose_a, pose_b, prefix, n, frames):
    """Eased in-between frames from pose_a to pose_b (neither end included); returns the next number."""
    for i in range(1, frames):
        apply_blend(pose_a, pose_b, ss(i / frames)); plant(); render(f"{prefix}_{n:02d}"); n += 1
    return n


def first(action):
    set_frame(action, rng(action)[0]); return capture()


def last(action):
    set_frame(action, rng(action)[1]); return capture()


# Wait_NNN: the rifle idle, looped while she isn't picked.
wait_start = loop(WAIT_ACT, "Wait")
# StandUp_NN (played when she's picked): from the rifle idle into Stand To Kneel, then into the kneeling loop.
n = bridge(wait_start, first(KNEEL_DOWN_ACT), "StandUp", 0, BRIDGE)
n = clip(KNEEL_DOWN_ACT, "StandUp", n)
bridge(last(KNEEL_DOWN_ACT), first(KNEEL_IDLE_ACT), "StandUp", n, BRIDGE)
# Idle_NNN: the kneeling idle, looped while she's picked.
loop(KNEEL_IDLE_ACT, "Idle")
# SitDown_NN (played when the pick is cleared): Kneel To Stand, then back into the rifle idle's first pose.
n = bridge(first(KNEEL_IDLE_ACT), first(KNEEL_UP_ACT), "SitDown", 0, BRIDGE)
n = clip(KNEEL_UP_ACT, "SitDown", n)
bridge(last(KNEEL_UP_ACT), wait_start, "SitDown", n, BRIDGE_BACK)
write_anchors()
print("done")
