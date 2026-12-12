# Renders AQUASTAR (Fighter4) from the side (facing right) for the training arena, from the Mixamo clips.
# Based on Tools/fighter2_arena_frames.py (LANKYLEGS); the differences:
#   - The body is AquaStar's own Mixamo-rigged FBX: SourceArt/Fighter4/AquaStar.fbx (download her from Mixamo "With
#     Skin" in T-pose / any one clip, once). Tools/fighter4_body.py sizes and textures her.
#   - Every clip but the block is her own, in SourceArt/Fighter4, downloaded from Mixamo on her character
#     ("Without Skin", 30 fps), so the only motion she still shares with SENTRY, SOUL or LANKYLEGS is the block:
#     SENTRY's Body Block, from SourceArt/Fighter1. Each clip is run through load_borrowed (a no-op scale on her
#     own rig, and it keeps one code path for all clips).
#   - Attack slots keep Fighter2's names so the importer and make_fighter4_arena_frames.py work unchanged:
#       Kick1 Pistol Whip (K) -> Kick2 Jab To Elbow Punch (K,K) -> Kick3 Roundhouse Kick (K,K,K, finisher)
#       UpKick Elbow Uppercut Combo (W+K), ForwardKick Shooting Pistol (A/D+K),
#       DownKick Side Kick (S+K). A gun pose does not work in this slot: reach is measured from the midpoint
#                between her feet, and the wide braced stance of a hand cannon clip plants a foot ahead of her gun
#                hand, which measures as no reach. A kick measures reliably: the kicking foot is what reaches.
#       Piston = the Shooting Pistol pose held at full extension while her bullet flies (L, the special). The
#                shared importer calls the special's pose group "Piston"; she has no piston, the bullet is PistolShot.
#     The hit frame is where the striking limb ("foot" or "hand", see ATTACKS) reaches furthest forward / highest.
#     Every attack clip has to keep a foot down: each frame is stood on the floor, so an airborne clip (a flying
#     knee, a jump kick) is pulled to the ground and reads as her lying down. Grounded clips only.
#     Shooting Pistol aims upward; AIM_LEVEL puts her arm straight out, so the pistol (and her bullet) points straight ahead.
# Frames are written to <out_dir> with pivot.json and attacks.json; then:
#   python Tools/make_fighter4_arena_frames.py <out_dir>
# Run with Blender:
#   blender -b --factory-startup -P Tools/fighter4_arena_frames.py -- <out_dir> [test]
# (with ATTACKS_ONLY=ForwardKick set, only that attack is re-rendered into an existing <out_dir>)
# She holds the blaster of Tools/fighter4_gun.py in her right hand in every frame; the special's bullet leaves its
# barrel tip (attacks.json "muzzle"). Run with the "test" argument first to check test_*.png.
import bpy, sys, math, os, json
from mathutils import Matrix, Vector
from bpy_extras.object_utils import world_to_camera_view

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
sys.dont_write_bytecode = True               # (no __pycache__ in Tools)
import fighter4_body, fighter4_gun
OWN = os.path.join(ROOT, "SourceArt", "Fighter4")       # her pistol clips (and her rigged body)
F1 = os.path.join(ROOT, "SourceArt", "Fighter1")        # SENTRY's melee and block clips
F2 = os.path.join(ROOT, "SourceArt", "Fighter2")        # LANKYLEGS' down kick
BODY_CLIP = "AquaStar.fbx"                              # her Mixamo-rigged mesh, downloaded With Skin
# Movement clips: key -> (folder, file, clip fps).
MOVES = {"stance": (OWN, "Pistol Idle.fbx", 30), "run": (OWN, "Pistol Run.fbx", 30),
         "crouchwalk": (OWN, "Crouch Walk Forward.fbx", 30), "crouch": (OWN, "Pistol Kneel To Stand.fbx", 30),
         "jump": (OWN, "Pistol Jump.fbx", 30), "block": (F1, "Body Block.fbx", 24)}
# Attacks: (frame prefix, folder, file, how the hit frame is found, clip frames kept before / after the hit, speed x
# the clip's own, the clip's fps). "how" is "forward" (the striking limb is furthest
# forward) or "up" (highest), then optionally ":Left" / ":Right" to look at one side only, then ":hand" for a hand
# strike (default is the foot), e.g. "forward::hand" = either hand, "forward:Right:hand" = the right hand only.
ATTACKS = [("Kick1", OWN, "Pistol Whip.fbx", "forward::hand", 8, 16, 2.0, 30),
           ("Kick2", OWN, "Jab To Elbow Punch.fbx", "forward::hand", 10, 16, 2.0, 30),
           ("Kick3", OWN, "Roundhouse Kick.fbx", "forward", 12, 20, 1.8, 30),
           ("UpKick", OWN, "Elbow Uppercut Combo.fbx", "up::hand", 10, 18, 2.0, 30),
           ("ForwardKick", OWN, "Shooting Pistol.fbx", "forward::hand", 10, 18, 2.0, 30),
           ("DownKick", OWN, "Side Kick.fbx", "forward", 11, 20, 1.8, 30)]
LOCK_YAW = ("ForwardKick",)    # clips in which she pivots toward her target (Shooting Pistol): the pivot is taken out
AIM_LEVEL = ("ForwardKick",)   # clips in which the pistol points upward (Shooting Pistol raises it about 55 degrees): as the hit
                               # nears, her right arm is put straight out ahead at shoulder height, the barrel level (the way the
                               # bullet flies)
SPECIAL_FROM = "ForwardKick"    # the special's pose: the shooting pose, held at full extension
SPECIAL_HOLD = 0.24             # seconds the shooting pose is held at full extension (the bullet flies meanwhile)
SPECIAL_GROUP = "Piston"        # the frame group the scene generator reads the special's pose from
ATTACK_PLAY_FPS = 60
RECOVERY_SPEED = 0.9
ATTACK_EASE_IN = 2
ATTACK_EASE_OUT = 5
BLOCK_GUARD, BLOCK_COVER, BLOCK_ABSORB = 27, 33, 40      # Body Block (as for SENTRY)
SUB = 2
UNITS_PER_METRE = 2.2           # arena units per metre (SENTRY: 2.2); adjust if she looks too big / small next to him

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


body_objs, _ = load_action(os.path.join(OWN, BODY_CLIP), keep=True)
arm = [o for o in body_objs if o.type == 'ARMATURE'][0]
fighter4_body.prepare(body_objs)
OUR_HIPS = hips_rest_height(arm)
GUN = fighter4_gun.Blaster(arm)


def load_borrowed(path):
    """Another fighter's clip, with its hip travel rescaled to this body (its file may use other units, and its
    body other proportions); rotations carry over as they are."""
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
    ACT[key] = load_borrowed(os.path.join(folder, name))
for prefix, folder, name, *_ in ATTACKS:
    ACT[prefix] = load_borrowed(os.path.join(folder, name))


def B(n):
    return arm.pose.bones['mixamorig:' + n]


def world(n, tail=False):
    pb = B(n)
    return arm.matrix_world @ (pb.tail if tail else pb.head)


LOCKED = [ACT[prefix] for prefix in LOCK_YAW]


def hips_yaw():
    """The way her hips face, as an angle about the vertical."""
    v = world('LeftUpLeg') - world('RightUpLeg')
    return math.atan2(v.y, v.x)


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
    if any(action is a for a in LOCKED):
        # Turn her about the vertical through her hips until they face the way they do in the stance.
        h = world('Hips')
        turn = Matrix.Translation(h) @ Matrix.Rotation(STANCE_YAW - hips_yaw(), 4, 'Z') @ Matrix.Translation(-h)
        B('Hips').matrix = arm.matrix_world.inverted() @ turn @ arm.matrix_world @ B('Hips').matrix
        bpy.context.view_layer.update()


def swing(bone, about, angle):
    """Turns a bone, and the limb below it, about a point and square to the picture."""
    axis = SCREEN_X.cross(Vector((0.0, 0.0, 1.0)))
    turn = Matrix.Translation(about) @ Matrix.Rotation(angle, 4, axis) @ Matrix.Translation(-about)
    B(bone).matrix = arm.matrix_world.inverted() @ turn @ arm.matrix_world @ B(bone).matrix
    bpy.context.view_layer.update()


def climb(v):
    """How steeply a direction rises toward the screen's right, in the picture's plane."""
    return math.atan2(v.z, v.dot(SCREEN_X))


def level_pistol(weight):
    """Puts her right arm straight out toward her target by this share of the way: the upper arm swung about the
    shoulder until it is level, the forearm about the elbow, then the hand about the wrist until the barrel is."""
    shoulder = world('RightArm')
    swing('RightArm', shoulder, -climb(world('RightForeArm') - shoulder) * weight)
    elbow = world('RightForeArm')
    swing('RightForeArm', elbow, -climb(world('RightHand') - elbow) * weight)
    swing('RightHand', world('RightHand'), -climb(GUN.muzzle() - GUN.world().translation) * weight)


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
    return min(world('LeftToeBase').z, world('RightToeBase').z, world('LeftFoot').z, world('RightFoot').z,
               world('LeftToe_End').z, world('RightToe_End').z)


def ss(t):
    t = min(1.0, max(0.0, t)); return t * t * (3 - 2 * t)


def rng(action):
    a0, a1 = (int(v) for v in action.frame_range)
    return a0, a1


set_frame(ACT["stance"], rng(ACT["stance"])[0])
HOME = feet_mid(); HOME.z = 0.0
STANCE_YAW = hips_yaw()
FLOOR = 0.0


def ground():
    """Stands the pose on the floor (its lowest foot point on it), whatever the clip does to the hips."""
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

# --- render setup: side view ---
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
bg = w.node_tree.nodes['Background']; bg.inputs[0].default_value = (0.08, 0.10, 0.16, 1); bg.inputs[1].default_value = 0.8


def light(e, c, r):
    l = bpy.data.objects.new("L", bpy.data.lights.new("L", 'SUN')); l.data.energy = e; l.data.color = c
    l.rotation_euler = [math.radians(a) for a in r]; sc.collection.objects.link(l)


light(2.8, (0.95, 0.95, 1.0), (55, 0, -75)); light(3.0, (0.2, 0.8, 1.0), (75, 0, 120)); light(3.4, (1.0, 0.25, 0.75), (70, 0, -160))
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
    GUN.sync()
    sc.render.filepath = os.path.join(out_dir, name + ".png")
    bpy.ops.render.render(write_still=True)


def foot_points(side):
    return [world(side + 'Foot'), world(side + 'ToeBase'), world(side + 'Toe_End')]


def hand_points(side):
    return [world(side + 'Hand'), world(side + 'HandIndex1'), world(side + 'HandIndex4')]


def limb_points(side, limb):
    return hand_points(side) if limb == 'hand' else foot_points(side)


def kicking_foot(prefix, how):
    """The hit frame (clip frame), side and limb of an attack: where a foot or hand gets furthest forward of the
    hips (or highest, for "up")."""
    act = ACT[prefix]
    parts = (how.split(":") + ["", ""])[:3]
    how, only, limb = parts[0], parts[1], (parts[2] or "foot")
    best = (-1e9, None, None, limb)
    f0, f1 = rng(act)
    for f in range(f0, f1 + 1):
        set_frame(act, f)
        hips = world('Hips')
        for side in ((only,) if only else ("Left", "Right")):
            for p in limb_points(side, limb):
                score = (p - hips).dot(SCREEN_X) if how == "forward" else p.z - hips.z
                if score > best[0]:
                    best = (score, f, side, limb)
    return best[1], best[2], best[3]


def travel_speed(key):
    act, fps = ACT[key], MOVES[key][2]
    a0, a1 = rng(act)
    set_frame(act, a0); p0 = world('Hips')
    set_frame(act, a1); p1 = world('Hips')
    d = p1 - p0; d.z = 0.0
    return abs(d.dot(SCREEN_X)) / ((a1 - a0) / fps)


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

HITS = {prefix: kicking_foot(prefix, how) for prefix, _folder, _name, how, *_ in ATTACKS}
print("hit frames:", HITS)

if len(args) > 1 and args[1] == 'death':      # the campaign KO fall (Tools/death_frames.py), into its own raw folder
    sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
    import death_frames
    death_frames.run(globals(), test=len(args) > 2 and args[2] == 'test')
    sys.exit(0)

if test:
    set_frame(ACT["stance"], 1); pin_feet(); render("test_stance")
    for prefix, *_ in ATTACKS:
        f, side, _limb = HITS[prefix]
        set_frame(ACT[prefix], f)
        if prefix in AIM_LEVEL:
            level_pistol(1.0)
        pin_feet(); render(f"test_{prefix}_hit{f}")
        if prefix == SPECIAL_FROM:
            print("muzzle (arena units from her feet):", [round(v, 2) for v in arena(GUN.muzzle())])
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


def strike_point(side, limb="foot"):
    """The striking limb's furthest-forward point, in arena units from the pivot."""
    pts = [arena(p) for p in limb_points(side, limb)]
    return max(pts, key=lambda v: v[0])


def attack_frames():
    """Each attack eased in from the stance and back out, sampled for ATTACK_PLAY_FPS. One footing for the whole clip
    (so the body doesn't slide when an arm or leg reaches forward) and every frame stood on the floor. Records each
    attack's frame count, hit frame, and the striking limb's reach and height at the hit; plus the special's pose
    from SPECIAL_FROM, held at the hit for SPECIAL_HOLD, with the blaster's muzzle there."""
    i0 = rng(ACT["stance"])[0]
    set_frame(ACT["stance"], i0); pin_feet(); idle_pose, idle_loc = capture(), arm.location.copy()
    info = {}
    for prefix, _folder, _name, how, pre, post, speed, clip_fps in ATTACKS:
        if ONLY and prefix not in ONLY:
            continue
        act = ACT[prefix]
        hit, side, limb = HITS[prefix]
        f0, f1 = rng(act)
        a, b = max(f0, hit - pre), min(f1, hit + post)
        set_frame(act, a); pin_feet(); start_pose, loc = capture(), arm.location.copy()

        def place(f):
            set_frame(act, f)
            if prefix in AIM_LEVEL:
                level_pistol(ss((f - a) / (hit - a) if f <= hit else (b - f) / (b - hit)))
            arm.location = loc.copy()
            bpy.context.view_layer.update()
            ground()

        place(b); end_pose, end_loc = capture(), arm.location.copy()
        step = clip_fps * speed / ATTACK_PLAY_FPS
        frames, f = [], float(a)
        while f < b:
            frames.append(f)
            f += step if f < hit else step * RECOVERY_SPEED
        frames.append(float(b))
        hit_i = min(range(len(frames)), key=lambda i: abs(frames[i] - hit))

        def sequence(special=False):
            seq = [("blend_in", i) for i in range(ATTACK_EASE_IN)]
            for i, f in enumerate(frames):
                seq.append(("clip", f))
                if special and i == hit_i:
                    seq += [("clip", f)] * int(round(SPECIAL_HOLD * ATTACK_PLAY_FPS))
            seq += [("blend_out", i) for i in range(1, ATTACK_EASE_OUT + 1)]
            return seq

        for out_prefix, special in ((prefix, False),) + (((SPECIAL_GROUP, True),) if prefix == SPECIAL_FROM else ()):
            n, reach, muzzle = 0, None, None
            for kind, v in sequence(special):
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
                    reach = strike_point(side, limb)
                    muzzle = arena(GUN.muzzle())
                render(f"{out_prefix}_{n:02d}"); n += 1
            info[out_prefix] = {"frames": n, "hit": ATTACK_EASE_IN + hit_i, "fps": ATTACK_PLAY_FPS, "foot": side,
                                "limb": limb, "reach": round(reach[0], 3), "height": round(reach[1], 3)}
            if special:
                info[out_prefix]["muzzle"] = [round(muzzle[0], 3), round(muzzle[1], 3)]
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
