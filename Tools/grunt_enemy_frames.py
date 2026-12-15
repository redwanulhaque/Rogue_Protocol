# Renders the campaign's GRUNT enemy (stage 1) from the side for the arena: the same camera, lighting
# and render settings as the fighters (Tools/fighter3_arena_frames.py), so he matches them in size and look.
#   Model:  Assets/Art/Campaign/Stages/Stage_1_GRUNT/cyborgcharacter.fbx  the unrigged textured cyborg: its material
#                                                                          (embedded PBR textures) goes on the rig
#           Assets/Art/Campaign/Stages/Stage_1_GRUNT/Ninja Idle.fbx       Mixamo rig of the same mesh, with the idle
# Frames:  Idle_NNN, every frame of Ninja Idle, the last few eased back to the first so it loops; feet held in place.
#          His moves reuse SENTRY's Mixamo clips (SourceArt/Fighter1), played on his own rig (same Mixamo skeleton;
#          the hips' travel is scaled to his height), rendered like SENTRY's (Tools/fighter1_arena_frames.py):
#   Run_NN         "Running 1", travel removed (the game moves him)        48 fps (SUB = 2)
#   CrouchWalk_NN  "Crouched Walking", travel removed
#   Crouch_NN      "Crouched To Standing" backward: standing -> crouched
#   Jump_NN        the airborne part of "Jumping", its height removed (the game's physics lifts him)
#   moves.json     runSpeed / crouchWalkSpeed (metres per second, from the clips' travel), subframes
#          His attacks are his own Mixamo clips (in the stage folder, exported on his rig), see ATTACKS:
#   Jab_NN, Elbow_NN, Kick_NN   eased in from the idle stance, trimmed and sped up, eased back out
#   Hurricane_NN   his special: crouch, take off into the spin, the spin (travel removed: the game carries him
#                  forward), land in a crouch and stand
#   attacks.json   per attack: frame count, hit frames, playback fps; the hurricane's spin span and travel
# Run with Blender:
#   blender -b --factory-startup -P Tools/grunt_enemy_frames.py -- <out_dir> [test | movetest | moves | attacks | attacktest]
# (no option: idle, moves and attacks; "moves" / "attacks": only those)
# then:  python Tools/make_grunt_enemy_frames.py <out_dir>
# His KO fall ("Zombie Death", in the stage folder: hit, stagger back, fall on his back), into its OWN raw folder
# (a wider camera, see Tools/death_frames.py):
#   blender -b --factory-startup -P Tools/grunt_enemy_frames.py -- <death_raw_dir> death [test]
#   python Tools/make_death_frames.py <death_raw_dir> grunt
import bpy, sys, math, os, json
from mathutils import Vector
from bpy_extras.object_utils import world_to_camera_view

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
STAGE_DIR = os.path.join(ROOT, "Assets", "Art", "Campaign", "Stages", "Stage_1_GRUNT")
TEXTURED = os.path.join(STAGE_DIR, "cyborgcharacter.fbx")
RIGGED = os.path.join(STAGE_DIR, "Ninja Idle.fbx")
SENTRY = os.path.join(ROOT, "SourceArt", "Fighter1")
MOVE_CLIPS = {"run": "Running 1.fbx", "crouchwalk": "Crouched Walking.fbx", "crouch": "Crouched To Standing.fbx",
              "jump": "Jumping.fbx"}
MOVE_FPS = 24.0     # the Mixamo clips' rate
SUB = 2             # in-between frames for the moves: rendered at 48 fps, like SENTRY's

args = sys.argv[sys.argv.index('--') + 1:]
out_dir = args[0]
test = len(args) > 1 and args[1] == 'test'
move_test = len(args) > 1 and args[1] == 'movetest'
only_moves = len(args) > 1 and args[1] == 'moves'
only_attacks = len(args) > 1 and args[1] == 'attacks'
attack_test = len(args) > 1 and args[1] == 'attacktest'     # sample frames of his own attack clips + their reach
death = len(args) > 1 and args[1] == 'death'
ATTACK_CLIPS = {"jabcross": "Jab Cross.fbx", "elbow": "Elbow Punch.fbx", "kick": "Mma Kick.fbx",
                "hurricane": "Hurricane Kick.fbx"}   # in STAGE_DIR (hurricane: his special)
# (clip, prefix, first frame, last frame, hit frames, speed x the clip's). Trimmed where he is back in his guard.
ATTACKS = [("jabcross", "Jab", 1, 37, (15, 22), 1.6), ("elbow", "Elbow", 1, 45, (23,), 1.5),
           ("kick", "Kick", 1, 48, (30,), 1.5)]
HURRICANE = ("hurricane", "Hurricane", 1, 40, 1.3)     # the spin: about three turns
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


# The textured model's material, for the rigged mesh (same mesh, same UVs).
_tex = import_fbx(TEXTURED)
MATERIALS = [s.material for o in _tex if o.type == 'MESH' for s in o.material_slots]
for o in _tex:
    bpy.data.objects.remove(o)

rig_objs = import_fbx(RIGGED)
arm = [o for o in rig_objs if o.type == 'ARMATURE'][0]
for m in (o for o in rig_objs if o.type == 'MESH'):
    m.data.materials.clear()
    for mat in MATERIALS:
        m.data.materials.append(mat)
arm.scale = (1, 1, 1)                      # Mixamo export is at 1/100 scale
IDLE = arm.animation_data.action
CLIP_FPS = sc.render.fps / sc.render.fps_base
print(f"clip {IDLE.name} frames {tuple(IDLE.frame_range)} at {CLIP_FPS} fps")
GRUNT_HIPS = arm.data.bones['mixamorig:Hips'].head_local.length


def fcurves(action):
    if hasattr(action, "layers") and len(action.layers):          # Blender 4.4+: layered actions
        return [fc for st in action.layers[0].strips for bag in st.channelbags for fc in bag.fcurves]
    return list(action.fcurves)


def load_move(name):
    """One of SENTRY's clips as an action for GRUNT's rig: the bone rotations carry over as they are (same Mixamo
    skeleton); the hips' movement is scaled from SENTRY's height to his."""
    objs = import_fbx(os.path.join(SENTRY, name))
    src = [o for o in objs if o.type == 'ARMATURE'][0]
    act = src.animation_data.action
    act.use_fake_user = True
    k = GRUNT_HIPS / src.data.bones['mixamorig:Hips'].head_local.length
    for fc in fcurves(act):
        if fc.data_path == 'pose.bones["mixamorig:Hips"].location':
            for kp in fc.keyframe_points:
                kp.co.y *= k; kp.handle_left.y *= k; kp.handle_right.y *= k
    for o in objs:
        bpy.data.objects.remove(o)
    return act


ACT = {key: load_move(clip) for key, clip in MOVE_CLIPS.items()} if not (test or attack_test or only_attacks or death) else {}
if only_attacks:
    ACT["crouch"] = load_move(MOVE_CLIPS["crouch"])


def load_own(name):
    """One of his own Mixamo clips (exported on his rig) from the stage folder."""
    objs = import_fbx(os.path.join(STAGE_DIR, name))
    act = [o for o in objs if o.type == 'ARMATURE'][0].animation_data.action
    act.use_fake_user = True
    for o in objs:
        bpy.data.objects.remove(o)
    return act


if attack_test or not (test or move_test or only_moves or death):
    ACT.update({key: load_own(clip) for key, clip in ATTACK_CLIPS.items()})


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
                     _clip, "GRUNT", test=len(args) > 2 and args[2] == 'test')
    sys.exit(0)

if death:
    # Filmed facing screen left (see above), he falls backward toward screen right.
    sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
    import death_frames
    g = dict(arm=arm, sc=sc, cam=cam, capture=capture, apply_blend=apply_blend, pin_feet=pin_feet, ss=ss,
             out_dir=out_dir, HOME=HOME, ACT={"stance": IDLE}, set_frame=lambda act, f: set_frame(f, act))
    death_frames.run(g, test=len(args) > 2 and args[2] == 'test', **death_frames.ZOMBIE_DEATH, back=1.0)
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

    # --- the hurricane kick ---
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


if only_attacks:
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
