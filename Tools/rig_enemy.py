# Rigs a campaign enemy's model (an unrigged textured mesh in a T-pose, in SourceArt/Enemies/<RANK>/) with the Mixamo
# skeleton every clip in the project uses, so GRUNT's idle and attacks and SENTRY's moves all play on it. Writes
# SourceArt/Enemies/<RANK>/<rank>_rigged.blend, which Tools/enemy_frames.py renders. (Same method as
# Tools/rig_fighter2.py for LANKYLEGS' robot: Mixamo's auto-rigger refuses this kind of file.)
#   1. Takes the clips' skeleton (in its T-pose) and moves its joints onto the model's: measured from the mesh
#      (cross-sections at each height and along each arm) and listed in RIGS below, left side only (mirrored).
#      Each bone keeps its own axes, so the clips' rotations turn it the right way.
#   2. Skins the mesh: Blender's automatic weights (smooth bends for cloth and skin). If that fails for part of the
#      mesh (it can on generated meshes), every vertex goes to its nearest bones instead, blended near the joints.
# Run with Blender:
#   blender -b --factory-startup -P Tools/rig_enemy.py -- <RANK> [<RANK> ...]
import bpy, os, sys, math
from mathutils import Vector
from mathutils.geometry import intersect_point_line

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
SKELETON_FROM = os.path.join(ROOT, "SourceArt", "Fighter2", "kick 1.fbx")    # any clip with the Mixamo skeleton

# Per enemy: the model file, and its joints in metres (world space, facing -Y; left side, x mirrored for the right).
# "HandTip" is the end of the middle finger.
RIGS = {
    "CORPORAL": ("cyborgofficer.fbx", {
        "Hips": (0, 0, 0.93), "Spine": (0, 0, 1.02), "Spine1": (0, 0, 1.12), "Spine2": (0, 0, 1.24),
        "Neck": (0, 0, 1.47), "Head": (0, 0, 1.56), "HeadTop_End": (0, 0, 1.80),
        "LeftShoulder": (0.05, 0.02, 1.40), "LeftArm": (0.19, 0.04, 1.38), "LeftForeArm": (0.445, 0.05, 1.37),
        "LeftHand": (0.70, 0.04, 1.355), "HandTip": (0.87, 0.04, 1.36),
        "LeftUpLeg": (0.10, 0, 0.88), "LeftLeg": (0.12, 0, 0.48), "LeftFoot": (0.16, 0.03, 0.09),
        "LeftToeBase": (0.18, -0.09, 0.02), "LeftToe_End": (0.18, -0.19, 0.01)}),
    "SERGEANT": ("armoredsoldier.fbx", {
        "Hips": (0, 0, 0.95), "Spine": (0, 0, 1.05), "Spine1": (0, 0, 1.16), "Spine2": (0, 0, 1.30),
        "Neck": (0, 0, 1.60), "Head": (0, 0, 1.69), "HeadTop_End": (0, 0, 1.85),
        "LeftShoulder": (0.06, 0.02, 1.45), "LeftArm": (0.28, 0.04, 1.44), "LeftForeArm": (0.55, 0.06, 1.44),
        "LeftHand": (0.82, 0.05, 1.42), "HandTip": (1.00, 0.04, 1.42),
        "LeftUpLeg": (0.15, 0, 0.88), "LeftLeg": (0.185, 0, 0.45), "LeftFoot": (0.22, 0.03, 0.12),
        "LeftToeBase": (0.24, -0.09, 0.03), "LeftToe_End": (0.24, -0.20, 0.01)}),
    # COMMANDER "SPIRAL-X" (cybersoldier.fbx, 1.75 m, T-pose, arms out at 1.33 m, wide stance): measured from the mesh.
    "COMMANDER": ("cybersoldier.fbx", {
        "Hips": (0, 0, 0.92), "Spine": (0, 0, 1.00), "Spine1": (0, 0, 1.10), "Spine2": (0, 0, 1.20),
        "Neck": (0, 0, 1.46), "Head": (0, 0, 1.55), "HeadTop_End": (0, 0, 1.75),
        "LeftShoulder": (0.06, 0.03, 1.36), "LeftArm": (0.20, 0.03, 1.33), "LeftForeArm": (0.47, 0.03, 1.33),
        "LeftHand": (0.68, 0.02, 1.33), "HandTip": (0.85, 0.02, 1.33),
        "LeftUpLeg": (0.12, 0, 0.88), "LeftLeg": (0.17, 0, 0.50), "LeftFoot": (0.22, 0.01, 0.11),
        "LeftToeBase": (0.24, -0.10, 0.03), "LeftToe_End": (0.24, -0.19, 0.01)}),
    # GENERAL "VOID CAESAR" (cyborgofficer.fbx, 1.79 m, big pauldrons, arms out at 1.33 m): measured from the mesh.
    "GENERAL": ("cyborgofficer.fbx", {
        "Hips": (0, 0, 0.92), "Spine": (0, 0, 1.00), "Spine1": (0, 0, 1.10), "Spine2": (0, 0, 1.20),
        "Neck": (0, 0, 1.48), "Head": (0, 0, 1.58), "HeadTop_End": (0, 0, 1.79),
        "LeftShoulder": (0.06, 0.03, 1.37), "LeftArm": (0.25, 0.04, 1.34), "LeftForeArm": (0.52, 0.05, 1.34),
        "LeftHand": (0.75, 0.03, 1.32), "HandTip": (0.91, 0.03, 1.31),
        "LeftUpLeg": (0.13, 0, 0.86), "LeftLeg": (0.16, 0, 0.50), "LeftFoot": (0.21, 0.02, 0.12),
        "LeftToeBase": (0.23, -0.15, 0.03), "LeftToe_End": (0.23, -0.27, 0.01)}),
}
# Models already rigged by Mixamo (its skeleton is the clips' own): (rigged, untextured file; textured, unrigged file
# of the same mesh). Their skeleton and weights are kept; only the texture is brought over (see from_mixamo).
PREMADE = {"LIEUTENANT": ("armoredrobot.fbx", "armoredrobot_textured.fbx"),
           "CAPTAIN": ("powerarmorsoldier.fbx", "powerarmorsoldier_textured.fbx")}
FALLBACK_BLEND = 0.05    # metres: nearest-bone skinning shares a vertex between bones this close to a joint
P = "mixamorig:"


def import_fbx(path):
    before = set(bpy.data.objects)
    bpy.ops.import_scene.fbx(filepath=path)
    return [o for o in bpy.data.objects if o not in before]


def from_mixamo(rank):
    """A model that comes already rigged by Mixamo (its skeleton and skin weights kept as they are) but untextured, plus
    the same mesh textured but unrigged: the textured one's materials go onto the rigged mesh (the same vertices and
    UVs). Saved like rig()'s output: the armature named <Rank>Rig at the clips' own scale, images packed."""
    rigged_file, textured_file = PREMADE[rank]
    folder = os.path.join(ROOT, "SourceArt", "Enemies", rank)
    out = os.path.join(folder, f"{rank.lower()}_rigged.blend")
    bpy.ops.wm.read_factory_settings(use_empty=True)
    tex = [o for o in import_fbx(os.path.join(folder, textured_file)) if o.type == 'MESH']
    materials = [s.material for o in tex for s in o.material_slots if s.material]
    objs = import_fbx(os.path.join(folder, rigged_file))
    arm = [o for o in objs if o.type == 'ARMATURE'][0]
    mesh = [o for o in objs if o.type == 'MESH'][0]
    if len(mesh.data.vertices) != sum(len(o.data.vertices) for o in tex):
        raise SystemExit(f"{rank}: the rigged and textured meshes differ ({len(mesh.data.vertices)} vertices against "
                         f"{sum(len(o.data.vertices) for o in tex)}): the texture would not line up")
    for o in tex:
        bpy.data.objects.remove(o)
    arm.animation_data_clear()                    # the rig's own one-frame T-pose action
    # Some exports keep the skeleton in metres but still at Mixamo's 1/100 scale: he would stand 1.6 cm tall. Bring
    # him to full size (enemy_frames.py scales every clip's hip movement to his skeleton, so either unit works).
    bpy.context.view_layer.update()
    hips = (arm.matrix_world @ arm.data.bones[P + "Hips"].head_local).z
    if hips < 0.1:
        arm.scale = arm.scale * 100.0
        bpy.context.view_layer.update()
        print(f"{rank}: skeleton in metres at 1/100 scale (hips {hips:.4f} m): scaled to "
              f"{(arm.matrix_world @ arm.data.bones[P + 'Hips'].head_local).z:.3f} m")
    arm.name = f"{rank.title()}Rig"
    mesh.name = rank.title()
    mesh.data.materials.clear()
    for m in materials:
        mesh.data.materials.append(m)
    for img in bpy.data.images:
        if not img.packed_file:
            try:
                img.pack()
            except Exception:
                pass
    bpy.ops.wm.save_as_mainfile(filepath=out)
    print(f"saved {out} (Mixamo's rig, {len(materials)} material(s) from {textured_file})")


def rig(rank):
    if rank in PREMADE:
        return from_mixamo(rank)
    model_file, joints = RIGS[rank]
    folder = os.path.join(ROOT, "SourceArt", "Enemies", rank)
    out = os.path.join(folder, f"{rank.lower()}_rigged.blend")
    bpy.ops.wm.read_factory_settings(use_empty=True)

    clip_objs = import_fbx(SKELETON_FROM)
    arm = [o for o in clip_objs if o.type == 'ARMATURE'][0]
    for o in clip_objs:
        if o is not arm:
            bpy.data.objects.remove(o)
    arm.animation_data_clear()
    arm.name = f"{rank.title()}Rig"
    for pb in arm.pose.bones:
        pb.location = (0, 0, 0); pb.rotation_quaternion = (1, 0, 0, 0); pb.scale = (1, 1, 1)
    bpy.context.view_layer.update()
    M = arm.matrix_world.copy()
    Mi = M.inverted()

    def target(name, side):
        x, y, z = joints[name]
        return Vector((x if side >= 0 else -x, y, z))

    bpy.context.view_layer.objects.active = arm
    bpy.ops.object.mode_set(mode='EDIT')
    eb = arm.data.edit_bones
    old = {b.name: (M @ b.head.copy(), M @ b.tail.copy()) for b in eb}
    old_z = {b.name: b.z_axis.copy() for b in eb}

    def joint_world(bone_name):
        short = bone_name[len(P):]
        side = -1 if short.startswith("Right") else 1
        key = short.replace("Right", "Left")
        if key in joints:
            return target(key, side)
        if "Hand" in key:
            # Fingers: the clip hand's layout, scaled and moved onto the model's wrist-to-fingertip.
            hand = "RightHand" if side < 0 else "LeftHand"
            b_wrist = old[P + hand][0]
            b_tip = old[P + hand + "Middle4"][1]
            r_wrist, r_tip = target("LeftHand", side), target("HandTip", side)
            k = (r_tip - r_wrist).length / max(1e-6, (b_tip - b_wrist).length)
            return r_wrist + (old[bone_name][0] - b_wrist) * k
        return None

    heads = {b.name: joint_world(b.name) for b in eb}
    for b in eb:                                  # anything unlisted keeps its offset from its parent
        if heads[b.name] is None:
            parent = b.parent.name if b.parent else None
            heads[b.name] = heads[parent] + (old[b.name][0] - old[parent][0]) if parent else old[b.name][0]

    chain = ("Spine", "Neck", "Head", "Leg", "Arm", "Hand", "Foot", "Toe")
    for b in eb:
        head = heads[b.name]
        kids = list(b.children)
        if kids:
            main = max(kids, key=lambda c: (any(s in c.name for s in chain), -(old[c.name][0] - old[b.name][1]).length))
            tail = heads[main.name]
            if (tail - head).length < 1e-4:
                tail = head + (old[b.name][1] - old[b.name][0])
        else:
            tail = head + (old[b.name][1] - old[b.name][0])
        if b.name == P + "HeadTop_End":
            tail = head + Vector((0, 0, 0.1))
        b.head = Mi @ head
        b.tail = Mi @ tail
        b.align_roll(old_z[b.name])               # keep the bone's axes (see rig_fighter2.py)
    bpy.ops.object.mode_set(mode='OBJECT')

    mesh = [o for o in import_fbx(os.path.join(folder, model_file)) if o.type == 'MESH'][0]
    mesh.name = rank.title()
    bpy.ops.object.select_all(action='DESELECT')
    mesh.select_set(True)
    bpy.context.view_layer.objects.active = mesh
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)

    # Smooth automatic weights first.
    bpy.ops.object.select_all(action='DESELECT')
    mesh.select_set(True)
    arm.select_set(True)
    bpy.context.view_layer.objects.active = arm
    method = "automatic"
    try:
        bpy.ops.object.parent_set(type='ARMATURE_AUTO')
    except RuntimeError as e:
        print("automatic weights failed:", e)
    unweighted = sum(1 for v in mesh.data.vertices if not any(g.weight > 1e-3 for g in v.groups))
    share = unweighted / max(1, len(mesh.data.vertices))
    print(f"{rank}: automatic weights left {unweighted} of {len(mesh.data.vertices)} vertices unweighted ({share:.1%})")
    if share > 0.002:
        # Nearest bones for everything (automatic weighting gave up on part of the mesh).
        method = "nearest bones"
        mesh.vertex_groups.clear()
        deform = [b for b in arm.data.bones if not b.name.endswith("_End") and not b.name[-1] == "4"]
        segments = [(b.name, M @ b.head_local, M @ b.tail_local) for b in deform]
        groups = {n: mesh.vertex_groups.new(name=n) for n, _, _ in segments}

        def seg_dist(p, a, b):
            t = min(1.0, max(0.0, intersect_point_line(p, a, b)[1]))
            return (p - (a + (b - a) * t)).length

        for v in mesh.data.vertices:
            p = mesh.matrix_world @ v.co
            ds = sorted((seg_dist(p, a, b), n) for n, a, b in segments)[:3]
            d0 = ds[0][0]
            ws = [(math.exp(-(d - d0) / FALLBACK_BLEND * 3.0), n) for d, n in ds if d - d0 < FALLBACK_BLEND]
            total = sum(w for w, _ in ws)
            for w, n in ws:
                groups[n].add([v.index], w / total, 'REPLACE')
        if not any(m.type == 'ARMATURE' for m in mesh.modifiers):
            mesh.parent = arm
            mesh.matrix_parent_inverse = arm.matrix_world.inverted()
            mesh.modifiers.new("Armature", 'ARMATURE').object = arm
    for img in bpy.data.images:
        if not img.packed_file:
            try:
                img.pack()
            except Exception:
                pass
    bpy.ops.wm.save_as_mainfile(filepath=out)
    print(f"saved {out} ({method} weights)")


for rank in sys.argv[sys.argv.index('--') + 1:]:
    rig(rank.upper())
