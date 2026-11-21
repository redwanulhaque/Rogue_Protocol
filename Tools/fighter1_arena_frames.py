# Renders SENTRY from the side (facing right) for the training arena, from the rigged model:
#   Idle_NNN    the "idle" animation (12 fps), its last half second eased back to the start so it loops
#   Run_NN      the "run" animation (24 fps), with its forward travel removed (the game moves him)
#   Crouch_NN   the "crouch" animation (24 fps): standing -> crouched fighting stance
#   Attack_NN, CrouchAttack_NN, AirAttack_NN   a left jab from "boxing-combination" (frames 13-27),
#               standing, on the crouch-stance legs and on the knee-up jump pose
#   Special_NN  jab + cross from "boxing-combination" (frames 13-49)
#   Block_NN    idle stance -> boxing guard (fists up by the face)
# Add "combat" after <out_dir> to render only the combat frames into an existing folder.
# All frames share one camera; the point on the ground between his feet is written to pivot.json so
# the frames can be anchored there. Run with Blender:
#   blender -b --factory-startup -P Tools/fighter1_arena_frames.py -- <animated_model.fbx> <out_dir> [test]
# then:  python Tools/make_fighter1_arena_frames.py <out_dir>
import bpy, sys, math, os, json
from mathutils import Vector
from bpy_extras.object_utils import world_to_camera_view

args = sys.argv[sys.argv.index('--') + 1:]
fbx, out_dir = args[0], args[1]
test = len(args) > 2 and args[2] == 'test'
combat_only = len(args) > 2 and args[2] == 'combat'
os.makedirs(out_dir, exist_ok=True)

bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=fbx)
for o in list(bpy.data.objects):          # stray helper sphere in the export
    if o.type == 'MESH' and o.parent is None:
        bpy.data.objects.remove(o)
arm = [o for o in bpy.data.objects if o.type == 'ARMATURE'][0]
sc = bpy.context.scene
ACTIONS = {a.name.split('|')[-1]: a for a in bpy.data.actions}


def B(n):
    return arm.pose.bones['mixamorig:' + n]


def world(n, tail=False):
    pb = B(n)
    return arm.matrix_world @ (pb.tail if tail else pb.head)


def set_frame(action, frame):
    arm.location = Vector()
    arm.rotation_euler.z = 0.0
    arm.animation_data.action = action
    sc.frame_set(frame)
    arm.animation_data.action = None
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


def feet_mid():
    return (world('LeftFoot', True) + world('RightFoot', True)) / 2


def ss(t):
    t = min(1.0, max(0.0, t)); return t * t * (3 - 2 * t)


set_frame(ACTIONS['idle'], 1)
HOME = feet_mid()
HOME.z = 0.0

# --- render setup: side view, 2x size (downsampled later) ---
sc.render.engine = 'BLENDER_EEVEE'
sc.render.film_transparent = True
sc.render.resolution_x = sc.render.resolution_y = 800 if test else 1600
sc.render.filter_size = 0.75
sc.eevee.taa_render_samples = 16 if test else 64
sc.view_settings.view_transform = 'Standard'
w = bpy.data.worlds.new("w"); sc.world = w; w.use_nodes = True
bg = w.node_tree.nodes['Background']; bg.inputs[0].default_value = (0.08, 0.10, 0.16, 1); bg.inputs[1].default_value = 0.8


def light(e, c, r):
    l = bpy.data.objects.new("L", bpy.data.lights.new("L", 'SUN')); l.data.energy = e; l.data.color = c
    l.rotation_euler = [math.radians(a) for a in r]; sc.collection.objects.link(l)


light(2.6, (0.95, 0.95, 1.0), (55, 0, -75)); light(3.4, (1.0, 0.25, 0.75), (75, 0, 120)); light(3.0, (0.2, 0.8, 1.0), (70, 0, -160))
cam = bpy.data.objects.new("C", bpy.data.cameras.new("C")); sc.collection.objects.link(cam); sc.camera = cam
cam.data.type = 'ORTHO'; cam.data.ortho_scale = 2.6
a = math.radians(-78)                       # almost pure side view, facing screen right
look = Vector((HOME.x, HOME.y, 1.0))
cam.location = look + Vector((math.sin(a) * 6, -math.cos(a) * 6, 0.25))
cam.rotation_euler = (math.radians(87.6), 0, a)
bpy.context.view_layer.update()

# Where the ground point between his feet lands in the image (pixels from the top-left).
p = world_to_camera_view(sc, cam, HOME)
res = sc.render.resolution_x
with open(os.path.join(out_dir, "pivot.json"), "w") as f:
    json.dump({"x": p.x * res, "y": (1 - p.y) * res, "pxPerMetre": res / cam.data.ortho_scale}, f)


def render(name):
    sc.render.filepath = os.path.join(out_dir, name + ".png")
    bpy.ops.render.render(write_still=True)


def pin_feet():
    """Keeps the feet over the same ground point (no sliding), leaving their height alone."""
    d = HOME - feet_mid(); d.z = 0.0
    arm.location = d
    bpy.context.view_layer.update()


def pin_hips(hips0):
    """Removes the run's forward travel: hips stay over the same ground point, bobbing up and down."""
    d = hips0 - world('Hips'); d.z = 0.0
    arm.location = d
    bpy.context.view_layer.update()


STEP = 2
if test:
    set_frame(ACTIONS['idle'], 1); render("test_idle")
    run = ACTIONS['run']; s, e = int(run.frame_range[0]), int(run.frame_range[1])
    set_frame(run, s); pin_feet(); hips0 = world('Hips')
    for f in (s, s + 4, s + 9, s + 13):
        set_frame(run, f); pin_hips(hips0); render(f"test_run{f}")
    cr = ACTIONS['crouch']
    for f in (1, 13, 25, 51):
        set_frame(cr, f); pin_feet(); render(f"test_crouch{f}")
    sys.exit(0)

if not combat_only:
    # Idle: 12 fps, last half second eased back to the first frame so it loops cleanly.
    idle = ACTIONS['idle']; i0, i1 = int(idle.frame_range[0]), int(idle.frame_range[1])
    set_frame(idle, i0); IDLE_START = capture()
    cut = i1 - STEP * 6
    set_frame(idle, cut); IDLE_CUT = capture()
    n = 0
    for f in range(i0, cut, STEP):
        set_frame(idle, f); pin_feet(); render(f"Idle_{n:03d}"); n += 1
    for i in range(6):
        apply_blend(IDLE_CUT, IDLE_START, ss(i / 6)); pin_feet(); render(f"Idle_{n:03d}"); n += 1

    # Run: every frame (24 fps), travel removed. The last frame equals the first, so it is skipped.
    run = ACTIONS['run']; r0, r1 = int(run.frame_range[0]), int(run.frame_range[1])
    set_frame(run, r0); pin_feet(); hips0 = world('Hips')
    for n, f in enumerate(range(r0, r1)):
        set_frame(run, f); pin_hips(hips0); render(f"Run_{n:02d}")

    # Crouch: standing -> crouched stance (reached by frame 25; the rest just holds it), every other frame.
    cr = ACTIONS['crouch']; c0 = int(cr.frame_range[0])
    for n, f in enumerate(range(c0, 26, STEP)):
        set_frame(cr, f); pin_feet(); render(f"Crouch_{n:02d}")


# --- combat ---
ARM_CHAIN = [side + part for side in ('Left', 'Right') for part in ('Shoulder', 'Arm', 'ForeArm', 'Hand')]
box = ACTIONS['boxing-combination']


def hip_yaw():
    d = world('LeftUpLeg') - world('RightUpLeg'); return math.degrees(math.atan2(d.y, d.x))


set_frame(ACTIONS['idle'], 1)
IDLE_YAW = hip_yaw()


def boxing(f):
    """A boxing frame turned so his hips line up with the idle stance (the animation turns as it goes)."""
    set_frame(box, f)
    arm.rotation_euler.z = math.radians(IDLE_YAW - hip_yaw())
    bpy.context.view_layer.update()


def arms_of(f):
    set_frame(box, f)
    return {n: B(n).rotation_quaternion.copy() for n in ARM_CHAIN}


def put_arms(arms):
    for n, q in arms.items():
        B(n).rotation_quaternion = q
    bpy.context.view_layer.update()


JAB = range(13, 28)                         # guard -> left jab (peak at 21) -> guard
for n, f in enumerate(JAB):
    boxing(f); pin_feet(); render(f"Attack_{n:02d}")
for n, f in enumerate(range(13, 50)):      # jab (21) + cross (29) -> guard
    boxing(f); pin_feet(); render(f"Special_{n:02d}")

run = ACTIONS['run']; r0 = int(run.frame_range[0])
set_frame(run, r0); pin_feet(); hips0 = world('Hips')
for n, f in enumerate(JAB):
    arms = arms_of(f)
    set_frame(ACTIONS['crouch'], 25); put_arms(arms); pin_feet(); render(f"CrouchAttack_{n:02d}")
    set_frame(run, r0 + 4); put_arms(arms); pin_hips(hips0); render(f"AirAttack_{n:02d}")

# Block: idle stance, arms easing up into the boxing guard.
set_frame(ACTIONS['idle'], 1); IDLE_POSE = capture()
guard = arms_of(17)
set_frame(ACTIONS['idle'], 1); put_arms(guard); GUARD_POSE = capture()
for n in range(5):
    apply_blend(IDLE_POSE, GUARD_POSE, ss(n / 4)); pin_feet(); render(f"Block_{n:02d}")
