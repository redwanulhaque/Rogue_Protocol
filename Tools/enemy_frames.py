# Renders a campaign enemy that shares GRUNT's normal attacks (CORPORAL, SERGEANT, ...) from the side for the arena:
# a copy of Tools/grunt_enemy_frames.py (same camera, lights, idle, moves and attacks, so they match GRUNT in size,
# look and timing) for a model rigged by Tools/rig_enemy.py:
#   Model:  SourceArt/Enemies/<RANK>/<rank>_rigged.blend
#   Idle:   his own (SourceArt/Enemies/<RANK>/<rank> idle.fbx) if there is one, else GRUNT's "Ninja Idle";
#           every frame, eased back to loop. The attacks ease in from and out to it, and the portrait shows it.
#   Moves:  SENTRY's run / crouch-walk / crouch / jump clips (SourceArt/Fighter1)
#   Attacks: GRUNT's Jab Cross, Elbow Punch and Mma Kick (Jab_NN, Elbow_NN, Kick_NN), the same trims and speeds.
#   Special: his own Mixamo clip (SourceArt/Enemies/<RANK>/<rank> special.fbx), see SPECIALS: CORPORAL's shot,
#            SERGEANT's slam, LIEUTENANT's double kick.
# Every clip's hip movement is scaled from its own skeleton's height to this enemy's.
# Writes <out_dir>/*.png, pivot.json, moves.json, attacks.json; then:
#   python Tools/make_enemy_frames.py <RANK> <out_dir>
# Run with Blender:
#   blender -b --factory-startup -P Tools/enemy_frames.py -- <RANK> <out_dir> [test | movetest | moves | attacks | portrait]
# ("portrait": only the campaign portrait, Portrait.png, from three-quarters front)
# An attack that leaves the picture (SERGEANT's leap went out of the top) is rendered again with a camera that sees
# twice as far, at the same scale; those frames get their own box and pivot:
#   blender -b --factory-startup -P Tools/enemy_frames.py -- <RANK> <wide_raw_dir> wide Special[,Elbow,...]
#   python Tools/make_enemy_frames.py <RANK> <wide_raw_dir> wide
# His KO fall, GRUNT's "Zombie Death" (Tools/death_frames.py; into its own folder, the camera is widened):
#   blender -b --factory-startup -P Tools/enemy_frames.py -- <RANK> <death_raw_dir> death [test]
#   python Tools/make_death_frames.py <death_raw_dir> <rank>
# VOID CAESAR getting back up for round 2 (Mixamo "Stand Up"): the same two commands with "rise" for "death", and
#   python Tools/make_death_frames.py <rise_raw_dir> general rise
import bpy, sys, math, os, json
from mathutils import Vector
from bpy_extras.object_utils import world_to_camera_view

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
STAGE_DIR = os.path.join(ROOT, "Assets", "Art", "Campaign", "Stages", "Stage_1_GRUNT")    # GRUNT's clips
IDLE_CLIP = os.path.join(STAGE_DIR, "Ninja Idle.fbx")
SENTRY = os.path.join(ROOT, "SourceArt", "Fighter1")
MOVE_CLIPS = {"run": "Running 1.fbx", "crouchwalk": "Crouched Walking.fbx", "crouch": "Crouched To Standing.fbx",
              "jump": "Jumping.fbx"}
MOVE_FPS = 24.0     # the Mixamo clips' rate
SUB = 2             # in-between frames for the moves: rendered at 48 fps, like SENTRY's

args = sys.argv[sys.argv.index('--') + 1:]
RANK = args.pop(0).upper()
BODY = os.path.join(ROOT, "SourceArt", "Enemies", RANK, f"{RANK.lower()}_rigged.blend")
# His own idle if there is one (SourceArt/Enemies/<RANK>/<rank> idle.fbx, a Mixamo clip), else GRUNT's.
OWN_IDLE = os.path.join(ROOT, "SourceArt", "Enemies", RANK, f"{RANK.lower()} idle.fbx")
if os.path.exists(OWN_IDLE):
    IDLE_CLIP = OWN_IDLE
print("idle clip:", IDLE_CLIP)
out_dir = args[0]
test = len(args) > 1 and args[1] == 'test'
move_test = len(args) > 1 and args[1] == 'movetest'
only_moves = len(args) > 1 and args[1] == 'moves'
only_attacks = len(args) > 1 and args[1] == 'attacks'
extras_mode = len(args) > 1 and args[1] == 'extras'     # VOID CAESAR's other moves, merged into attacks.json
WIDE = args[2].split(",") if len(args) > 2 and args[1] == 'wide' else None      # only these attacks, with a wide camera
attack_test = len(args) > 1 and args[1] == 'attacktest'     # sample frames of his own attack clips + their reach
ATTACK_CLIPS = {"jabcross": "Jab Cross.fbx", "elbow": "Elbow Punch.fbx", "kick": "Mma Kick.fbx"}   # GRUNT's, in STAGE_DIR
# (clip, prefix, first frame, last frame, hit frames, speed x the clip's). Trimmed where he is back in his guard.
ATTACKS = [("jabcross", "Jab", 1, 37, (15, 22), 1.6), ("elbow", "Elbow", 1, 45, (23,), 1.5),
           ("kick", "Kick", 1, 48, (30,), 1.5)]
HURRICANE = None            # GRUNT's spin is his alone
# Each enemy's special: its Mixamo clip (SourceArt/Enemies/<RANK>/<rank> special.fbx) and what it does. The moment it
# fires is found in the clip: a projectile leaves the gun's muzzle when the gun arm reaches furthest forward; a slam
# lands where he is lowest after his leap. A slam's leap carries him forward: the frames stay in place and the game
# moves him over the leap (its frames and distance go to attacks.json, as GRUNT's Hurricane travel). Without the clip
# he has no special.
# "clip": the clip frames kept (Gunplay goes on to twirl the gun by his head; the Mutant Jump Attack is up again by 90);
# "gun": a pistol in his right hand while he fires (the clip has none).
# "kick": a close hit that travels (LIEUTENANT's Inverted Double Kick To Kip Up: a run-up, a handspring, both feet
# driven forward at chest height, down on his back and a kip-up). It lands when both feet are furthest in front of
# him while up high; the run-up's path goes to attacks.json like a slam's leap (the game carries him over it).
# Trimmed at 70, crouched after the kip-up (the clip walks on from there); "ease_out": a longer rise to his guard.
# CAPTAIN's Drop Kick: a run-up, a jump and one foot driven out at head height, then down and up again. "hit": the clip
# frame it lands (his leading foot furthest out, frame 34; the other foot is already dropping, so the both-feet rule
# misses it), measured at that foot. "hold_forward": his path keeps its furthest point (he falls back as far as he
# jumped, so the clip's path ends where it began and the game could not aim it at the player).
SPECIALS = {"CORPORAL": {"kind": "projectile", "speed": 1.2, "clip": (1, 40), "gun": True},
            "SERGEANT": {"kind": "slam", "speed": 1.3, "clip": (5, 92), "ease_in": 12},   # from 5: arms already up, as his guard
            "LIEUTENANT": {"kind": "kick", "speed": 1.3, "clip": (1, 70), "ease_out": 14},
            "CAPTAIN": {"kind": "kick", "speed": 1.3, "clip": (1, 71), "hit": 34, "hold_forward": True},
            # COMMANDER "SPIRAL-X": Mixamo "Flip Kick" (a backflip into a kick), 61 frames.
            "COMMANDER": {"kind": "kick", "speed": 1.3, "clip": (1, 61), "ease_out": 12},
            # GENERAL "VOID CAESAR": Mixamo "Stomp" (a hard floor stomp), 56 frames.
            # VOID CAESAR: hand-keyed (Tools/general_moves.py, posed by Tools/handkey.py; no Mixamo clip has them).
            # "dive" (Psycho Crusher): a charge, body flat and fists first; hits where his fists lead, at "hit".
            "GENERAL": {"kind": "dive", "speed": 1.0, "clip": (1, 56), "hit": 36, "hits": (30, 36, 40), "keys": "crusher",
                        "ease_out": 10},
            "GENERAL:scissor": {"kind": "kick", "speed": 1.0, "clip": (1, 28), "hit": 17, "keys": "scissor",
                                "ease_out": 8},
            # His other moves: Mixamo "Uppercut" and "Cross Punch" (hit at the fist furthest out), and a hand-keyed
            # crouching low kick (Tools/general_moves.py). "extras" mode renders them (prefixes below).
            "GENERAL:uppercut": {"kind": "punch", "speed": 1.2, "clipfile": "general uppercut.fbx", "ease_out": 8},
            "GENERAL:heavy": {"kind": "punch", "speed": 1.4, "clip": (14, 52), "clipfile": "general punch.fbx", "ease_out": 8},
            "GENERAL:lowkick": {"kind": "kick", "speed": 1.0, "clip": (1, 28), "hit": 12, "keys": "lowkick",
                                "ease_out": 8}}
EXTRA_LIST = [("Scissor", "scissor"), ("Uppercut", "uppercut"), ("Heavy", "heavy"), ("LowKick", "lowkick")] \
    if RANK == "GENERAL" else []
GUARD_CLIP = os.path.join(ROOT, "SourceArt", "Enemies", RANK, f"{RANK.lower()} block.fbx")
SPECIALS["GENERAL:crusher"] = SPECIALS["GENERAL"]
_variant = args[2] if len(args) > 2 and args[1] == 'specialtest' else None
SPECIAL = SPECIALS.get(RANK + ":" + _variant) if _variant else SPECIALS.get(RANK)
SPECIAL_CLIP = os.path.join(ROOT, "SourceArt", "Enemies", RANK, f"{RANK.lower()} special.fbx")
if SPECIAL is not None and not SPECIAL.get("keys") and not SPECIAL.get("clipfile") and not os.path.exists(SPECIAL_CLIP):
    print("no special clip yet:", SPECIAL_CLIP)
    SPECIAL = None
ATTACK_PLAY_FPS = 60
ATTACK_EASE_IN = 6          # rendered frames from the idle stance into the attack's guard (a visible wind-up)
ATTACK_EASE_OUT = 8
os.makedirs(out_dir, exist_ok=True)

bpy.ops.wm.read_factory_settings(use_empty=True)
sc = bpy.context.scene


def import_fbx(path):
    before = set(bpy.data.objects)
    bpy.ops.import_scene.fbx(filepath=path)
    return [o for o in bpy.data.objects if o not in before]


bpy.ops.wm.open_mainfile(filepath=BODY)       # the rigged model, in its own materials (Tools/rig_enemy.py)
sc = bpy.context.scene
arm = bpy.data.objects[f"{RANK.title()}Rig"]
arm.animation_data_create()
OUR_HIPS = arm.data.bones['mixamorig:Hips'].head_local.length


def fcurves(action):
    if hasattr(action, "layers") and len(action.layers):          # Blender 4.4+: layered actions
        return [fc for st in action.layers[0].strips for bag in st.channelbags for fc in bag.fcurves]
    return list(action.fcurves)


def load_clip(path):
    """A Mixamo clip as an action for this enemy's rig: the bone rotations carry over as they are (same Mixamo
    skeleton); the hips' movement is scaled from the clip's skeleton's height to his."""
    objs = import_fbx(path)
    src = [o for o in objs if o.type == 'ARMATURE'][0]
    act = src.animation_data.action
    act.use_fake_user = True
    k = OUR_HIPS / src.data.bones['mixamorig:Hips'].head_local.length
    for fc in fcurves(act):
        if fc.data_path == 'pose.bones["mixamorig:Hips"].location':
            for kp in fc.keyframe_points:
                kp.co.y *= k; kp.handle_left.y *= k; kp.handle_right.y *= k
    for o in objs:
        bpy.data.objects.remove(o)
    return act


def load_keys(name):
    """A hand-keyed move (Tools/general_moves.py) as an action on this rig."""
    import importlib
    here = os.path.dirname(os.path.abspath(__file__))
    if here not in sys.path:
        sys.path.insert(0, here)
    import handkey, general_moves
    importlib.reload(handkey); importlib.reload(general_moves)
    return handkey.build(arm, general_moves.MOVES[name], name)


def load_move(name):
    return load_clip(os.path.join(SENTRY, name))


IDLE = load_clip(IDLE_CLIP)
CLIP_FPS = sc.render.fps / sc.render.fps_base          # the import sets the scene to the clip's rate
GRUNT_IDLE = os.path.join(STAGE_DIR, "Ninja Idle.fbx")
print(f"clip {IDLE.name} frames {tuple(IDLE.frame_range)} at {CLIP_FPS} fps")

ACT = {key: load_move(clip) for key, clip in MOVE_CLIPS.items()} if not (test or attack_test or only_attacks or extras_mode) else {}
if only_attacks:
    ACT["crouch"] = load_move(MOVE_CLIPS["crouch"])


def load_own(name):
    """One of GRUNT's attack clips (exported on his rig), for this enemy."""
    return load_clip(os.path.join(STAGE_DIR, name))


if extras_mode:
    for _p, _v in EXTRA_LIST:
        _sp = SPECIALS[RANK + ":" + _v]
        ACT[_v] = load_keys(_sp["keys"]) if _sp.get("keys") else load_clip(
            os.path.join(ROOT, "SourceArt", "Enemies", RANK, _sp["clipfile"]))
    ACT["guard"] = load_clip(GUARD_CLIP)
elif attack_test or not (test or move_test or only_moves):
    ACT.update({key: load_own(clip) for key, clip in ATTACK_CLIPS.items()})
    if SPECIAL is not None:
        ACT["special"] = load_keys(SPECIAL["keys"]) if SPECIAL.get("keys") else load_clip(
            os.path.join(ROOT, "SourceArt", "Enemies", RANK, SPECIAL["clipfile"]) if SPECIAL.get("clipfile") else SPECIAL_CLIP)


def world(n, tail=False):
    pb = arm.pose.bones['mixamorig:' + n]
    return arm.matrix_world @ (pb.tail if tail else pb.head)


def use_action(action):
    ad = arm.animation_data
    ad.action = action
    if hasattr(ad, "action_slot") and getattr(action, "slots", None):
        ad.action_slot = action.slots[0]


IDLE_YAW = 0.0      # turn applied to his own idle at the hips (radians), so he stands the way GRUNT's idle does
IDLE_TOWARD_FIGHT = -90.0   # degrees, on top of matching GRUNT's hips


YAWS = {}           # id(action) -> turn applied at the hips, so a clip starts facing the way the idle does


def set_frame(frame, action=None):
    arm.location = Vector()
    use_action(action or IDLE)
    whole = int(math.floor(frame))
    sc.frame_set(whole, subframe=frame - whole)
    bpy.context.view_layer.update()
    # Detach the clip, keeping the pose: otherwise rendering re-applies the clip over blended poses.
    arm.animation_data.action = None
    if (action or IDLE) is IDLE and IDLE_YAW:
        turn_hips(IDLE_YAW)
    elif action is not None and id(action) in YAWS:
        turn_hips(YAWS[id(action)])


def turn_hips(angle):
    """Turns the whole body about the vertical through the hips (the hips bone carries everything)."""
    from mathutils import Matrix
    pb = arm.pose.bones['mixamorig:Hips']
    M = arm.matrix_world
    head = M @ pb.head
    R = Matrix.Translation(head) @ Matrix.Rotation(angle, 4, 'Z') @ Matrix.Translation(-head)
    pb.matrix = M.inverted() @ (R @ (M @ pb.matrix))
    bpy.context.view_layer.update()


def hips_heading(action):
    """Which way the hips' left-to-right line points at the clip's first frame (radians, about the vertical)."""
    use_action(action)
    sc.frame_set(int(action.frame_range[0]))
    bpy.context.view_layer.update()
    v = world('RightUpLeg') - world('LeftUpLeg')
    arm.animation_data.action = None
    return math.atan2(v.y, v.x)


if IDLE_CLIP != GRUNT_IDLE:
    # His own idle may stand turned another way than GRUNT's, which the camera is placed for: turn it to match, so
    # he is filmed three-quarters from the front like GRUNT, and his attacks ease in from a stance facing their way.
    d = hips_heading(load_clip(GRUNT_IDLE)) - hips_heading(IDLE)
    # Matching the hips squares him up to the camera (a boxer's guard turns the shoulders more than GRUNT's stance):
    # turn him a little further toward the fight, three-quarters on, as GRUNT stands.
    d += math.radians(IDLE_TOWARD_FIGHT)
    IDLE_YAW = math.atan2(math.sin(d), math.cos(d))
    print(f"idle turned {math.degrees(IDLE_YAW):.1f} degrees to face like GRUNT's")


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
sc.render.resolution_x = sc.render.resolution_y = 800 if (test or move_test or attack_test) else 1600
sc.render.filter_size = 0.75
sc.eevee.taa_render_samples = 16 if (test or move_test or attack_test) else 48
sc.view_settings.view_transform = 'Standard'
w = bpy.data.worlds.new("w"); sc.world = w; w.use_nodes = True
bg = w.node_tree.nodes['Background']; bg.inputs[0].default_value = (0.08, 0.10, 0.16, 1); bg.inputs[1].default_value = 0.8


def light(e, c, r):
    l = bpy.data.objects.new("L", bpy.data.lights.new("L", 'SUN')); l.data.energy = e; l.data.color = c
    l.rotation_euler = [math.radians(a) for a in r]; sc.collection.objects.link(l)


# Mirrored to the fighters' setup (camera and lights on his other side): the Ninja Idle stance turns his back to the
# fighters' camera, so he is filmed from the front side, facing screen LEFT; make_grunt_enemy_frames.py flips the
# frames to face right like every other sprite (the game mirrors him to face the player).
light(2.6, (0.95, 0.95, 1.0), (55, 0, 75)); light(3.4, (1.0, 0.25, 0.75), (75, 0, -120)); light(3.0, (0.2, 0.8, 1.0), (70, 0, 160))
cam = bpy.data.objects.new("C", bpy.data.cameras.new("C")); sc.collection.objects.link(cam); sc.camera = cam
cam.data.type = 'ORTHO'; cam.data.ortho_scale = 2.6
a = math.radians(78)                        # almost pure side view, from his front side
look = Vector((HOME.x, HOME.y, 1.0))
cam.location = look + Vector((math.sin(a) * 6, -math.cos(a) * 6, 0.25))
cam.rotation_euler = (math.radians(87.6), 0, a)
if WIDE:
    cam.data.ortho_scale *= 2
    sc.render.resolution_x = sc.render.resolution_y = sc.render.resolution_x * 2
    cam.location.z += 1.2                   # the room is needed above him: the floor stays in the picture
bpy.context.view_layer.update()


def render(name):
    if WIDE and name.rsplit("_", 1)[0] not in WIDE:
        return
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
    _clip = load_clip(guard_frames.CLIP)
    guard_frames.run(dict(arm=arm, sc=sc, capture=capture, apply_blend=apply_blend, pin_feet=pin_feet, ss=ss, world=world,
                          render=render, out_dir=out_dir, set_frame=set_frame, idle_first=i0, clip_fps=30.0),
                     _clip, RANK, test=len(args) > 2 and args[2] == 'test')
    sys.exit(0)

if len(args) > 1 and args[1] in ('death', 'rise'):
    # GRUNT's KO fall. Filmed facing screen left (as GRUNT), he falls backward toward screen right.
    sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
    import death_frames
    g = dict(arm=arm, sc=sc, cam=cam, capture=capture, apply_blend=apply_blend, pin_feet=pin_feet, ss=ss,
             out_dir=out_dir, HOME=HOME, ACT={"stance": IDLE}, set_frame=lambda act, f: set_frame(f, act))
    quick = len(args) > 2 and args[2] == 'test'
    if args[1] == 'rise':                       # getting back up for another round
        death_frames.run_rise(g, test=quick, **death_frames.STAND_UP, back=1.0, fall=death_frames.ZOMBIE_DEATH)
    else:
        death_frames.run(g, test=quick, **death_frames.ZOMBIE_DEATH, back=1.0)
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

def ground():
    """Feet on the floor: over the ground point, the lowest foot touching the floor."""
    pin_feet()
    arm.location.z += FLOOR - lowest_foot()
    bpy.context.view_layer.update()


def ahead_x(v):
    """How far v is in front of him along the screen (metres; he faces -Y, filmed nearly side-on)."""
    sx = cam.matrix_world.to_3x3() @ Vector((1.0, 0.0, 0.0))
    fwd = Vector((0.0, -1.0, 0.0))
    return v.dot(sx) * (1 if fwd.dot(sx) > 0 else -1)


GUN_MUZZLE = Vector((0.23, 0.0, 0.035))     # in the gun's own space: x along the barrel, z up


def make_gun(act, a, b, place):
    """A compact sci-fi pistol (dark metal, a glowing cyan strip) held in his right hand: modelled here, with the
    barrel along x and the grip down -z; placed in the hand where his arm is furthest forward, barrel along the
    hand toward the fingers and upright, then parented to the hand bone so it follows every frame."""
    metal = bpy.data.materials.new("GunMetal")
    metal.use_nodes = True
    bsdf = metal.node_tree.nodes['Principled BSDF']
    bsdf.inputs['Base Color'].default_value = (0.05, 0.055, 0.065, 1)
    bsdf.inputs['Metallic'].default_value = 0.85
    bsdf.inputs['Roughness'].default_value = 0.3
    glow = bpy.data.materials.new("GunGlow")
    glow.use_nodes = True
    gb = glow.node_tree.nodes['Principled BSDF']
    gb.inputs['Base Color'].default_value = (0.1, 0.8, 1.0, 1)
    gb.inputs['Emission Color'].default_value = (0.1, 0.85, 1.0, 1)
    gb.inputs['Emission Strength'].default_value = 6.0
    parts = []

    def box(name, size, at, mat, tilt=0.0):
        bpy.ops.mesh.primitive_cube_add(size=1.0, location=at)
        o = bpy.context.active_object
        o.name = name
        o.scale = size
        o.rotation_euler = (0.0, tilt, 0.0)
        o.data.materials.append(mat)
        parts.append(o)

    box("Slide", (0.21, 0.034, 0.045), (0.105, 0, 0.035), metal)
    box("Barrel", (0.05, 0.022, 0.022), (0.215, 0, 0.03), metal)
    box("Grip", (0.05, 0.03, 0.115), (0.02, 0, -0.04), metal, tilt=math.radians(-12))
    box("Guard", (0.06, 0.012, 0.012), (0.065, 0, -0.005), metal)
    box("Strip", (0.15, 0.036, 0.008), (0.11, 0, 0.05), glow)
    bpy.ops.object.select_all(action='DESELECT')
    for o in parts:
        o.select_set(True)
    bpy.context.view_layer.objects.active = parts[0]
    bpy.ops.object.join()
    gun = bpy.context.active_object
    gun.name = "Pistol"
    # Bake the parts' sizes and places into the mesh (the gun's own space, origin at the grip): placing the object
    # in his hand below sets its whole transform, which would otherwise reset them.
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)

    # Where the arm is furthest forward: barrel along the hand, toward the fingers, held upright.
    best = max(range(a, b + 1), key=lambda f: (place(f), ahead_x(world('RightHand') - HOME))[1])
    place(best)
    pb = arm.pose.bones['mixamorig:RightHand']
    wrist, fingers = arm.matrix_world @ pb.head, arm.matrix_world @ pb.tail
    x = (fingers - wrist).normalized()
    z = (Vector((0, 0, 1)) - x * x.z).normalized()
    y = z.cross(x)
    from mathutils import Matrix
    grip = wrist + x * 0.055 - z * 0.005          # the grip sits in the palm
    G = Matrix(((x.x, y.x, z.x, grip.x), (x.y, y.y, z.y, grip.y), (x.z, y.z, z.z, grip.z), (0, 0, 0, 1)))
    gun.parent = arm
    gun.parent_type = 'BONE'
    gun.parent_bone = 'mixamorig:RightHand'
    bpy.context.view_layer.update()
    gun.matrix_world = G
    bpy.context.view_layer.update()
    gun.hide_render = False
    return gun


def special_frames(idle_pose, idle_loc, spec=None, key="special", pfx="Special"):
    """Special_NN: eased in from the idle stance, the whole clip at spec["speed"] with any travel removed (the hips
    held over one spot, height kept), eased out. Finds the moment it fires and where the effect starts (metres from
    the ground point, x toward the way he faces, y up): the furthest-forward hand (projectile), or the floor in front
    of his lowest landing after the leap (slam). For a slam, also where the leap carries him: from when his hips start
    moving forward to the landing, and how far (the game moves him; the frames stay in place)."""
    spec = spec or SPECIAL
    act = ACT[key]
    a, b = rng(act)
    a, b = spec.get("clip", (a, b))
    set_frame(a, act); pin_feet(); loc, hips0 = arm.location.copy(), world('Hips')
    start_pose = capture()

    def place(f):
        """Clip frame f with the hips held over where they started (no travel), at the start's footing height."""
        set_frame(f, act)                       # (arm.location is reset to zero)
        d = hips0 - world('Hips')
        d.z = loc.z
        arm.location = d
        bpy.context.view_layer.update()

    rows = []
    for f in range(a, b + 1):
        place(f)
        hands = [(ahead_x(world(h) - HOME), world(h)) for h in ("LeftHand", "RightHand")]
        feet = [ahead_x(world(t) - HOME) for t in ("LeftToeBase", "RightToeBase")]
        rows.append({"f": f, "hips": world('Hips').z, "hand": max(hands, key=lambda t: t[0]),
                     "front": max([h[0] for h in hands] + feet), "fists": min(h[1].z for h in hands) - FLOOR,
                     "feet": min(feet), "feetZ": min(world(t).z for t in ("LeftToeBase", "RightToeBase")) - FLOOR,
                     "lead": max(zip(feet, (world(t).z - FLOOR for t in ("LeftToeBase", "RightToeBase"))))})
    gun = make_gun(act, a, b, place) if spec.get("gun") else None
    if spec["kind"] == "projectile":
        fire = max(rows, key=lambda r: r["hand"][0])
        muzzle = fire["hand"][1]
        if gun is not None:                     # the bolt leaves the gun's muzzle
            place(fire["f"])
            muzzle = gun.matrix_world @ GUN_MUZZLE
        origin = [round(ahead_x(muzzle - HOME), 3), round(muzzle.z - FLOOR, 3)]
    elif spec["kind"] == "dive":
        # The Psycho Crusher: a set frame; the hit is where his fists lead (reach, height).
        fire = next(r for r in rows if r["f"] == spec["hit"])
        origin = [round(fire["front"], 3), round(fire["hand"][1].z - FLOOR, 3)]
    elif spec["kind"] == "kick":
        # Both feet up high (off the floor, past knee height) and driven furthest forward: the double kick.
        if "hit" in spec:                    # a set frame, at the leading foot (CAPTAIN's single-foot drop kick)
            fire = next(r for r in rows if r["f"] == spec["hit"])
            origin = [round(fire["lead"][0], 3), round(fire["lead"][1], 3)]
        else:
            high = [r for r in rows if r["feetZ"] > 0.6] or rows
            fire = max(high, key=lambda r: r["feet"])
            origin = [round(fire["feet"], 3), round(fire["feetZ"], 3)]  # the feet at the hit (reach, height)
    elif spec["kind"] == "punch":
        # A punch: the fist furthest in front (or a set frame); the spark goes there.
        fire = next((r for r in rows if r["f"] == spec["hit"]), None) if "hit" in spec else None
        fire = fire or max(rows, key=lambda r: r["hand"][0])
        origin = [round(fire["hand"][0], 3), round(fire["hand"][1].z - FLOOR, 3)]
    else:
        # The slam: the first frame after the top of the leap where his fists reach the floor.
        apex = max(rows, key=lambda r: r["hips"])
        after = [r for r in rows if r["f"] > apex["f"]] or rows
        fire = next((r for r in after if r["fists"] < 0.3), min(after, key=lambda r: r["hips"]))
        origin = [round(max(0.4, fire["front"]), 3), 0.0]
    set_frame(b, act); end_pose = capture()

    n = 0
    if gun is not None:
        gun.hide_render = True                  # drawn once the clip starts, put away as he returns to his guard
    ease_in = spec.get("ease_in", ATTACK_EASE_IN)
    for i in range(ease_in):
        t = ss(i / ease_in)
        apply_blend(idle_pose, start_pose, t); arm.location = idle_loc.lerp(loc, t)
        bpy.context.view_layer.update(); render(f"{pfx}_{n:02d}"); n += 1
    if gun is not None:
        gun.hide_render = False
    step = CLIP_FPS * spec["speed"] / ATTACK_PLAY_FPS
    frames, f = [], float(a)
    while f < b:
        frames.append(f); f += step
    frames.append(float(b))
    hit = n + min(range(len(frames)), key=lambda i: abs(frames[i] - fire["f"]))
    hit_list = [hit]
    if spec.get("hits"):                     # several hits (the Psycho Crusher's, as he barrels through)
        hit_list = [n + min(range(len(frames)), key=lambda i, h=h: abs(frames[i] - h)) for h in spec["hits"]]
    travel = None
    ease_out = spec.get("ease_out", ATTACK_EASE_OUT)
    if spec["kind"] in ("slam", "kick", "dive", "punch"):
        # His path: how far forward the clip has carried his hips at every rendered frame (the frames are rendered
        # with it taken out; the game puts it back). 0 through the wind-up blend, the last value through the recovery.
        def forward(f):
            set_frame(f, act)
            return ahead_x(world('Hips') - HOME)
        f_start = forward(frames[0])
        path = [0.0] * n + [round(max(0.0, forward(f) - f_start), 4) for f in frames]
        if spec.get("hold_forward"):
            for i in range(1, len(path)):
                path[i] = max(path[i], path[i - 1])
        path += [path[-1]] * ease_out
        lift = next((i for i, v in enumerate(path) if v > 0.05), n)
        travel = {"travelCurve": path, "travelFrames": [lift, hit], "travel": round(path[-1], 3)}
    for f in frames:
        place(f); render(f"{pfx}_{n:02d}"); n += 1
    end_loc = arm.location.copy()
    if gun is not None:
        gun.hide_render = True
    for i in range(1, ease_out + 1):
        t = ss(i / ease_out)
        apply_blend(end_pose, idle_pose, t); arm.location = end_loc.lerp(idle_loc, t)
        bpy.context.view_layer.update(); render(f"{pfx}_{n:02d}"); n += 1
    if gun is not None:
        gun.hide_render = True
    print(f"special: fires at frame {hit} (clip frame {fire['f']}), effect from {origin} m")
    out = {"frames": n, "hits": hit_list, "fps": ATTACK_PLAY_FPS, "effect": "kick" if spec["kind"] in ("dive", "punch") else spec["kind"], "origin": origin,
           "telegraph": travel["travelFrames"][0] if travel else hit}
    if travel:
        out.update(travel)
        print(f"special: leaps {travel['travel']} m forward, lifting off at frame {travel['travelFrames'][0]}, "
              f"{path[hit]:.2f} m by the slam")
    return out


def attack_frames():
    """Jab / Elbow / Kick: eased in from the idle stance, the move sampled for ATTACK_PLAY_FPS at its speed, eased
    out; one footing for the whole move (from its first frame) so a lunge reaches forward in the sprite.
    Hurricane: idle -> crouch dip -> take-off into the spin -> the spin, travel removed at its average speed ->
    landing crouch -> idle. Hits where the kicking foot swings furthest in front of him."""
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
        step = CLIP_FPS * speed / ATTACK_PLAY_FPS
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

    # --- his own special (when its clip is there) ---
    if HURRICANE is None:
        if SPECIAL is not None:
            info["Special"] = special_frames(idle_pose, idle_loc)
        with open(os.path.join(out_dir, "attacks.json"), "w") as fh:
            json.dump(info, fh, indent=2)
        print("attacks:", info)
        return
    key, prefix, a, b, speed = HURRICANE
    act = ACT[key]
    c0, c1 = rng(ACT["crouch"])
    set_frame(c0 + (c1 - c0) * 0.35, ACT["crouch"]); crouch_pose = capture()
    apply_blend(idle_pose, crouch_pose, 1.0); ground(); dip_loc = arm.location.copy(); dip_pose = capture()
    set_frame(a, act); pin_feet(); spin_start, base = capture(), arm.location.copy()
    hips_a = world('Hips')
    set_frame(b, act); hips_b = world('Hips')
    per_frame = (hips_b - hips_a) / (b - a); per_frame.z = 0.0
    travel = abs(ahead_x(hips_b - hips_a))
    set_frame(b, act); arm.location = base - per_frame * (b - a); bpy.context.view_layer.update()
    spin_end, end_loc = capture(), arm.location.copy()
    n = 0

    def blend(pa, la, pb_, lb, count, name):
        nonlocal n
        for i in range(count):
            t = ss(i / count)
            apply_blend(pa, pb_, t); arm.location = la.lerp(lb, t); bpy.context.view_layer.update()
            render(f"{name}_{n:02d}"); n += 1

    blend(idle_pose, idle_loc, dip_pose, dip_loc, 8, prefix)          # crouch down (the wind-up)
    for i in range(4):                                                  # hold the crouch a beat
        apply_blend(dip_pose, dip_pose, 0); arm.location = dip_loc; bpy.context.view_layer.update()
        render(f"{prefix}_{n:02d}"); n += 1
    blend(dip_pose, dip_loc, spin_start, base, 5, prefix)              # spring up into the spin
    spin_first = n
    step = CLIP_FPS * speed / ATTACK_PLAY_FPS
    frames, f = [], float(a)
    while f < b:
        frames.append(f); f += step
    frames.append(float(b))
    reach = []
    for f in frames:
        set_frame(f, act); arm.location = base - per_frame * (f - a); bpy.context.view_layer.update()
        hips = world('Hips')
        reach.append(max(ahead_x(world(t) - hips) for t in ("LeftToeBase", "RightToeBase")))
        render(f"{prefix}_{n:02d}"); n += 1
    spin_last = n - 1
    blend(spin_end, end_loc, dip_pose, dip_loc, 5, prefix)             # land in a crouch
    blend(dip_pose, dip_loc, idle_pose, idle_loc, 8, prefix)           # and stand
    # Hits: the kicking foot at its furthest in front (local maxima past 0.7 m), at least 8 frames apart.
    peaks = []
    for i in range(1, len(reach) - 1):
        if reach[i] >= reach[i - 1] and reach[i] > reach[i + 1] and reach[i] > 0.7:
            if not peaks or i - peaks[-1] >= 8:
                peaks.append(i)
    info[prefix] = {"frames": n, "hits": [spin_first + i for i in peaks], "fps": ATTACK_PLAY_FPS,
                    "spin": [spin_first, spin_last], "travel": round(travel, 3)}
    with open(os.path.join(out_dir, "attacks.json"), "w") as fh:
        json.dump(info, fh, indent=2)
    print("attacks:", info)



def guard_frames(idle_pose, idle_loc):
    """Guard_NN: eased from the idle stance into his boxing guard (Mixamo block clip), the clip, eased out. "hold": the
    frame the guard is up highest; the game waits there while he is guarding."""
    act = ACT["guard"]
    a, b = rng(act)
    set_frame(a, act); pin_feet(); loc = arm.location.copy(); start_pose = capture()
    set_frame(b, act); end_pose = capture()
    n = 0
    for i in range(ATTACK_EASE_IN):
        t = ss(i / ATTACK_EASE_IN)
        apply_blend(idle_pose, start_pose, t); arm.location = idle_loc.lerp(loc, t)
        bpy.context.view_layer.update(); render(f"Guard_{n:02d}"); n += 1
    step = CLIP_FPS / ATTACK_PLAY_FPS
    frames, f = [], float(a)
    while f < b:
        frames.append(f); f += step
    frames.append(float(b))
    first, best, hold = n, -1e9, n
    for f in frames:
        set_frame(f, act); arm.location = loc; bpy.context.view_layer.update()
        h = world('LeftHand').z + world('RightHand').z
        if h > best:
            best, hold = h, n
        render(f"Guard_{n:02d}"); n += 1
    for i in range(1, ATTACK_EASE_OUT + 1):
        t = ss(i / ATTACK_EASE_OUT)
        apply_blend(end_pose, idle_pose, t); arm.location = loc.lerp(idle_loc, t)
        bpy.context.view_layer.update(); render(f"Guard_{n:02d}"); n += 1
    print(f"guard: {n} frames, hold {hold}")
    return {"frames": n, "fps": ATTACK_PLAY_FPS, "hold": hold}


if extras_mode:
    _only = args[2].split(",") if len(args) > 2 else None
    # The Mixamo clips start in their own stance, turned another way than his idle: turn each to face as the idle does.
    _base = hips_heading(IDLE) + IDLE_YAW
    for _k in ("uppercut", "heavy", "guard"):
        _d = _base - hips_heading(ACT[_k])
        YAWS[id(ACT[_k])] = math.atan2(math.sin(_d), math.cos(_d))
        print(f"{_k}: turned {math.degrees(YAWS[id(ACT[_k])]):.1f} degrees to face like the idle")
    set_frame(i0); pin_feet(); _ip, _il = capture(), arm.location.copy()
    _path = os.path.join(out_dir, "attacks.json")
    _info = json.load(open(_path)) if os.path.exists(_path) else {}
    for _p, _v in EXTRA_LIST:
        if _only and _v not in _only:
            continue
        set_frame(i0); pin_feet()
        _info[_p] = special_frames(_ip, _il, SPECIALS[RANK + ":" + _v], _v, _p)
        print(_p, _info[_p]["frames"], "frames, hits", _info[_p]["hits"], "origin", _info[_p].get("origin"))
    set_frame(i0); pin_feet()
    if not _only or "guard" in _only:
        _info["Guard"] = guard_frames(_ip, _il)
    with open(_path, "w") as fh:
        json.dump(_info, fh, indent=2)
    print("extras done")
    sys.exit(0)

if len(args) > 1 and args[1] == 'specialtest' and SPECIAL is not None:
    sc.render.resolution_x = sc.render.resolution_y = 700
    sc.eevee.taa_render_samples = 16
    set_frame(i0); pin_feet(); _ip, _il = capture(), arm.location.copy()
    _real_render = render
    _count = [0]

    def render(name):                                # every 6th frame of the special
        if _count[0] % 6 == 0:
            _real_render("st_" + name)
        _count[0] += 1
    print("specialtest:", special_frames(_ip, _il))
    sys.exit(0)

if len(args) > 1 and args[1] == 'portrait':
    # Portrait (campaign card and VS screen, like GRUNT's): his fighting stance from three-quarters front, facing
    # screen left, large; make_enemy_frames.py crops it.
    set_frame(i0); pin_feet()
    a = math.radians(40)
    cam.data.ortho_scale = 2.2
    cam.location = Vector((HOME.x, HOME.y, 0.95)) + Vector((math.sin(a) * 6, -math.cos(a) * 6, 0.35))
    cam.rotation_euler = (math.radians(86.5), 0, a)
    sc.render.resolution_x = sc.render.resolution_y = 1400
    render("Portrait")
    sys.exit(0)

if only_attacks or WIDE:
    attack_frames()
    sys.exit(0)

if attack_test:
    # Each attack: its frame range, then per frame how far forward the hands and feet reach from the ground point
    # (metres, toward the way he faces) and their height, to find the hit frames; and ~10 sample renders.
    fwd = Vector((0.0, -1.0, 0.0))                     # the rig faces -Y
    report = {}
    only = [k for k in os.environ.get("ATTACKS_ONLY", "").split(",") if k]
    for key in ATTACK_CLIPS:
        if only and key not in only:
            continue
        act = ACT[key]; a0, a1 = rng(act)
        set_frame(a0, act); pin_feet(); loc = arm.location.copy()
        rows = []
        for f in range(a0, a1 + 1):
            set_frame(f, act); arm.location = loc; bpy.context.view_layer.update()
            row = {"f": f}
            row["lowestFoot"] = round(lowest_foot() - FLOOR, 2)
            for part in ("Hips", "LeftHand", "RightHand", "LeftToeBase", "RightToeBase"):
                p = world(part) - HOME
                row[part] = [round(p.dot(fwd), 2), round(p.z, 2)]
            rows.append(row)
        report[key] = {"range": [a0, a1], "fps": CLIP_FPS, "frames": rows}
        for i in range(10):
            f = round(a0 + (a1 - a0) * i / 9)
            set_frame(f, act); arm.location = loc; bpy.context.view_layer.update()
            render(f"at_{key}_{i}_f{f:03d}")
    with open(os.path.join(out_dir, "attacks_probe.json"), "w") as fh:
        json.dump(report, fh, indent=1)
    sys.exit(0)

if only_moves:
    move_frames()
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
move_frames()
attack_frames()
