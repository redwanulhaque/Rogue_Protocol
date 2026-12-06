# Renders LANKYLEGS from the side (facing right) for the training arena, from the Mixamo clips in SourceArt/Fighter2.
# Based on Tools/fighter1_arena_frames.py (SENTRY); the differences:
#   - The body is his robot model, rigged with the kick clips' skeleton by Tools/rig_fighter2.py
#     (SourceArt/Fighter2/lankylegs_rigged.blend), in its own materials. Its legs are long already (LEG_STRETCH = 1).
#   - His own clips are the kicks (30 fps): kick 1 / 2 / 3 (the J chain), up kick (W + J), forward kick (A / D + J),
#     down kick (S + J). Each one's hit frame is found automatically: where the kicking foot reaches furthest
#     forward (highest, for the up kick). Their reach and contact height are measured there and written out.
#   - Movement (stance, run, crouch-walk, crouch, jump, block) is borrowed from SENTRY's clips in SourceArt/Fighter1
#     until LANKYLEGS has his own (put them in SourceArt/Fighter2 and point MOVES at them). Mixamo clips share one
#     skeleton, so they play on this body.
#   - Piston_NN: the Piston Strike pose (key L), from kick 3's side kick: chamber, lock out, hold while the piston
#     fires, recover. Its sole position and timing are written out for the PistonStrike component.
# Frames are written to <out_dir> with pivot.json and attacks.json; then:
#   python Tools/make_fighter2_arena_frames.py <out_dir>
# Run with Blender:
#   blender -b --factory-startup -P Tools/fighter2_arena_frames.py -- <out_dir> [test]
# (with ATTACKS_ONLY=ForwardKick set, only that attack is re-rendered into an existing <out_dir>)
import bpy, sys, math, os, json
from mathutils import Vector
from bpy_extras.object_utils import world_to_camera_view

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OWN = os.path.join(ROOT, "SourceArt", "Fighter2")       # his kicks (and the body they carry)
BORROWED = os.path.join(ROOT, "SourceArt", "Fighter1")  # SENTRY's movement clips, until he has his own
BODY = os.path.join(OWN, "lankylegs_rigged.blend")
# Movement clips: key -> (folder, file, clip fps).
MOVES = {"stance": (BORROWED, "Ready Idle.fbx", 24), "run": (BORROWED, "Running 1.fbx", 24),
         "crouchwalk": (BORROWED, "Crouched Walking.fbx", 24), "crouch": (BORROWED, "Crouched To Standing.fbx", 24),
         "jump": (BORROWED, "Jumping.fbx", 24), "block": (BORROWED, "Body Block.fbx", 24)}
# Attacks: (frame prefix, file, how the hit frame is found, clip frames kept before / after the hit, speed x the
# clip's own, whether its travel is removed). "forward": the frame the kicking foot is furthest forward; "up": highest;
# ":Left" / ":Right" only looks at that foot (e.g. the forward kick is a taekwondo double kick: the left leg's first
# kick sets up the right leg's, and only the second one hits).
ATTACKS = [("Kick1", "kick 1.fbx", "forward", 12, 16, 2.0, False),
           ("Kick2", "kick 2.fbx", "forward", 12, 18, 2.0, False),
           ("Kick3", "kick 3.fbx", "forward", 13, 18, 1.8, False),
           ("UpKick", "up kick.fbx", "up", 12, 16, 1.8, False),
           ("ForwardKick", "forward kick.fbx", "forward:Right", 26, 18, 2.0, True),
           ("DownKick", "down kick.fbx", "forward", 14, 22, 1.8, False)]
PISTON_FROM = "Kick3"           # the special's pose: this kick's side kick, held at full extension
PISTON_HOLD = 0.24              # seconds the leg stays locked out (the piston strokes out, holds, retracts)
PISTON_POSE_HOLD = 12           # Piston frame held (knee chambered) while the special charges: PistonStrike.poseHoldFrame
CLIP_FPS = 30
ATTACK_PLAY_FPS = 60
RECOVERY_SPEED = 0.9
ATTACK_EASE_IN = 2
ATTACK_EASE_OUT = 5
BLOCK_GUARD, BLOCK_COVER, BLOCK_ABSORB = 27, 33, 40      # Body Block (as for SENTRY)
SUB = 2
LEG_STRETCH = 1.0               # thighs and shins, along their length (1: the model's own legs are long enough)
UNITS_PER_METRE = 2.4           # arena units per metre (SENTRY: 2.2); he is about 2 m tall with the stretch

args = sys.argv[sys.argv.index('--') + 1:]
out_dir = args[0]
test = len(args) > 1 and args[1] == 'test'
os.makedirs(out_dir, exist_ok=True)

bpy.ops.wm.open_mainfile(filepath=BODY)     # the rigged robot (Tools/rig_fighter2.py), its own materials
sc = bpy.context.scene


def import_fbx(path):
    before = set(bpy.data.objects)
    bpy.ops.import_scene.fbx(filepath=path)
    return [o for o in bpy.data.objects if o not in before]


def load_action(path, keep=False):
    objs = import_fbx(path)
    act = [o for o in objs if o.type == 'ARMATURE'][0].animation_data.action
    act.use_fake_user = True
    if not keep:
        for o in objs:
            bpy.data.objects.remove(o)
    return objs, act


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


arm = bpy.data.objects["LankyLegsRig"]
arm.animation_data_create()
OUR_HIPS = hips_rest_height(arm)


def load_borrowed(path):
    """A clip with its hip travel rescaled to this body (the clip's own body may use other units and have other
    proportions); rotations carry over as they are."""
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


ACT = {}
for key, (folder, name, _fps) in MOVES.items():
    ACT[key] = load_borrowed(os.path.join(folder, name)) if folder != OWN else load_action(os.path.join(folder, name))[1]
for prefix, name, *_ in ATTACKS:
    ACT[prefix] = load_borrowed(os.path.join(OWN, name))


def B(n):
    return arm.pose.bones['mixamorig:' + n]


# Long legs: thighs and shins scaled along their length. The shins and feet don't inherit the thigh's scale (they
# would be squashed sideways), but still sit at the end of the longer bone above them.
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
    whole = int(math.floor(frame))
    sc.frame_set(whole, subframe=frame - whole)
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


def feet_mid():
    return (world('LeftFoot', True) + world('RightFoot', True)) / 2


def lowest_foot():
    return min(world('LeftToeBase').z, world('RightToeBase').z, world('LeftFoot').z, world('RightFoot').z,
               world('LeftToe_End').z, world('RightToe_End').z)


def ss(t):
    t = min(1.0, max(0.0, t)); return t * t * (3 - 2 * t)


def rng(action):
    a0, a1 = (int(v) for v in action.frame_range)
    return a0, a1


set_frame(ACT["stance"], rng(ACT["stance"])[0])
HOME = feet_mid(); HOME.z = 0.0
FLOOR = 0.0


def ground():
    """Stands the pose on the floor: the stretched legs would otherwise push the feet through it."""
    arm.location.z += FLOOR - lowest_foot()
    bpy.context.view_layer.update()


def pin_feet():
    d = HOME - feet_mid(); d.z = 0.0
    arm.location = d
    bpy.context.view_layer.update()
    ground()


def pin_hips(hips0, keep_height=True):
    d = hips0 - world('Hips')
    if keep_height:
        d.z = 0.0
    arm.location += d
    bpy.context.view_layer.update()


ground()
HIPS_STAND = world('Hips')

# --- render setup: side view (as SENTRY's), a little wider and taller for the long legs ---
try:
    sc.render.engine = 'BLENDER_EEVEE'
except TypeError:
    sc.render.engine = 'BLENDER_EEVEE_NEXT'
sc.render.film_transparent = True
sc.render.resolution_x = sc.render.resolution_y = 700 if test else 1600
sc.render.filter_size = 0.75
sc.eevee.taa_render_samples = 16 if test else 48
sc.view_settings.view_transform = 'Standard'
w = bpy.data.worlds.new("w"); sc.world = w
try:
    w.use_nodes = True
except Exception:
    pass
# He is polished metal: mostly he reflects his surroundings, so they are lit (a dark world made him near-black).
bg = w.node_tree.nodes['Background']; bg.inputs[0].default_value = (0.32, 0.35, 0.42, 1); bg.inputs[1].default_value = 1.0


def light(e, c, r):
    l = bpy.data.objects.new("L", bpy.data.lights.new("L", 'SUN')); l.data.energy = e; l.data.color = c
    l.rotation_euler = [math.radians(a) for a in r]; sc.collection.objects.link(l)


light(3.2, (0.95, 0.95, 1.0), (55, 0, -75)); light(2.2, (0.2, 0.8, 1.0), (75, 0, 120)); light(1.2, (1.0, 0.25, 0.75), (70, 0, -160))
cam = bpy.data.objects.new("C", bpy.data.cameras.new("C")); sc.collection.objects.link(cam); sc.camera = cam
cam.data.type = 'ORTHO'; cam.data.ortho_scale = 3.4
a = math.radians(-78)
look = Vector((HOME.x, HOME.y, 1.35))
cam.location = look + Vector((math.sin(a) * 6, -math.cos(a) * 6, 0.25))
cam.rotation_euler = (math.radians(87.6), 0, a)
bpy.context.view_layer.update()
SCREEN_X = cam.matrix_world.to_3x3() @ Vector((1.0, 0.0, 0.0))     # world direction of "screen right" (his front)


def arena(p):
    """World point -> arena units from the feet point (the sprite pivot), x forward, y up."""
    pp, ph = world_to_camera_view(sc, cam, p), world_to_camera_view(sc, cam, HOME)
    k = cam.data.ortho_scale * UNITS_PER_METRE
    return (pp.x - ph.x) * k, (pp.y - ph.y) * k


def render(name):
    sc.render.filepath = os.path.join(out_dir, name + ".png")
    bpy.ops.render.render(write_still=True)


def foot_points(side):
    return [world(side + 'Foot'), world(side + 'ToeBase'), world(side + 'Toe_End')]


def kicking_foot(prefix, how):
    """The hit frame (clip frame) and the kicking foot of an attack: where a foot gets furthest forward of the hips
    (or highest, for "up")."""
    act = ACT[prefix]
    how, _, only = how.partition(":")
    best = (-1e9, None, None)
    f0, f1 = rng(act)
    for f in range(f0, f1 + 1):
        set_frame(act, f)
        hips = world('Hips')
        for side in ((only,) if only else ("Left", "Right")):
            for p in foot_points(side):
                score = (p - hips).dot(SCREEN_X) if how == "forward" else p.z - hips.z
                if score > best[0]:
                    best = (score, f, side)
    return best[1], best[2]


def travel_speed(key):
    act, fps = ACT[key], MOVES[key][2]
    a0, a1 = rng(act)
    set_frame(act, a0); p0 = world('Hips')
    set_frame(act, a1); p1 = world('Hips')
    d = p1 - p0; d.z = 0.0
    return abs(d.dot(SCREEN_X)) / ((a1 - a0) / fps) * LEG_STRETCH      # longer legs, longer stride


# Airborne span of the jump.
j0, j1 = rng(ACT["jump"])
set_frame(ACT["jump"], j0); ground(); jump_floor = arm.location.z
air = []
for f in range(j0, j1 + 1):
    set_frame(ACT["jump"], f); arm.location.z = jump_floor; bpy.context.view_layer.update()
    if lowest_foot() > FLOOR + 0.06:
        air.append(f)
JUMP_AIR = (air[0], air[-1]) if air else (j0, j1)

p = world_to_camera_view(sc, cam, HOME)
res = sc.render.resolution_x
with open(os.path.join(out_dir, "pivot.json"), "w") as fh:
    json.dump({"x": p.x * res, "y": (1 - p.y) * res, "pxPerMetre": res / cam.data.ortho_scale,
               "unitsPerMetre": UNITS_PER_METRE,
               "runSpeed": round(travel_speed("run"), 3), "crouchWalkSpeed": round(travel_speed("crouchwalk"), 3),
               "jumpAirFrames": list(JUMP_AIR), "subframes": SUB}, fh)

HITS = {prefix: kicking_foot(prefix, how) for prefix, _, how, *_ in ATTACKS}
print("hit frames:", HITS)

if len(args) > 1 and args[1] == 'death':      # the campaign KO fall (Tools/death_frames.py), into its own raw folder
    sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
    import death_frames
    death_frames.run(globals(), test=len(args) > 2 and args[2] == 'test')
    sys.exit(0)

if test:
    set_frame(ACT["stance"], 1); pin_feet(); render("test_stance")
    for prefix, *_ in ATTACKS:
        f, side = HITS[prefix]
        set_frame(ACT[prefix], f); pin_feet(); render(f"test_{prefix}_hit{f}")
    for key, f in (("run", 6), ("crouch", 1), ("block", BLOCK_COVER)):
        set_frame(ACT[key], f); pin_feet(); render(f"test_{key}{f}")
    sys.exit(0)


def steps(a, b):
    n = abs(b - a) * SUB
    return [a + (b - a) * i / n for i in range(n)]


def cycle(key, prefix):
    """A locomotion cycle with its travel removed at the clip's average speed (see fighter1_arena_frames.py)."""
    act = ACT[key]; r0, r1 = rng(act)
    set_frame(act, r0); start = world('Hips'); pin_feet(); base = arm.location.copy()
    set_frame(act, r1); end = world('Hips')
    per_frame = (end - start) / (r1 - r0); per_frame.z = 0.0
    for n, f in enumerate(steps(r0, r1)):
        set_frame(act, f)
        arm.location = base - per_frame * (f - r0)
        bpy.context.view_layer.update()
        ground()
        render(f"{prefix}_{n:02d}")


def stance_frames():
    BLEND = 6
    i0, i1 = rng(ACT["stance"])
    set_frame(ACT["stance"], i0); idle_start = capture()
    n = 0
    for f in range(i0, i1 + 1 - BLEND):
        set_frame(ACT["stance"], f); pin_feet(); render(f"Idle_{n:03d}"); n += 1
    set_frame(ACT["stance"], i1 - BLEND); idle_end = capture()
    for i in range(1, BLEND):
        apply_blend(idle_end, idle_start, ss(i / BLEND)); pin_feet(); render(f"Idle_{n:03d}"); n += 1


def block_frames():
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


def strike_point(side):
    """The kicking foot's furthest-forward point, in arena units from the pivot."""
    pts = [arena(p) for p in foot_points(side)]
    return max(pts, key=lambda v: v[0])


def attack_frames():
    """Each kick eased in from the stance and back out, sampled for ATTACK_PLAY_FPS. One footing for the whole clip
    (so the body doesn't slide when the leg reaches forward), except clips that travel: their hips are held over one
    spot. Every frame is stood on the floor. Records each kick's frame count, hit frame, and the kicking foot's reach
    and height at the hit; plus the piston pose from PISTON_FROM."""
    i0 = rng(ACT["stance"])[0]
    set_frame(ACT["stance"], i0); pin_feet(); idle_pose, idle_loc = capture(), arm.location.copy()
    info = {}
    for prefix, _name, how, pre, post, speed, travels in ATTACKS:
        if ONLY and prefix not in ONLY:
            continue
        act = ACT[prefix]
        hit, side = HITS[prefix]
        f0, f1 = rng(act)
        a, b = max(f0, hit - pre), min(f1, hit + post)
        set_frame(act, a); pin_feet(); start_pose, loc, hips0 = capture(), arm.location.copy(), world('Hips')

        def place(f):
            set_frame(act, f)
            arm.location = loc.copy()
            bpy.context.view_layer.update()
            if travels:
                pin_hips(hips0)
            ground()

        place(b); end_pose, end_loc = capture(), arm.location.copy()
        step = CLIP_FPS * speed / ATTACK_PLAY_FPS
        frames, f = [], float(a)
        while f < b:
            frames.append(f)
            f += step if f < hit else step * RECOVERY_SPEED
        frames.append(float(b))
        hit_i = min(range(len(frames)), key=lambda i: abs(frames[i] - hit))

        def sequence(piston=False):
            seq = [("blend_in", i) for i in range(ATTACK_EASE_IN)]
            for i, f in enumerate(frames):
                seq.append(("clip", f))
                if piston and i == hit_i:
                    seq += [("clip", f)] * int(round(PISTON_HOLD * ATTACK_PLAY_FPS))
            seq += [("blend_out", i) for i in range(1, ATTACK_EASE_OUT + 1)]
            return seq

        for out_prefix, piston in ((prefix, False),) + (((("Piston", True),) if prefix == PISTON_FROM else ())):
            n, reach, piston_foot, joints = 0, None, None, None
            for kind, v in sequence(piston):
                if kind == "blend_in":
                    t = ss(v / ATTACK_EASE_IN)
                    apply_blend(idle_pose, start_pose, t); arm.location = idle_loc.lerp(loc, t)
                    bpy.context.view_layer.update(); ground()
                elif kind == "clip":
                    place(v)
                else:
                    t = ss(v / ATTACK_EASE_OUT)
                    apply_blend(end_pose, idle_pose, t); arm.location = end_loc.lerp(idle_loc, t)
                    bpy.context.view_layer.update(); ground()
                if n == ATTACK_EASE_IN + hit_i:
                    reach = strike_point(side)
                    if piston:
                        ankle, toe = arena(world(side + 'Foot')), arena(world(side + 'ToeBase'))
                        piston_foot = [round(max(ankle[0], toe[0]) + 0.08, 3), round((ankle[1] + toe[1]) / 2, 3)]
                if piston and n == PISTON_POSE_HOLD:
                    # Where the charge effects go: the raised leg's joints and the standing foot in the held pose.
                    other = "Right" if side == "Left" else "Left"
                    standing = arena(world(other + 'Foot'))
                    joints = {"pistonHip": arena(world(side + 'UpLeg')), "pistonKnee": arena(world(side + 'Leg')),
                              "pistonAnkle": arena(world(side + 'Foot')), "pistonStandingFoot": (standing[0], 0.2)}
                    joints = {k: [round(v[0], 3), round(v[1], 3)] for k, v in joints.items()}
                render(f"{out_prefix}_{n:02d}"); n += 1
            hit_index = ATTACK_EASE_IN + hit_i
            entry = {"frames": n, "hit": hit_index, "fps": ATTACK_PLAY_FPS, "foot": side,
                     "reach": round(reach[0], 3), "height": round(reach[1], 3)}
            if piston:
                hold = int(round(PISTON_HOLD * ATTACK_PLAY_FPS))
                entry.update(joints or {})
                entry.update({"pistonFoot": piston_foot, "pistonHoldFrame": PISTON_POSE_HOLD,
                              "pistonCharge": round(hit_index / ATTACK_PLAY_FPS, 3),
                              "pistonHold": round(hold / ATTACK_PLAY_FPS, 3),
                              "pistonRetract": round(min(6, n - hit_index - hold - 1) / ATTACK_PLAY_FPS, 3)})
            info[out_prefix] = entry
    path = os.path.join(out_dir, "attacks.json")
    if ONLY and os.path.exists(path):                       # keep the other attacks' entries
        with open(path) as fh:
            info = {**json.load(fh), **info}
    with open(path, "w") as fh:
        json.dump(info, fh, indent=2)


# ATTACKS_ONLY=ForwardKick,Kick1 re-renders just those attacks into an existing folder (everything else is kept).
ONLY = [k for k in os.environ.get("ATTACKS_ONLY", "").split(",") if k]
attack_frames()
if ONLY:
    print("done")
    sys.exit(0)
stance_frames()
block_frames()
cycle("run", "Run")
cycle("crouchwalk", "CrouchWalk")

c0, c1 = rng(ACT["crouch"])
for n, f in enumerate(steps(c1, c0) + [c0]):
    set_frame(ACT["crouch"], f); pin_feet(); render(f"Crouch_{n:02d}")

for n, f in enumerate(steps(JUMP_AIR[0], JUMP_AIR[1]) + [JUMP_AIR[1]]):
    set_frame(ACT["jump"], f)
    pin_hips(HIPS_STAND, keep_height=False)
    if lowest_foot() < FLOOR:
        ground()
    render(f"Jump_{n:02d}")
print("done")
