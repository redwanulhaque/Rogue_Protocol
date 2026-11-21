# Renders SENTRY's character select animation from the rigged model (animated_model.fbx):
#   StandUp_NN  seated on the bench -> standing (bones bent by this script, feet planted)
#   Greet_NN    the "wave" animation, once, after he stands up
#   Idle_NN     the "idle" animation, looped while he stays selected
# Every frame uses the same camera so they line up. Run with Blender:
#   blender -b --factory-startup -P Tools/fighter1_menu_frames.py -- <animated_model.fbx> <out_dir> [test]
# then:  python Tools/make_fighter1_menu_frames.py <out_dir>
import bpy, sys, math, os, json, mathutils
from mathutils import Matrix, Vector

args = sys.argv[sys.argv.index('--') + 1:]
fbx, out_dir = args[0], args[1]
test = len(args) > 2 and args[2] == 'test'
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


def rot(name, deg, axis='X'):
    """Rotates a bone (and everything below it) about a world axis through its joint."""
    pb = B(name)
    M = arm.matrix_world
    head = M @ pb.head
    R = Matrix.Translation(head) @ Matrix.Rotation(math.radians(deg), 4, axis) @ Matrix.Translation(-head)
    pb.matrix = M.inverted() @ R @ M @ pb.matrix
    bpy.context.view_layer.update()


def feet():
    M = arm.matrix_world
    return sum(((M @ B(n).tail) for n in ('LeftFoot', 'RightFoot')), Vector()) / 2


def set_frame(action, frame):
    """Poses the rig at one frame of an animation, then detaches the animation so bones can be edited."""
    arm.location = Vector()
    arm.rotation_euler.z = 0.0
    arm.animation_data.action = action
    sc.frame_set(frame)
    arm.animation_data.action = None          # keep the pose, stop the action overriding edits
    bpy.context.view_layer.update()


def capture():
    """The current pose: every bone's local location and rotation."""
    return {pb.name: (pb.location.copy(), pb.rotation_quaternion.copy()) for pb in arm.pose.bones}


def apply_blend(pa, pb_, t):
    """Poses the rig between two captured poses (t = 0 -> pa, 1 -> pb_)."""
    arm.animation_data.action = None
    arm.location = Vector()
    for pb in arm.pose.bones:
        (la, qa), (lb, qb) = pa[pb.name], pb_[pb.name]
        pb.location = la.lerp(lb, t)
        pb.rotation_quaternion = qa.slerp(qb, t)
    bpy.context.view_layer.update()


# Feet position of the standing pose (idle, first frame): stays planted while he gets up.
set_frame(ACTIONS['idle'], 1)
FEET_HOME = feet()

# Seated targets, as angles in the side (Y-Z) plane, so both legs come out the same even though the idle
# pose they start from isn't symmetric: thighs about level, shins nearly straight down (ankles just in front
# of the knees), a slight forward lean, and each foot kept at its standing angle so the soles sit flat.
SEATED = dict(lean=16, arm=-22, fore=-30)
THIGH_DIR = (-1.0, -0.04)   # (y, z): -y is forward
SHIN_DIR = (-0.12, -1.0)


def side_angle(name):
    """Angle of a bone in the side (Y-Z) plane, in degrees (what a rotation about world X changes)."""
    M = arm.matrix_world
    d = M @ B(name).tail - M @ B(name).head
    return math.degrees(math.atan2(d.z, d.y))


def wrap(deg):
    return (deg + 180.0) % 360.0 - 180.0


def solve_legs():
    """Per-leg rotations (thigh, knee, foot) that take the idle pose to the seated targets."""
    set_frame(ACTIONS['idle'], 1)
    out = {}
    for side in ('Left', 'Right'):
        foot0 = side_angle(side + 'Foot')
        thigh = wrap(math.degrees(math.atan2(THIGH_DIR[1], THIGH_DIR[0])) - side_angle(side + 'UpLeg'))
        rot(side + 'UpLeg', thigh)
        knee = wrap(math.degrees(math.atan2(SHIN_DIR[1], SHIN_DIR[0])) - side_angle(side + 'Leg'))
        rot(side + 'Leg', knee)
        foot = wrap(foot0 - side_angle(side + 'Foot'))
        out[side] = (thigh, knee, foot)
    return out


LEGS = solve_legs()


def seated_pose(k, lean_extra=0.0):
    """Bends the idle pose toward sitting; k = 1 fully seated, 0 standing."""
    set_frame(ACTIONS['idle'], 1)
    for side in ('Left', 'Right'):
        thigh, knee, foot = LEGS[side]
        rot(side + 'UpLeg', thigh * k)
        rot(side + 'Leg', knee * k)
        rot(side + 'Foot', foot * k)
        rot(side + 'Arm', SEATED['arm'] * k)
        rot(side + 'ForeArm', SEATED['fore'] * k)
    rot('Spine', SEATED['lean'] * k + lean_extra)
    arm.location = FEET_HOME - feet()
    bpy.context.view_layer.update()


# --- render setup (2x size, downsampled later) ---
sc.render.engine = 'BLENDER_EEVEE'
sc.render.film_transparent = True
sc.render.resolution_x = sc.render.resolution_y = 1100 if test else 2200
sc.render.filter_size = 0.75
sc.eevee.taa_render_samples = 16 if test else 64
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


def ss(t):
    t = min(1.0, max(0.0, t)); return t * t * (3 - 2 * t)


if test:
    seated_pose(1.0); render("test_seated")
    set_frame(ACTIONS['idle'], 1); render("test_idle1")
    for f, nm in ((1, "test_wave1"), (73, "test_waveMid"), (int(ACTIONS['wave'].frame_range[1]), "test_waveEnd")):
        set_frame(ACTIONS['wave'], f); arm.location = FEET_HOME - feet(); render(nm)
    set_frame(ACTIONS['idle'], int(ACTIONS['idle'].frame_range[1])); render("test_idleEnd")
    sys.exit(0)

N_STAND = 14
for i in range(N_STAND):
    t = i / (N_STAND - 1)
    k = 1 - ss((t - 0.12) / 0.88)                          # legs straighten after he starts leaning
    seated_pose(k, lean_extra=26 * math.sin(math.pi * min(1.0, t * 1.15)))
    render(f"StandUp_{i:02d}")
    if i == 0:
        # Where his hips are in the seated frame, so the frames can be placed with him sitting mid-seat.
        from bpy_extras.object_utils import world_to_camera_view
        v = world_to_camera_view(sc, cam, arm.matrix_world @ B('Hips').head)
        with open(os.path.join(out_dir, "anchors.json"), "w") as fh:
            json.dump({"hips": [v.x * sc.render.resolution_x, (1 - v.y) * sc.render.resolution_y]}, fh)

STEP = 2                                    # 24 fps animations stored at 12 fps
BLEND = 6                                   # frames (half a second) to ease between animations
set_frame(ACTIONS['idle'], 1); IDLE_START = capture()
wave = ACTIONS['wave']
w0, w1 = int(wave.frame_range[0]), int(wave.frame_range[1])
set_frame(wave, w0); WAVE_START = capture()
set_frame(wave, w1); WAVE_END = capture()


def planted(name):
    arm.location = FEET_HOME - feet()
    bpy.context.view_layer.update()
    render(name)


n = 0
for i in range(1, BLEND + 1):               # idle stance -> start of the wave
    apply_blend(IDLE_START, WAVE_START, ss(i / BLEND)); planted(f"Greet_{n:03d}"); n += 1
for f in range(w0, w1 + 1, STEP):           # the wave
    set_frame(wave, f); planted(f"Greet_{n:03d}"); n += 1
for i in range(1, BLEND + 1):               # end of the wave -> idle stance
    apply_blend(WAVE_END, IDLE_START, ss(i / BLEND)); planted(f"Greet_{n:03d}"); n += 1

idle = ACTIONS['idle']
i0, i1 = int(idle.frame_range[0]), int(idle.frame_range[1])
cut = i1 - STEP * BLEND                    # the idle's last half second is replaced by an ease back to its start
set_frame(idle, cut); IDLE_CUT = capture()
n = 0
for f in range(i0, cut, STEP):
    set_frame(idle, f); planted(f"Idle_{n:03d}"); n += 1
for i in range(BLEND):
    apply_blend(IDLE_CUT, IDLE_START, ss(i / BLEND)); planted(f"Idle_{n:03d}"); n += 1
