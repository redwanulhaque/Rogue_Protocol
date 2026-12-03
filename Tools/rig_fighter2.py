# Rigs LANKYLEGS' robot model (SourceArt/Fighter2/humanoidrobot.fbx, an unrigged mesh in a T-pose) with the same
# Mixamo skeleton as his kick clips, so every clip plays on it. Writes SourceArt/Fighter2/lankylegs_rigged.blend, which
# Tools/fighter2_arena_frames.py and Tools/fighter2_menu_frames.py use as his body.
#
# Mixamo's auto-rigger refused the model ("unable to map your existing skeleton", even as a plain OBJ), so this does
# the same job in Blender:
#   1. Takes the skeleton from one of his kick clips (the mannequin it came with, in its T-pose) and moves its joints
#      onto the robot's: hips, spine, neck and head up the middle; shoulders, elbows, wrists and fingers along the
#      arms; hips, knees, ankles and toes down the (slightly splayed) legs. Joint positions were measured from the
#      mesh (cross-sections of it at each height and along each arm); change ROBOT below if the model changes.
#   2. Binds each vertex to the bone nearest to it, blending between bones only within a few centimetres of a joint:
#      the robot is made of rigid parts, so they move like machinery instead of bending like skin.
# Run with Blender:
#   blender -b --factory-startup -P Tools/rig_fighter2.py
import bpy, os, math
from mathutils import Vector
from mathutils.geometry import intersect_point_line

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
FOLDER = os.path.join(ROOT, "SourceArt", "Fighter2")
MODEL = os.path.join(FOLDER, "humanoidrobot.fbx")
SKELETON_FROM = os.path.join(FOLDER, "kick 1.fbx")
OUT = os.path.join(FOLDER, "lankylegs_rigged.blend")
BLEND = 0.018        # metres: how far from the boundary between two bones a vertex is shared between them

# The robot's joints (metres, world space, the left side; the right side is mirrored in x). It faces -Y.
ROBOT = {
    "Hips": (0.0, 0.0, 1.00), "Spine": (0.0, 0.0, 1.10), "Spine1": (0.0, 0.0, 1.20), "Spine2": (0.0, 0.0, 1.30),
    "Neck": (0.0, 0.0, 1.46), "Head": (0.0, 0.0, 1.53), "HeadTop_End": (0.0, 0.0, 1.85),
    "LeftShoulder": (0.05, 0.0, 1.40), "LeftArm": (0.22, 0.0, 1.40), "LeftForeArm": (0.43, -0.02, 1.40),
    "LeftHand": (0.66, -0.10, 1.39), "HandTip": (0.86, -0.16, 1.38),
    "LeftUpLeg": (0.11, 0.0, 0.97), "LeftLeg": (0.16, 0.0, 0.60), "LeftFoot": (0.21, 0.04, 0.10),
    "LeftToeBase": (0.24, -0.07, 0.02), "LeftToe_End": (0.25, -0.17, 0.01),
}

bpy.ops.wm.read_factory_settings(use_empty=True)


def import_fbx(path):
    before = set(bpy.data.objects)
    bpy.ops.import_scene.fbx(filepath=path)
    return [o for o in bpy.data.objects if o not in before]


# --- skeleton: the clips' own, in its rest (T) pose ---
clip_objs = import_fbx(SKELETON_FROM)
arm = [o for o in clip_objs if o.type == 'ARMATURE'][0]
for o in clip_objs:
    if o is not arm:
        bpy.data.objects.remove(o)
arm.animation_data_clear()
arm.name = "LankyLegsRig"
for pb in arm.pose.bones:
    pb.location = (0, 0, 0); pb.rotation_quaternion = (1, 0, 0, 0); pb.scale = (1, 1, 1)
bpy.context.view_layer.update()
M = arm.matrix_world.copy()
Mi = M.inverted()
P = "mixamorig:"


def target(name, side):
    """The robot's position for a joint of the clip skeleton, mirrored for the right side."""
    x, y, z = ROBOT[name.replace("Right", "Left")]
    return Vector((x if side >= 0 else -x, y, z))


bpy.context.view_layer.objects.active = arm
bpy.ops.object.mode_set(mode='EDIT')
eb = arm.data.edit_bones
old = {b.name: (M @ b.head.copy(), M @ b.tail.copy()) for b in eb}
# Each bone's own sideways axis: the clips' rotations are about the bones' axes, so after a bone is moved its twist is
# set to keep this axis where it was (a bone's twist value alone is not enough: Blender measures it from a reference
# that flips around when a bone that points straight down tips even slightly to the side).
old_z = {b.name: b.z_axis.copy() for b in eb}


def joint_world(bone_name):
    """Where a bone's head goes on the robot."""
    short = bone_name[len(P):]
    side = -1 if short.startswith("Right") else 1
    key = short.replace("Right", "Left")
    if key in ROBOT:
        return target(key, side)
    beta_head = old[bone_name][0]
    if "Hand" in key and key != "LeftHand":
        # Fingers: the clip hand's layout, scaled and moved from its wrist to the robot's wrist-to-fingertip.
        hand = P + ("RightHand" if side < 0 else "LeftHand")
        b_wrist = old[hand][0]
        b_tip = old[P + ("RightHandMiddle4" if side < 0 else "LeftHandMiddle4")][1]
        r_wrist, r_tip = target("LeftHand", side), target("HandTip", side)
        k = (r_tip - r_wrist).length / max(1e-6, (b_tip - b_wrist).length)
        return r_wrist + (beta_head - b_wrist) * k
    raise KeyError(short)


heads = {}
for b in eb:
    try:
        heads[b.name] = joint_world(b.name)
    except KeyError:
        heads[b.name] = None
missing = [n for n, h in heads.items() if h is None]
for n in missing:                      # anything unlisted keeps its offset from its parent's new position
    b = eb[n]
    parent = b.parent.name if b.parent else None
    heads[n] = (heads[parent] + (old[n][0] - old[parent][0])) if parent and heads.get(parent) is not None else old[n][0]
print("joints not in ROBOT (kept relative to their parent):", missing)

for b in eb:
    head = heads[b.name]
    # The tail goes to the (single or first) child's new head, so the chain stays connected; end bones keep their
    # direction and scale with the chain.
    kids = [c for c in b.children]
    if kids:
        main = max(kids, key=lambda c: ("Spine" in c.name or "Neck" in c.name or "Head" in c.name or "Leg" in c.name
                                        or "Arm" in c.name or "Hand" in c.name or "Foot" in c.name or "Toe" in c.name,
                                        -(old[c.name][0] - old[b.name][1]).length))
        tail = heads[main.name]
        if (tail - head).length < 1e-4:
            tail = head + (old[b.name][1] - old[b.name][0])
    else:
        tail = head + (old[b.name][1] - old[b.name][0])
    if b.name == P + "HeadTop_End":
        tail = head + Vector((0, 0, 0.1))
    b.head = Mi @ head
    b.tail = Mi @ tail
    b.align_roll(old_z[b.name])
bpy.ops.object.mode_set(mode='OBJECT')

# --- the robot, bound to the nearest bones ---
mesh = [o for o in import_fbx(MODEL) if o.type == 'MESH'][0]
mesh.name = "LankyLegs"
bpy.context.view_layer.update()
deform = [b for b in arm.data.bones if not b.name.endswith("_End") and not b.name[-1] == "4"]
segments = [(b.name, M @ b.head_local, M @ b.tail_local) for b in deform]
groups = {n: mesh.vertex_groups.new(name=n) for n, _, _ in segments}


def seg_dist(p, a, b):
    t = intersect_point_line(p, a, b)[1]
    t = min(1.0, max(0.0, t))
    return (p - (a + (b - a) * t)).length


Mw = mesh.matrix_world
for v in mesh.data.vertices:
    p = Mw @ v.co
    ds = sorted(((seg_dist(p, a, b), n) for n, a, b in segments))[:3]
    d0 = ds[0][0]
    ws = [(math.exp(-(d - d0) / BLEND * 3.0), n) for d, n in ds if d - d0 < BLEND]
    total = sum(w for w, _ in ws)
    for w, n in ws:
        groups[n].add([v.index], w / total, 'REPLACE')

mesh.parent = arm
mesh.matrix_parent_inverse = arm.matrix_world.inverted()
mod = mesh.modifiers.new("Armature", 'ARMATURE')
mod.object = arm
for img in bpy.data.images:
    if not img.packed_file:
        try:
            img.pack()
        except Exception:
            pass
bpy.ops.wm.save_as_mainfile(filepath=OUT)
print("saved", OUT, "bones", len(segments), "verts", len(mesh.data.vertices))
