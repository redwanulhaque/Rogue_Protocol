# Renders the campaign's SOLDIER, ELECTRO (stage 2), from the side for the arena: the same camera, lighting and
# render settings as the fighters (Tools/fighter1_arena_frames.py), so he matches them in size and look.
#   Model:  Assets/Art/Campaign/Stages/Stage_2_SOLDIER/electrowingsuit.fbx, unrigged: Tools/electro_rig.py gives it a
#           Mixamo skeleton (GRUNT's, fitted to his body) and skins it, the wings fixed to his upper back.
# He has no clips of his own: he plays SENTRY's Mixamo clips (SourceArt/Fighter1), the hips' travel scaled to his
# height, rendered like GRUNT's moves (Tools/grunt_enemy_frames.py).
# His attacks are GRUNT's (his own Mixamo clips, Stage_1_GRUNT; ELECTRO's rig is GRUNT's skeleton, so they play as
# they do on GRUNT), with GRUNT's timing: Jab_NN, Elbow_NN, Kick_NN, eased in from the idle stance, trimmed and sped
# up, eased back out; attacks.json: per attack its frame count, hit frames and playback fps. No special.
#   Idle_NNN       SENTRY's "Ready Idle" fighting stance (upright, fists up: it suits his slim build better than the
#                  hunched brawler's "Standing Idle"), every frame (24 fps), the last few eased back to the first so it
#                  loops
#   Run_NN         "Running 1", travel removed (the game moves him)        48 fps (SUB = 2)
#   CrouchWalk_NN  "Crouched Walking", travel removed
#   Crouch_NN      "Crouched To Standing" backward: standing -> crouched
#   Jump_NN        the airborne part of "Jumping", its height removed (the game's physics lifts him)
#   moves.json     runSpeed / crouchWalkSpeed (metres per second, from the clips' travel), subframes
# Run with Blender:
#   blender -b --factory-startup -P Tools/electro_enemy_frames.py -- <out_dir> [test | movetest | moves | idle | portrait | attacks | attacktest]
# His KO fall, GRUNT's "Zombie Death" (Tools/death_frames.py; into its own folder, the camera is widened):
#   blender -b --factory-startup -P Tools/electro_enemy_frames.py -- <death_raw_dir> death [test]
#   python Tools/make_death_frames.py <death_raw_dir> electro
# ("attacks": only the attacks, into a folder that already has his idle and moves; "attacktest": a few of their frames)
# ("idle": only the idle loop, into a folder that already has his moves)
# ("portrait": only Portrait.png, his stance three-quarters from the front facing left, for his campaign card and the
#  VS screen; make_electro_enemy_frames.py crops it into the stage folder)
# then:  python Tools/make_electro_enemy_frames.py <out_dir>
import bpy, sys, math, os, json
from mathutils import Vector
from bpy_extras.object_utils import world_to_camera_view

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import electro_rig

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
SENTRY = os.path.join(ROOT, "SourceArt", "Fighter1")
IDLE_CLIP = os.path.join(SENTRY, "Ready Idle.fbx")
IDLE_FPS = 24.0     # the idle clip's rate (as SENTRY's)
MOVE_CLIPS = {"run": "Running 1.fbx", "crouchwalk": "Crouched Walking.fbx", "crouch": "Crouched To Standing.fbx",
              "jump": "Jumping.fbx"}
MOVE_FPS = 24.0     # the Mixamo clips' rate
SUB = 2             # in-between frames for the moves: rendered at 48 fps, like SENTRY's

args = sys.argv[sys.argv.index('--') + 1:]
out_dir = args[0]
test = len(args) > 1 and args[1] == 'test'
move_test = len(args) > 1 and args[1] == 'movetest'
only_moves = len(args) > 1 and args[1] == 'moves'
portrait = len(args) > 1 and args[1] == 'portrait'
only_idle = len(args) > 1 and args[1] == 'idle'
only_attacks = len(args) > 1 and args[1] == 'attacks'
attack_test = len(args) > 1 and args[1] == 'attacktest'
death = len(args) > 1 and args[1] == 'death'
GRUNT_DIR = os.path.join(ROOT, "Assets", "Art", "Campaign", "Stages", "Stage_1_GRUNT")
ATTACK_CLIPS = {"jabcross": "Jab Cross.fbx", "elbow": "Elbow Punch.fbx", "kick": "Mma Kick.fbx"}
# As GRUNT's (Tools/grunt_enemy_frames.py): (clip, prefix, first frame, last frame, hit frames, speed x the clip's).
ATTACKS = [("jabcross", "Jab", 1, 37, (15, 22), 1.6), ("elbow", "Elbow", 1, 45, (23,), 1.5),
           ("kick", "Kick", 1, 48, (30,), 1.5)]
ATTACK_PLAY_FPS = 60
ATTACK_CLIP_FPS = 30.0      # GRUNT's clips' rate
ATTACK_EASE_IN = 6          # rendered frames from the idle stance into the attack's guard
ATTACK_EASE_OUT = 8
os.makedirs(out_dir, exist_ok=True)

bpy.ops.wm.read_factory_settings(use_empty=True)
sc = bpy.context.scene

arm, MESHES = electro_rig.build()
# His wing vertices (found as the rig found them, in the rest pose): lying on his back, they fold under him into the
# floor rather than hold him up off it (the KO fall's floor test leaves them out).
WING_VERTS = {m.name: {v.index for v in m.data.vertices if electro_rig._wing(m.matrix_world @ v.co)} for m in MESHES}
HIPS = arm.data.bones['mixamorig:Hips'].head_local.length


def fcurves(action):
    if hasattr(action, "layers") and len(action.layers):          # Blender 4.4+: layered actions
        return [fc for st in action.layers[0].strips for bag in st.channelbags for fc in bag.fcurves]
    return list(action.fcurves)


def load_move(name):   # name: one of SENTRY's clips, or a full path
    """One of SENTRY's clips as an action for ELECTRO's rig: the bone rotations carry over as they are (same Mixamo
    skeleton); the hips' movement is scaled from SENTRY's height to his."""
    objs = electro_rig._import(os.path.join(SENTRY, name))     # (an absolute path is used as it is)
    src = [o for o in objs if o.type == 'ARMATURE'][0]
    act = src.animation_data.action
    act.use_fake_user = True
    k = HIPS / src.data.bones['mixamorig:Hips'].head_local.length
    for fc in fcurves(act):
        if fc.data_path == 'pose.bones["mixamorig:Hips"].location':
            for kp in fc.keyframe_points:
                kp.co.y *= k; kp.handle_left.y *= k; kp.handle_right.y *= k
    for o in objs:
        bpy.data.objects.remove(o)
    return act


IDLE = load_move(IDLE_CLIP)
CLIP_FPS = IDLE_FPS
ACT = {key: load_move(clip) for key, clip in MOVE_CLIPS.items()} if not (test or portrait or only_idle or only_attacks or attack_test) else {}
if only_attacks or attack_test or not (test or portrait or only_idle):
    ACT.update({key: load_move(os.path.join(GRUNT_DIR, clip)) for key, clip in ATTACK_CLIPS.items()})
if arm.animation_data is None:
    arm.animation_data_create()


def world(n, tail=False):
    pb = arm.pose.bones['mixamorig:' + n]
    return arm.matrix_world @ (pb.tail if tail else pb.head)


def use_action(action):
    ad = arm.animation_data
    ad.action = action
    if hasattr(ad, "action_slot") and getattr(action, "slots", None):
        ad.action_slot = action.slots[0]


def set_frame(frame, action=None):
    arm.location = Vector()
    use_action(action or IDLE)
    whole = int(math.floor(frame))
    sc.frame_set(whole, subframe=frame - whole)
    bpy.context.view_layer.update()
    # Detach the clip, keeping the pose: otherwise rendering re-applies the clip over blended poses.
    arm.animation_data.action = None


def capture():
    return {pb.name: (pb.location.copy(), pb.rotation_quaternion.copy()) for pb in arm.pose.bones}


def apply_pose(pose):
    for pb in arm.pose.bones:
        pb.location, pb.rotation_quaternion = pose[pb.name][0].copy(), pose[pb.name][1].copy()
    bpy.context.view_layer.update()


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


def lowest_foot():
    return min(world('LeftToeBase').z, world('RightToeBase').z, world('LeftFoot').z, world('RightFoot').z)


def rng(action):
    a0, a1 = (int(v) for v in action.frame_range)
    return a0, a1


i0, i1 = (int(v) for v in IDLE.frame_range)
set_frame(i0)
HOME = feet_mid(); HOME.z = 0.0
HIPS_STAND = world('Hips')
FLOOR = lowest_foot()


def pin_hips(hips0, keep_height=True):
    """Removes travel: hips stay over the same ground point."""
    d = hips0 - world('Hips')
    if keep_height:
        d.z = 0.0
    arm.location = d
    bpy.context.view_layer.update()


def above_floor():
    low = lowest_foot()
    if low < FLOOR:
        arm.location.z += FLOOR - low
        bpy.context.view_layer.update()


def pin_feet():
    d = HOME - feet_mid(); d.z = 0.0
    arm.location = d
    bpy.context.view_layer.update()


# --- render setup: identical to the fighters' (side view, 2x size, downsampled later) ---
sc.render.engine = 'BLENDER_EEVEE'
sc.render.film_transparent = True
sc.render.resolution_x = sc.render.resolution_y = 800 if (test or move_test) else 1600
sc.render.filter_size = 0.75
sc.eevee.taa_render_samples = 16 if (test or move_test) else 48
sc.view_settings.view_transform = 'Standard'
w = bpy.data.worlds.new("w"); sc.world = w; w.use_nodes = True
bg = w.node_tree.nodes['Background']; bg.inputs[0].default_value = (0.08, 0.10, 0.16, 1); bg.inputs[1].default_value = 0.8


def light(e, c, r):
    l = bpy.data.objects.new("L", bpy.data.lights.new("L", 'SUN')); l.data.energy = e; l.data.color = c
    l.rotation_euler = [math.radians(a) for a in r]; sc.collection.objects.link(l)


# The fighters' own setup (Tools/fighter1_arena_frames.py): he faces screen right in the stance, like SENTRY.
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


p = world_to_camera_view(sc, cam, HOME)
res = sc.render.resolution_x
with open(os.path.join(out_dir, "pivot.json"), "w") as fh:
    json.dump({"x": p.x * res, "y": (1 - p.y) * res, "pxPerMetre": res / cam.data.ortho_scale,
               "idleFps": CLIP_FPS}, fh)

if len(args) > 1 and args[1] == 'guard':
    # His boxing guard (Tools/guard_frames.py).
    sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
    import guard_frames
    _clip = load_move(guard_frames.CLIP)
    guard_frames.run(dict(arm=arm, sc=sc, capture=capture, apply_blend=apply_blend, pin_feet=pin_feet, ss=ss, world=world,
                          render=render, out_dir=out_dir, set_frame=set_frame, idle_first=i0, clip_fps=30.0),
                     _clip, "SOLDIER", test=len(args) > 2 and args[2] == 'test')
    sys.exit(0)

if death:
    # GRUNT's KO fall on his rig (GRUNT's skeleton). Filmed facing screen right, he falls backward toward screen left.
    import death_frames
    g = dict(arm=arm, sc=sc, cam=cam, capture=capture, apply_blend=apply_blend, pin_feet=pin_feet, ss=ss,
             out_dir=out_dir, HOME=HOME, ACT={"stance": IDLE}, set_frame=lambda act, f: set_frame(f, act),
             floor_skip=WING_VERTS)
    death_frames.run(g, test=len(args) > 2 and args[2] == 'test', **death_frames.ZOMBIE_DEATH, back=-1.0)
    sys.exit(0)

def travel_speed(action):
    a0, a1 = rng(action)
    set_frame(a0, action); p0 = world('Hips')
    set_frame(a1, action); p1 = world('Hips')
    d = p1 - p0; d.z = 0.0
    screen_x = cam.matrix_world.to_3x3() @ Vector((1.0, 0.0, 0.0))
    return abs(d.dot(screen_x)) / ((a1 - a0) / MOVE_FPS)


def steps(a, b):
    n = abs(b - a) * SUB
    return [a + (b - a) * i / n for i in range(n)]


def jump_air():
    j0, j1 = rng(ACT["jump"])
    air = [f for f in range(j0, j1 + 1) if (set_frame(f, ACT["jump"]) or True) and lowest_foot() > FLOOR + 0.06]
    return (air[0], air[-1]) if air else (j0, j1)


def cycle(key, prefix):
    """A locomotion cycle with its travel removed at the clip's average speed (see fighter1_arena_frames.py)."""
    act = ACT[key]; r0, r1 = rng(act)
    set_frame(r0, act); start = world('Hips'); pin_feet(); base = arm.location.copy()
    set_frame(r1, act); end = world('Hips')
    per_frame = (end - start) / (r1 - r0); per_frame.z = 0.0
    for n, f in enumerate(steps(r0, r1)):
        set_frame(f, act)
        arm.location = base - per_frame * (f - r0)
        bpy.context.view_layer.update()
        render(f"{prefix}_{n:02d}")


def move_frames():
    air = jump_air()
    with open(os.path.join(out_dir, "moves.json"), "w") as fh:
        json.dump({"runSpeed": round(travel_speed(ACT["run"]), 3),
                   "crouchWalkSpeed": round(travel_speed(ACT["crouchwalk"]), 3),
                   "jumpAirFrames": list(air), "subframes": SUB}, fh)
    cycle("run", "Run")
    cycle("crouchwalk", "CrouchWalk")
    c0, c1 = rng(ACT["crouch"])
    for n, f in enumerate(steps(c1, c0) + [c0]):
        set_frame(f, ACT["crouch"]); pin_feet(); render(f"Crouch_{n:02d}")
    for n, f in enumerate(steps(air[0], air[1]) + [air[1]]):
        set_frame(f, ACT["jump"]); pin_hips(HIPS_STAND, keep_height=False); above_floor(); render(f"Jump_{n:02d}")


def attack_frames():
    """Jab / Elbow / Kick: eased in from the idle stance, the move sampled for ATTACK_PLAY_FPS at its speed, eased
    out; one footing for the whole move (from its first frame) so a lunge reaches forward in the sprite."""
    set_frame(i0); pin_feet(); idle_pose, idle_loc = capture(), arm.location.copy()
    info = {}
    for key, prefix, a, b, hits, speed in ATTACKS:
        act = ACT[key]
        set_frame(a, act); pin_feet(); start_pose, loc = capture(), arm.location.copy()
        set_frame(b, act); end_pose = capture()
        n = 0
        for i in range(ATTACK_EASE_IN):
            t = ss(i / ATTACK_EASE_IN)
            apply_blend(idle_pose, start_pose, t); arm.location = idle_loc.lerp(loc, t)
            bpy.context.view_layer.update(); render(f"{prefix}_{n:02d}"); n += 1
        step = ATTACK_CLIP_FPS * speed / ATTACK_PLAY_FPS
        frames, f = [], float(a)
        while f < b:
            frames.append(f); f += step
        frames.append(float(b))
        hit_index = [n + min(range(len(frames)), key=lambda i: abs(frames[i] - h)) for h in hits]
        for f in frames:
            set_frame(f, act); arm.location = loc; bpy.context.view_layer.update()
            render(f"{prefix}_{n:02d}"); n += 1
        for i in range(1, ATTACK_EASE_OUT + 1):
            t = ss(i / ATTACK_EASE_OUT)
            apply_blend(end_pose, idle_pose, t); arm.location = loc.lerp(idle_loc, t)
            bpy.context.view_layer.update(); render(f"{prefix}_{n:02d}"); n += 1
        info[prefix] = {"frames": n, "hits": hit_index, "fps": ATTACK_PLAY_FPS}
    with open(os.path.join(out_dir, "attacks.json"), "w") as fh:
        json.dump(info, fh, indent=2)
    print("attacks:", info)


if attack_test:
    for key, prefix, a, b, hits, speed in ATTACKS:
        act = ACT[key]
        set_frame(a, act); pin_feet(); loc = arm.location.copy()
        for f in (a, hits[0], b):
            set_frame(f, act); arm.location = loc; bpy.context.view_layer.update(); render(f"at_{prefix}_{f:03d}")
    sys.exit(0)

if only_attacks:
    attack_frames()
    sys.exit(0)

if move_test:
    air = jump_air()
    for key, frames in (("run", (1, 6, 12)), ("crouch", (1, 20)), ("crouchwalk", (1, 15)),
                        ("jump", (air[0], (air[0] + air[1]) // 2, air[1]))):
        act = ACT[key]
        set_frame(rng(act)[0], act); pin_feet(); hips0 = world('Hips')
        for f in frames:
            set_frame(f, act)
            if key in ("run", "crouchwalk"):
                pin_hips(hips0)
            elif key == "jump":
                pin_hips(HIPS_STAND, keep_height=False); above_floor()
            else:
                pin_feet()
            render(f"mt_{key}{f}")
    sys.exit(0)

if only_moves:
    move_frames()
    sys.exit(0)

if portrait:
    # From his front: his stance turns his chest to the fighters' side, so he is filmed from there with their lights
    # (nearly chest-on; not mirrored, which would reverse the RP logo on his suit).
    set_frame(i0); pin_feet()
    a = math.radians(-40)
    cam.data.ortho_scale = 3.2
    look = Vector((HOME.x, HOME.y, 1.15))
    cam.location = look + Vector((math.sin(a) * 6, -math.cos(a) * 6, 0.6))
    cam.rotation_euler = (math.radians(84.3), 0, a)
    sc.render.resolution_x = sc.render.resolution_y = 2000
    render("Portrait")
    sys.exit(0)

if test:
    for f in (i0, (i0 + i1) // 2):
        set_frame(f); pin_feet(); render(f"test_idle{f}")
    sys.exit(0)

# The loop: every frame, the last BLEND eased back into the first so it loops without a pop.
BLEND = 6
set_frame(i0); start = capture()
n = 0
for f in range(i0, i1 + 1 - BLEND):
    set_frame(f); pin_feet(); render(f"Idle_{n:03d}"); n += 1
set_frame(i1 - BLEND); end = capture()
for i in range(1, BLEND):
    apply_blend(end, start, ss(i / BLEND)); pin_feet(); render(f"Idle_{n:03d}"); n += 1
print(f"rendered {n} idle frames")
if not only_idle:
    move_frames()
    attack_frames()
