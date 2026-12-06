"""Rigs ELECTRO (the campaign's SOLDIER, stage 2) in Blender, so Mixamo clips play on him.

His model (Assets/Art/Campaign/Stages/Stage_2_SOLDIER/electrowingsuit.fbx) comes without a skeleton: a T-posed,
textured wing-suit soldier, one mesh with the wings on his back. build() gives him a Mixamo skeleton:
  - the bones and their orientations (rolls) are GRUNT's Mixamo rig (Stage_1_GRUNT/Ninja Idle.fbx), so every
    Mixamo clip plays on it as it does on GRUNT;
  - each joint is moved to ELECTRO's body, measured from cross-sections of his mesh (spine and head centres, the
    arm's line, leg centres at hip / knee / ankle height, the foot);
  - the mesh is skinned with Blender's automatic weights, then the wings (behind his back, above his shoulders and
    behind his arms) are fixed rigidly to the upper back (Spine2), so they ride along without bending.
Used by Tools/electro_enemy_frames.py. Run alone to check the fit:
  blender -b --factory-startup -P Tools/electro_rig.py -- <out_dir>     (renders his rest pose, front and side, and writes the joints to joints.txt)
"""
import os
import sys

import bpy
from mathutils import Vector

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
STAGE_DIR = os.path.join(ROOT, "Assets", "Art", "Campaign", "Stages", "Stage_2_SOLDIER")
MODEL = os.path.join(STAGE_DIR, "electrowingsuit.fbx")
TEMPLATE = os.path.join(ROOT, "Assets", "Art", "Campaign", "Stages", "Stage_1_GRUNT", "Ninja Idle.fbx")
P = "mixamorig:"

# Joint heights (m) on his 2.02 m body, read off his mesh: the belt is at 1.12, the knee pads at 0.58, the arms
# straight out at 1.46, the chin at 1.60.
HIPS_Z, SPINE_Z, SPINE1_Z, SPINE2_Z, NECK_Z, HEAD_Z, TOP_Z = 1.00, 1.10, 1.23, 1.37, 1.55, 1.64, 2.02
UPLEG_Z, KNEE_Z, ANKLE_Z = 0.93, 0.53, 0.11
ARM_X, ELBOW_X, WRIST_X, SHOULDER_X = 0.21, 0.46, 0.70, 0.05


def _import(path):
    before = set(bpy.data.objects)
    bpy.ops.import_scene.fbx(filepath=path)
    return [o for o in bpy.data.objects if o not in before]


def _wing(p):
    """Wing vertices: behind his back, or out to the sides above his shoulders, or behind his arms."""
    behind = p.y > 0.11
    above = p.z > 1.585 and abs(p.x) > 0.24
    behind_arm = p.y > 0.0 and abs(p.x) > 0.24 and p.z > 1.0
    return behind or above or behind_arm


def _centre(points):
    n = len(points)
    return sum(points, Vector()) / n if n else None


def build():
    """Imports ELECTRO and returns (armature, meshes): rigged, in his rest T-pose, armature at scale 1."""
    body = _import(MODEL)
    meshes = [o for o in body if o.type == 'MESH']
    mesh = meshes[0]
    pts = [mesh.matrix_world @ v.co for v in mesh.data.vertices]
    core = [p for p in pts if not _wing(p)]

    def slice_z(z, pred=lambda p: True, half=0.02):
        return [p for p in core if abs(p.z - z) < half and pred(p)]

    def torso_centre(z):
        s = slice_z(z, lambda p: abs(p.x) < 0.2)
        y0, y1 = min(p.y for p in s), max(p.y for p in s)
        return Vector((0.0, y0 + 0.6 * (y1 - y0), z))          # the spine runs nearer the back

    def leg_centre(z, side):
        s = slice_z(z, lambda p: side * p.x > 0.02 and abs(p.x) < 0.3)
        c = _centre(s)
        return Vector((c.x, c.y, z))

    def arm_line(x, side):
        s = [p for p in core if abs(side * p.x - x) < 0.02 and 1.3 < p.z < 1.62 and side * p.x > 0]
        c = _centre(s)
        return Vector((side * x, c.y, c.z))

    tmpl = _import(TEMPLATE)
    arm = [o for o in tmpl if o.type == 'ARMATURE'][0]
    for o in tmpl:
        if o is not arm:
            bpy.data.objects.remove(o)
    arm.scale = (1, 1, 1)
    arm.animation_data_clear()
    for pb in arm.pose.bones:                  # the template keeps its idle's last pose: back to the rest pose
        pb.location = Vector()
        pb.rotation_quaternion = (1.0, 0.0, 0.0, 0.0)
        pb.rotation_euler = (0.0, 0.0, 0.0)
        pb.scale = (1.0, 1.0, 1.0)
    arm.name = "ElectroRig"
    bpy.context.view_layer.update()
    inv = arm.matrix_world.inverted()

    # Where each joint goes (world, metres).
    J = {}
    J["Hips"] = torso_centre(HIPS_Z)
    J["Spine"] = torso_centre(SPINE_Z)
    J["Spine1"] = torso_centre(SPINE1_Z)
    J["Spine2"] = torso_centre(SPINE2_Z)
    J["Neck"] = torso_centre(NECK_Z)
    head = _centre(slice_z(1.80, lambda p: abs(p.x) < 0.2))
    J["Head"] = Vector((0.0, head.y, HEAD_Z))
    J["HeadTop_End"] = Vector((0.0, head.y, TOP_Z))
    J["HeadTop_End.tail"] = Vector((0.0, head.y, TOP_Z + 0.2))
    toe_y = min(p.y for p in slice_z(0.02, half=0.02))
    for side, s in (("Left", 1), ("Right", -1)):
        J[side + "Shoulder"] = Vector((s * SHOULDER_X, J["Spine2"].y, 1.50))
        J[side + "Arm"] = arm_line(ARM_X, s)
        J[side + "ForeArm"] = arm_line(ELBOW_X, s)
        J[side + "Hand"] = arm_line(WRIST_X, s)
        J[side + "UpLeg"] = leg_centre(UPLEG_Z, s)
        J[side + "Leg"] = leg_centre(KNEE_Z, s)
        ankle = leg_centre(ANKLE_Z, s)
        J[side + "Foot"] = ankle
        J[side + "ToeBase"] = Vector((ankle.x * 1.08, ankle.y + 0.55 * (toe_y - ankle.y), 0.03))
        J[side + "Toe_End"] = Vector((ankle.x * 1.12, toe_y + 0.02, 0.02))
        J[side + "Toe_End.tail"] = Vector((ankle.x * 1.14, toe_y - 0.04, 0.02))

    bpy.context.view_layer.objects.active = arm
    for o in bpy.context.selected_objects:
        o.select_set(False)
    arm.select_set(True)
    bpy.ops.object.mode_set(mode='EDIT')
    eb = arm.data.edit_bones
    # Each bone keeps GRUNT's direction and roll: the clips' rotations are measured from those, so they pose him as
    # they pose GRUNT. Only the joints move (and the bones' lengths follow, so each still reaches its child).
    old = {b.name: (b.head.copy(), b.tail.copy(), b.roll) for b in eb}
    hand_old = {s: eb[P + s + "Hand"].head.copy() for s in ("Left", "Right")}
    for b in eb:
        b.use_connect = False
    for b in eb:
        n = b.name[len(P):]
        if n in J:
            b.head = inv @ J[n]
    for s in ("Left", "Right"):                  # the fingers ride along with the wrist
        shift = eb[P + s + "Hand"].head - hand_old[s]
        for b in eb:
            n = b.name[len(P):]
            if n.startswith(s + "Hand") and n != s + "Hand":
                b.head = old[b.name][0] + shift
    for b in eb:
        h0, t0, roll = old[b.name]
        v = t0 - h0
        kids = [c for c in b.children if c.name[len(P):] in J]
        length = (kids[0].head - b.head).length if len(kids) == 1 else v.length
        b.tail = b.head + v.normalized() * max(length, 0.01)
        b.roll = roll
    bpy.ops.object.mode_set(mode='OBJECT')

    # Skin: automatic weights, then the wings rigidly on the upper back.
    for o in bpy.context.selected_objects:
        o.select_set(False)
    for m in meshes:
        m.select_set(True)
    arm.select_set(True)
    bpy.context.view_layer.objects.active = arm
    bpy.ops.object.parent_set(type='ARMATURE_AUTO')
    for m in meshes:
        groups = {g.name: g for g in m.vertex_groups}
        back = groups.get(P + "Spine2") or m.vertex_groups.new(name=P + "Spine2")
        wing = [v.index for v in m.data.vertices if _wing(m.matrix_world @ v.co)]
        for g in m.vertex_groups:
            if g is not back:
                g.remove(wing)
        back.add(wing, 1.0, 'REPLACE')
        unweighted = [v.index for v in m.data.vertices if not v.groups]
        if unweighted:
            print(f"electro_rig: {len(unweighted)} vertices had no weight: put on Spine2")
            back.add(unweighted, 1.0, 'REPLACE')
        print(f"electro_rig: {len(wing)} wing vertices on Spine2 of {len(m.data.vertices)}")
    bpy.context.view_layer.update()
    return arm, meshes


if __name__ == "__main__":
    import math
    out = sys.argv[sys.argv.index('--') + 1]
    bpy.ops.wm.read_factory_settings(use_empty=True)
    arm, meshes = build()
    sc = bpy.context.scene
    sc.render.engine = 'BLENDER_EEVEE'; sc.render.film_transparent = True
    sc.render.resolution_x, sc.render.resolution_y = 1200, 1000
    cam = bpy.data.objects.new("C", bpy.data.cameras.new("C")); sc.collection.objects.link(cam); sc.camera = cam
    cam.data.type = 'ORTHO'; cam.data.ortho_scale = 2.6
    l = bpy.data.objects.new("L", bpy.data.lights.new("L", 'SUN')); l.data.energy = 3; sc.collection.objects.link(l)
    for name, a in (("front", 0), ("side", 90)):
        r = math.radians(a)
        cam.location = Vector((math.sin(r) * 6, -math.cos(r) * 6, 1.05)); cam.rotation_euler = (math.radians(90), 0, r)
        sc.render.filepath = os.path.join(out, f"rig_{name}.png"); bpy.ops.render.render(write_still=True)
    with open(os.path.join(out, "joints.txt"), "w") as fh:
        for b in arm.data.bones:
            fh.write(f"{b.name} {tuple(round(v, 3) for v in arm.matrix_world @ b.head_local)}\n")
