# Renders SENTRY from the side (facing right) for the training arena, from the fighter in
# SourceArt/Fighter1 (superhero_fixed.fbx + Mixamo clips):
#   Idle_NNN    "Idle 1" (first 5 s), 12 fps, eased back to its start so it loops
#   Run_NN      "Running 1", forward travel removed (the game moves him)
#   CrouchWalk_NN  "Crouched Walking", travel removed
#   Block_NN, BlockHit_NN  "Body Block": raising the guard to cover the head (held), and absorbing a blocked hit
#   Punch_NN, Uppercut_NN, Kick_NN, Backflip_NN  the attacks on key 2 ("Punching", "Uppercut", "Mma Kick",
#                "Backflip"), eased in from and out to the idle stance; hit frames go to attacks.json
# Run, crouch-walk, crouch, jump and block get in-between frames (SUB = 2: 48 fps) so the motion is smooth.
#   Crouch_NN   "Crouched To Standing" played backward: standing -> crouched, every frame
#   Jump_NN     the airborne part of "Jumping" (feet off the floor), every frame, with the jump's height
#               removed (the game's physics lifts him): first frame = take-off, last = touching down
# The animation FBXs carry the rigged mesh (9 parts) without materials and at 1/100 scale; each part gets its
# material from the same-named part of superhero_fixed.fbx. All frames share one camera; the ground point between
# his feet is written to pivot.json, with the run speed (metres per second, from the clips' own travel)
# so the game can move him without his feet sliding. Run with Blender:
#   blender -b --factory-startup -P Tools/fighter1_arena_frames.py -- <out_dir> [test | crouchwalk | cycles | block | attacks | eyetrack]
# ("eyetrack" renders nothing: it writes EyeTrack.json, his eye's position in every frame, for EyeLightning.)
# ("crouchwalk" renders only CrouchWalk_NN, "cycles" CrouchWalk_NN and Run_NN, plus pivot.json, into an existing folder.)
# then:  python Tools/make_fighter1_arena_frames.py <out_dir>
import bpy, sys, math, os, json
from mathutils import Vector
from bpy_extras.object_utils import world_to_camera_view

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
FIGHTER = os.path.join(ROOT, "SourceArt", "Fighter1")   # model + Mixamo clips (outside Assets: Unity doesn't import them)
MODEL = "superhero_fixed.fbx"
# "idle" (Idle 1) only fixes the camera and the floor spot; the fighter's arena stance is "stance" (Ready Idle).
CLIPS = {"idle": "Idle 1.fbx", "stance": "Ready Idle.fbx", "run": "Running 1.fbx", "crouchwalk": "Crouched Walking.fbx",
         "crouch": "Crouched To Standing.fbx", "jump": "Jumping.fbx", "block": "Body Block.fbx",
         "punch": "Punching.fbx", "uppercut": "Uppercut.fbx", "kick": "Mma Kick.fbx", "backflip": "Backflip.fbx"}
# Attacks: (clip, frame prefix, first clip frame, last clip frame, hit frame). Trimmed to the wind-up, the strike and
# the recovery; the hit frame is where the fist / foot is fully out. The backflip has no hit: it is a dodge, and its
# "hit" pair is the airborne span instead (he travels backward between them).
ATTACKS = [("punch", "Punch", 7, 27, 18), ("uppercut", "Uppercut", 7, 37, 19), ("kick", "Kick", 4, 43, 19),
           ("backflip", "Backflip", 4, 64, (20, 41))]
ATTACK_PLAY_FPS = 60           # attacks are rendered for exactly this playback rate, so every frame shows for the
                               # same time on a 60 Hz screen (no skipped or doubled frames)
ATTACK_SPEED = {"punch": 3.0, "uppercut": 2.5, "kick": 2.5, "backflip": 2.8}    # x the clip's own speed
RECOVERY_SPEED = 0.9           # after the hit, the recovery runs a little slower than the strike (weight)
ATTACK_EASE_IN = 2             # rendered frames easing in from the stance
ATTACK_EASE_OUT = 5            # rendered frames easing back to the stance
BLOCK_GUARD = 27               # Body Block: boxing guard stance, just before the arms go up
BLOCK_COVER = 33               # Body Block: both forearms up covering the head (held while 1 is held)
BLOCK_ABSORB = 40              # Body Block: rocked back behind the arms by a hit
IDLE_LAST = 121
FPS = 24.0
SUB = 2        # movement clips get in-between frames: 24 fps clips rendered at 48 fps, so motion is smoother

args = sys.argv[sys.argv.index('--') + 1:]
out_dir = args[0]
test = len(args) > 1 and args[1] == 'test'
only_crouchwalk = len(args) > 1 and args[1] == 'crouchwalk'
only_cycles = len(args) > 1 and args[1] == 'cycles'          # re-render just the run and crouch-walk cycles
only_block = len(args) > 1 and args[1] == 'block'            # re-render just the block frames
block_test = len(args) > 1 and args[1] == 'blocktest'
only_pivot = len(args) > 1 and args[1] == 'pivot'            # just write pivot.json (incl. the eye position)
only_attacks = len(args) > 1 and args[1] == 'attacks'        # re-render just the attacks (+ attacks.json)
only_stance = len(args) > 1 and args[1] == 'stance'          # re-render the stance loop and everything blended from it
only_eyetrack = len(args) > 1 and args[1] == 'eyetrack'      # render nothing: record the eye in every frame
os.makedirs(out_dir, exist_ok=True)

bpy.ops.wm.read_factory_settings(use_empty=True)
sc = bpy.context.scene


def import_fbx(name):
    before = set(bpy.data.objects)
    bpy.ops.import_scene.fbx(filepath=os.path.join(FIGHTER, name))
    return [o for o in bpy.data.objects if o not in before]


def base_name(o):
    return o.name.split('.0')[0]


MATERIALS = {}
for o in import_fbx(MODEL):
    if o.type == 'MESH':
        MATERIALS[base_name(o)] = [s.material for s in o.material_slots]
    bpy.data.objects.remove(o)


def load_action(name, keep=False):
    objs = import_fbx(name)
    act = [o for o in objs if o.type == 'ARMATURE'][0].animation_data.action
    act.use_fake_user = True
    if not keep:
        for o in objs:
            bpy.data.objects.remove(o)
    return objs, act


rig_objs, ACT_IDLE = load_action(CLIPS["idle"], keep=True)
arm = [o for o in rig_objs if o.type == 'ARMATURE'][0]
for m in (o for o in rig_objs if o.type == 'MESH'):
    m.data.materials.clear()
    for mat in MATERIALS.get(base_name(m), []):
        m.data.materials.append(mat)
arm.scale = (1, 1, 1)                      # Mixamo export is at 1/100 scale
ACT = {"idle": ACT_IDLE}
for key in ("stance", "run", "crouchwalk", "crouch", "jump", "block", "punch", "uppercut", "kick", "backflip"):
    ACT[key] = load_action(CLIPS[key])[1]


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
    whole = int(math.floor(frame))
    sc.frame_set(whole, subframe=frame - whole)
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


def feet_mid():
    return (world('LeftFoot', True) + world('RightFoot', True)) / 2


def lowest_foot():
    return min(world('LeftToeBase').z, world('RightToeBase').z, world('LeftFoot').z, world('RightFoot').z)


def ss(t):
    t = min(1.0, max(0.0, t)); return t * t * (3 - 2 * t)


def rng(action, last=None):
    a0, a1 = (int(v) for v in action.frame_range)
    return a0, min(a1, last) if last else a1


set_frame(ACT["idle"], 1)
HOME = feet_mid(); HOME.z = 0.0
HIPS_STAND = world('Hips')
FLOOR = lowest_foot()


def pin_feet():
    d = HOME - feet_mid(); d.z = 0.0
    arm.location = d
    bpy.context.view_layer.update()


def pin_hips(hips0, keep_height=True):
    """Removes travel: hips stay over the same ground point (bobbing up and down unless keep_height=False)."""
    d = hips0 - world('Hips')
    if keep_height:
        d.z = 0.0
    arm.location = d
    bpy.context.view_layer.update()


def above_floor():
    """Lifts the pose if a foot would poke below the floor (take-off frames with the legs stretched down)."""
    low = lowest_foot()
    if low < FLOOR:
        arm.location.z += FLOOR - low
        bpy.context.view_layer.update()


def travel_speed(action):
    """Forward speed of a locomotion clip in metres per second, from its hips travel over the cycle."""
    a0, a1 = rng(action)
    set_frame(action, a0); p0 = world('Hips')
    set_frame(action, a1); p1 = world('Hips')
    d = p1 - p0; d.z = 0.0
    # Measured along the screen's horizontal: the camera is a little off pure side-on, so the stride the player
    # sees is slightly shorter than the real one, and the game speed must match what is seen.
    screen_x = cam.matrix_world.to_3x3() @ Vector((1.0, 0.0, 0.0))
    return abs(d.dot(screen_x)) / ((a1 - a0) / FPS)


# --- render setup: side view, 2x size (downsampled later) ---
sc.render.engine = 'BLENDER_EEVEE'
sc.render.film_transparent = True
sc.render.resolution_x = sc.render.resolution_y = 800 if test else 1600
sc.render.filter_size = 0.75
sc.eevee.taa_render_samples = 16 if test else 48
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


def render(name):
    sc.render.filepath = os.path.join(out_dir, name + ".png")
    bpy.ops.render.render(write_still=True)


# Airborne span of the jump: frames where both feet are clearly off the floor.
j0, j1 = rng(ACT["jump"])
air = []
for f in range(j0, j1 + 1):
    set_frame(ACT["jump"], f)
    if lowest_foot() > FLOOR + 0.06:
        air.append(f)
JUMP_AIR = (air[0], air[-1]) if air else (j0, j1)

def eye_point():
    """The eye nearest the camera in the stance's first frame (render pixels from the top-left), for the eye laser."""
    e = world_to_camera_view(sc, cam, eye_world())
    return [e.x * sc.render.resolution_x, (1 - e.y) * sc.render.resolution_y]


def eye_world():
    """The eye nearest the camera in the stance's first frame, in world space.
    The rig has no eye bones: from the head mesh, the face points at eye height (30-36% of the way from the Head
    bone to the top of the head, which includes the tall hair), the one furthest forward (the brow / nose bridge),
    moved 3 cm back onto the eye."""
    set_frame(ACT["stance"], 1); pin_feet()
    head, top = world('Head'), world('HeadTop_End')
    lo, hi = head.z + 0.30 * (top.z - head.z), head.z + 0.36 * (top.z - head.z)
    forward = Vector((0.0, -1.0, 0.0))                      # the rig faces -Y
    to_cam = (cam.matrix_world.translation - head); to_cam.z = 0.0; to_cam.normalize()
    best, best_score = None, -1e9
    deps = bpy.context.evaluated_depsgraph_get()
    for o in (o for o in bpy.data.objects if o.type == 'MESH' and base_name(o) == "Superhero_Head"):
        ev = o.evaluated_get(deps)
        me = ev.to_mesh()
        for v in me.vertices:
            w = ev.matrix_world @ v.co
            if lo <= w.z <= hi:
                rel = w - head
                score = rel.dot(forward) + 0.3 * rel.dot(to_cam)   # forward, and on the camera's side
                if score > best_score:
                    best, best_score = w.copy(), score
        ev.to_mesh_clear()
    if best is None:
        best = head + (top - head) * 0.58 + forward * 0.09
    return best - forward * 0.03


p = world_to_camera_view(sc, cam, HOME)
res = sc.render.resolution_x
with open(os.path.join(out_dir, "pivot.json"), "w") as fh:
    json.dump({"x": p.x * res, "y": (1 - p.y) * res, "pxPerMetre": res / cam.data.ortho_scale,
               "runSpeed": round(travel_speed(ACT["run"]), 3),
               "crouchWalkSpeed": round(travel_speed(ACT["crouchwalk"]), 3),
               "jumpAirFrames": list(JUMP_AIR), "subframes": SUB, "eye": eye_point()}, fh)

if only_pivot:
    sys.exit(0)

# "eyetrack": render nothing; replay every frame sequence below exactly as it is rendered and record where his eye
# is in each frame, for the lightning around his eye (EyeLightning). The eye rides rigidly on the Head bone from its
# stance position. Written to <out_dir>/EyeTrack.json: {"frames": [{"name", "x", "y", "depth"}]}, x / y in arena
# units from the feet point (the sprite pivot), facing right, y up; depth is how far (m) the eye is in front of the
# middle of the head toward the camera (below 0 the head hides it, e.g. mid-backflip).
ARENA_UNITS_PER_METRE = 2.2        # make_fighter1_arena_frames.py UNITS_PER_METRE
EYE_TRACK = []
if only_eyetrack:
    _eye = eye_world()
    EYE_LOCAL = (arm.matrix_world @ B('Head').matrix).inverted() @ _eye
    _home = world_to_camera_view(sc, cam, HOME)

    def render(name):
        e = (arm.matrix_world @ B('Head').matrix) @ EYE_LOCAL
        mid = (world('Head') + world('HeadTop_End')) / 2
        pe, pm = world_to_camera_view(sc, cam, e), world_to_camera_view(sc, cam, mid)
        k = cam.data.ortho_scale * ARENA_UNITS_PER_METRE        # square render: both axes span ortho_scale metres
        EYE_TRACK.append({"name": name, "x": round((pe.x - _home.x) * k, 4), "y": round((pe.y - _home.y) * k, 4),
                          "depth": round(pm.z - pe.z, 4)})

if block_test:
    set_frame(ACT["idle"], 1); pin_feet(); render("bt_idle")
    for f in (1, 14, 34, 42, 58):
        set_frame(ACT["block"], f); pin_feet(); render(f"bt_block{f:03d}")
    sys.exit(0)

if len(args) > 1 and args[1] == 'death':      # the campaign KO fall (Tools/death_frames.py), into its own raw folder
    sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
    import death_frames
    death_frames.run(globals(), test=len(args) > 2 and args[2] == 'test')
    sys.exit(0)

if test:
    set_frame(ACT["idle"], 1); pin_feet(); render("test_idle")
    for key, frames in (("run", (1, 6, 12)), ("crouch", (1, 20)),
                        ("jump", (JUMP_AIR[0], (JUMP_AIR[0] + JUMP_AIR[1]) // 2, JUMP_AIR[1]))):
        act = ACT[key]
        set_frame(act, rng(act)[0]); pin_feet(); hips0 = world('Hips')
        for f in frames:
            set_frame(act, f)
            if key == "run":
                pin_hips(hips0)
            elif key == "jump":
                pin_hips(HIPS_STAND, keep_height=False); above_floor()
            else:
                pin_feet()
            render(f"test_{key}{f}")
    sys.exit(0)

def steps(a, b):
    """Frames from a towards b (b not included) in 1/SUB steps, either direction."""
    n = abs(b - a) * SUB
    return [a + (b - a) * i / n for i in range(n)]


def cycle(key, prefix):
    """A locomotion cycle at SUB x the frame rate, with its travel removed at the clip's AVERAGE speed (a straight
    line), not by pinning the hips: the game moves him at a steady speed, so this keeps the planted foot still on the
    floor (pinning the hips would make it drift with the hips' natural speeding up and slowing down).
    The last frame equals the first, so it is skipped."""
    act = ACT[key]; r0, r1 = rng(act)
    set_frame(act, r0); start = world('Hips'); pin_feet(); base = arm.location.copy()
    set_frame(act, r1); end = world('Hips')
    per_frame = (end - start) / (r1 - r0); per_frame.z = 0.0
    for n, f in enumerate(steps(r0, r1)):
        set_frame(act, f)
        arm.location = base - per_frame * (f - r0)
        bpy.context.view_layer.update()
        render(f"{prefix}_{n:02d}")


def block_frames():
    """Block (key 1):
       Block_NN     idle -> boxing guard (blended) -> forearms up covering the head; played forward to block and
                    backward to drop the guard. The last frame is held while 1 is held.
       BlockHit_NN  from the cover pose, rocked back by a blocked hit and back to the cover pose (played once)."""
    i0 = rng(ACT["stance"])[0]
    set_frame(ACT["stance"], i0); idle_pose = capture()
    set_frame(ACT["block"], BLOCK_GUARD); guard_pose = capture()
    n = 0
    blend_frames = 5 * SUB
    for i in range(blend_frames):
        apply_blend(idle_pose, guard_pose, ss(i / blend_frames)); pin_feet(); render(f"Block_{n:02d}"); n += 1
    for f in steps(BLOCK_GUARD, BLOCK_COVER) + [BLOCK_COVER]:
        set_frame(ACT["block"], f); pin_feet(); render(f"Block_{n:02d}"); n += 1
    there = steps(BLOCK_COVER, BLOCK_ABSORB)
    for n, f in enumerate(there + [BLOCK_ABSORB] + list(reversed(there))):
        set_frame(ACT["block"], f); pin_feet(); render(f"BlockHit_{n:02d}")


def attack_frames():
    """Attacks (key 2), each eased in from the idle stance and back out to it. The clips are in place, so each keeps
    ONE footing for the whole clip (the offset that plants the feet on its first frame) instead of re-centring every
    frame: re-centring would slide his body back when a kicking leg reaches forward. Writes attacks.json with each
    attack's frame count and hit frame (the backflip's airborne span instead) in rendered frames, and the playback
    rate. The speed-up is rendered in (clip frames per rendered frame) rather than played faster in the game."""
    i0 = rng(ACT["stance"])[0]
    set_frame(ACT["stance"], i0); pin_feet(); idle_pose, idle_loc = capture(), arm.location.copy()
    info = {}
    only = [k for k in os.environ.get("ATTACKS_ONLY", "").split(",") if k]   # e.g. ATTACKS_ONLY=backflip
    for key, prefix, a, b, hit in ATTACKS:
        if only and key not in only:
            continue
        act = ACT[key]
        set_frame(act, a); pin_feet(); start_pose, loc = capture(), arm.location.copy()
        set_frame(act, b); arm.location = loc; bpy.context.view_layer.update(); end_pose = capture()
        n = 0
        for i in range(ATTACK_EASE_IN):                              # ease in from the stance
            t = ss(i / ATTACK_EASE_IN)
            apply_blend(idle_pose, start_pose, t); arm.location = idle_loc.lerp(loc, t)
            bpy.context.view_layer.update(); render(f"{prefix}_{n:02d}"); n += 1
        # The move, sampled so it plays at ATTACK_SPEED x the clip's speed at ATTACK_PLAY_FPS; slower after the hit.
        step = FPS * ATTACK_SPEED[key] / ATTACK_PLAY_FPS
        first_hit = hit[0] if isinstance(hit, tuple) else hit
        frames, f = [], float(a)
        while f < b:
            frames.append(f)
            f += step if (isinstance(hit, tuple) or f < first_hit) else step * RECOVERY_SPEED
        frames.append(float(b))
        index_of = lambda clip_frame: n + min(range(len(frames)), key=lambda i: abs(frames[i] - clip_frame))
        hit_index = [index_of(h) for h in hit] if isinstance(hit, tuple) else index_of(hit)
        for f in frames:
            set_frame(act, f); arm.location = loc; bpy.context.view_layer.update()
            render(f"{prefix}_{n:02d}"); n += 1
        for i in range(1, ATTACK_EASE_OUT + 1):                      # ease back to the stance
            t = ss(i / ATTACK_EASE_OUT)
            apply_blend(end_pose, idle_pose, t); arm.location = loc.lerp(idle_loc, t)
            bpy.context.view_layer.update(); render(f"{prefix}_{n:02d}"); n += 1
        info[prefix] = {"frames": n, "hit": hit_index, "fps": ATTACK_PLAY_FPS}
    path = os.path.join(out_dir, "attacks.json")
    if only and os.path.exists(path):                       # keep the other attacks' entries
        with open(path) as fh:
            info = {**json.load(fh), **info}
    with open(path, "w") as fh:
        json.dump(info, fh, indent=2)


def stance_frames():
    """Idle_NNN: the "Ready Idle" fighting stance, every frame (24 fps), its last quarter second eased back to the
    first frame so it loops cleanly. Block and attacks start from and return to this stance."""
    STEP, BLEND = 1, 6
    i0, i1 = rng(ACT["stance"])
    set_frame(ACT["stance"], i0); idle_start = capture()
    n = 0
    for f in range(i0, i1 + 1 - BLEND, STEP):
        set_frame(ACT["stance"], f); pin_feet(); render(f"Idle_{n:03d}"); n += 1
    set_frame(ACT["stance"], i1 - BLEND); idle_end = capture()
    for i in range(1, BLEND):
        apply_blend(idle_end, idle_start, ss(i / BLEND)); pin_feet(); render(f"Idle_{n:03d}"); n += 1


if only_attacks:
    attack_frames()
    sys.exit(0)
if only_stance:                 # the stance changed: its loop, the block and the attacks all blend from it
    stance_frames()
    block_frames()
    attack_frames()
    sys.exit(0)

if only_block:
    block_frames()
    sys.exit(0)

cycle("crouchwalk", "CrouchWalk")
if only_cycles:
    cycle("run", "Run")
    sys.exit(0)
if only_crouchwalk:
    sys.exit(0)

block_frames()
attack_frames()

stance_frames()

cycle("run", "Run")

# Crouch: "Crouched To Standing" backward, so frame 0 is standing and the last is fully crouched.
c0, c1 = rng(ACT["crouch"])
for n, f in enumerate(steps(c1, c0) + [c0]):
    set_frame(ACT["crouch"], f); pin_feet(); render(f"Crouch_{n:02d}")

# Jump: the airborne frames, hips held at standing height (the game supplies the height).
for n, f in enumerate(steps(JUMP_AIR[0], JUMP_AIR[1]) + [JUMP_AIR[1]]):
    set_frame(ACT["jump"], f); pin_hips(HIPS_STAND, keep_height=False); above_floor(); render(f"Jump_{n:02d}")

if only_eyetrack:
    with open(os.path.join(out_dir, "EyeTrack.json"), "w") as fh:
        json.dump({"frames": EYE_TRACK}, fh, indent=1)
    print(f"eye track: {len(EYE_TRACK)} frames")
