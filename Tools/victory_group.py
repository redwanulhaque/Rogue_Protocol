"""Renders the fighters for the victory title card (VictoryGroup.png) from their game models, posed in the throne room:
SENTRY on the throne, AQUASTAR with her pistol up, SOUL leaning on a pillar, LANKYLEGS standing, VOID CAESAR beaten.

Each is posed from the rest pose by pointing bones in world space (see POSES), facing the camera: x = screen right,
-y = toward the viewer, z = up (so a fighter's left is the screen's right). Writes <out_dir>/<NAME>.png (transparent)
and <NAME>.json (the pixel position of its anchor and the pixels per metre); then:
    python Tools/make_victory_group.py <out_dir>
Run with Blender, once per fighter:
    blender -b --factory-startup -P Tools/victory_group.py -- <out_dir> <NAME> [test]
"""
import json
import math
import os
import sys

import bpy
from bpy_extras.object_utils import world_to_camera_view
from mathutils import Matrix, Vector

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(HERE)
SOURCE = os.path.join(ROOT, "SourceArt")
sys.path.insert(0, HERE)
sys.dont_write_bytecode = True

args = sys.argv[sys.argv.index('--') + 1:]
out_dir, NAME = args[0], args[1].upper()
test = 'test' in args
os.makedirs(out_dir, exist_ok=True)


# ---------------------------------------------------------------- the models

def import_fbx(*path):
    before = set(bpy.data.objects)
    bpy.ops.import_scene.fbx(filepath=os.path.join(SOURCE, *path))
    return [o for o in bpy.data.objects if o not in before]


def take_materials(*path):
    """The textured model's materials by part name (its own copy of the mesh is dropped)."""
    out = {}
    for o in import_fbx(*path):
        if o.type == 'MESH':
            out[o.name.split('.0')[0]] = [s.material for s in o.material_slots]
        bpy.data.objects.remove(o)
    return out


def dress(objs, materials):
    for m in (o for o in objs if o.type == 'MESH'):
        mats = materials.get(m.name.split('.0')[0]) or next(iter(materials.values()))
        m.data.materials.clear()
        for mat in mats:
            m.data.materials.append(mat)


def load():
    if NAME in ("LANKYLEGS", "CAESAR"):
        path, rig = {"LANKYLEGS": (("Fighter2", "lankylegs_rigged.blend"), "LankyLegsRig"),
                     "CAESAR": (("Enemies", "GENERAL", "general_rigged.blend"), "GeneralRig")}[NAME]
        bpy.ops.wm.open_mainfile(filepath=os.path.join(SOURCE, *path))
        return bpy.data.objects[rig], None
    bpy.ops.wm.read_factory_settings(use_empty=True)
    gun = None
    if NAME == "SENTRY":
        mats = take_materials("Fighter1", "superhero_fixed.fbx")
        objs = import_fbx("Fighter1", "Ready Idle.fbx")
        dress(objs, mats)
    elif NAME == "SOUL":
        mats = take_materials("Fighter3", "soul_textured.fbx")
        objs = import_fbx("Fighter3", "soul_rigged.fbx")
        dress(objs, mats)
    else:
        import fighter4_body
        objs = import_fbx("Fighter4", "AquaStar.fbx")
        fighter4_body.prepare(objs)
    arm = next(o for o in objs if o.type == 'ARMATURE')
    if NAME != "AQUASTAR":
        arm.scale = (1, 1, 1)                    # the Mixamo exports are at 1/100 scale
    else:
        import fighter4_gun
        gun = fighter4_gun.Blaster(arm)
    return arm, gun


arm, GUN = load()
sc = bpy.context.scene
if NAME in ("SOUL", "AQUASTAR"):                 # low-poly: smooth the facets that show this large
    for o in bpy.data.objects:
        if o.type == 'MESH' and o.name != "Blaster":
            o.data.shade_smooth()
if arm.animation_data:
    arm.animation_data.action = None
for pb in arm.pose.bones:
    pb.matrix_basis = Matrix()
arm.location = Vector()
bpy.context.view_layer.update()


# ---------------------------------------------------------------- posing

def B(n):
    return arm.pose.bones['mixamorig:' + n]


def at(n, tail=False):
    return arm.matrix_world @ (B(n).tail if tail else B(n).head)


def rotate(n, axis, angle):
    """Turns a bone (and what hangs on it) about a world axis through its head; angle in radians."""
    pb, M = B(n), arm.matrix_world
    head = M @ pb.head
    R = Matrix.Translation(head) @ Matrix.Rotation(angle, 4, Vector(axis)) @ Matrix.Translation(-head)
    pb.matrix = M.inverted() @ R @ M @ pb.matrix
    bpy.context.view_layer.update()


def turn(n, axis, degrees):
    rotate(n, {'x': (1, 0, 0), 'y': (0, 1, 0), 'z': (0, 0, 1)}[axis], math.radians(degrees))


def along(n, to):
    """The bone's direction: from its head to the next joint's."""
    return (at(to) - at(n)).normalized()


def aim(n, to, direction):
    cur, d = along(n, to), Vector(direction).normalized()
    axis = cur.cross(d)
    if axis.length > 1e-6:
        rotate(n, axis.normalized(), cur.angle(d))


# Which way each limb's hinge points in the rest pose (facing the viewer, arms out, palms down).
HINGE = {"LeftUpLeg": (1, 0, 0), "RightUpLeg": (1, 0, 0), "LeftArm": (0, 0, -1), "RightArm": (0, 0, 1)}
HINGE_LOCAL = {n: (arm.matrix_world @ B(n).matrix).to_3x3().inverted() @ Vector(v) for n, v in HINGE.items()}


def limb(upper, lower, end, d_upper, d_lower):
    """Points a two-bone limb, rolling the upper bone so that the elbow or knee bends the way it can."""
    aim(upper, lower, d_upper)
    d1, d2 = Vector(d_upper).normalized(), Vector(d_lower).normalized()
    want = d1.cross(d2)
    if want.length > 0.05:
        now = (arm.matrix_world @ B(upper).matrix).to_3x3() @ HINGE_LOCAL[upper]
        now -= d1 * now.dot(d1)
        want -= d1 * want.dot(d1)
        a = now.angle(want)
        rotate(upper, d1, a if now.cross(want).dot(d1) > 0 else -a)
    aim(lower, end, d_lower)


def arm_(side, upper, fore, hand=None, roll=0.0):
    limb(side + "Arm", side + "ForeArm", side + "Hand", upper, fore)
    if roll:
        rotate(side + "Hand", along(side + "ForeArm", side + "Hand"), math.radians(roll))
    if hand:
        cur, d = (at(side + "Hand", True) - at(side + "Hand")).normalized(), Vector(hand).normalized()
        axis = cur.cross(d)
        if axis.length > 1e-6:
            rotate(side + "Hand", axis.normalized(), cur.angle(d))


def leg(side, thigh, shin, toes=None):
    limb(side + "UpLeg", side + "Leg", side + "Foot", thigh, shin)
    if toes:
        aim(side + "Foot", side + "ToeBase", toes)


def curl(side, degrees, skip=()):
    """Closes the fingers (about the knuckle line, toward the palm)."""
    for f in ("Index", "Middle", "Ring", "Pinky"):
        if f in skip:
            continue
        for j in (1, 2, 3):
            name = f"{side}Hand{f}{j}"
            if 'mixamorig:' + name in arm.pose.bones:
                B(name).rotation_mode = 'QUATERNION'
                B(name).rotation_quaternion = Matrix.Rotation(math.radians(degrees), 4, 'X').to_quaternion()
    bpy.context.view_layer.update()


FOOT_REST = {s: (arm.matrix_world @ B(s + "Foot").matrix).to_quaternion() for s in ("Left", "Right")}


def flat(side, yaw, pitch=0.0):
    """Stands a foot flat on the floor, its toes turned out by yaw degrees (pitch: toes down, heel up)."""
    want = (Matrix.Rotation(math.radians(yaw), 4, 'Z') @ Matrix.Rotation(math.radians(pitch), 4, 'X')).to_quaternion() @ FOOT_REST[side]
    pb, M = B(side + "Foot"), arm.matrix_world
    head = M @ pb.head
    size = (M @ pb.matrix).to_scale()
    pb.matrix = M.inverted() @ Matrix.LocRotScale(head, want, size)
    bpy.context.view_layer.update()


def pillar():
    """The post SOUL leans on, under his left forearm."""
    elbow, wrist = at("LeftForeArm"), at("LeftHand")
    floor = min(at(s + "ToeBase").z for s in ("Left", "Right")) - 0.03
    top, x, y = min(elbow.z, wrist.z) - 0.055, (elbow.x + wrist.x) / 2 + 0.07, wrist.y + 0.19

    def part(size, centre, colour, metallic, roughness, glow=0.0):
        bpy.ops.mesh.primitive_cube_add(size=1, location=centre)
        o = bpy.context.object
        o.scale = size
        bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
        b = o.modifiers.new("Bevel", 'BEVEL'); b.width = 0.012; b.segments = 2
        m = bpy.data.materials.new("Pillar"); m.use_nodes = True
        n = m.node_tree.nodes['Principled BSDF']
        n.inputs['Base Color'].default_value = colour
        n.inputs['Metallic'].default_value, n.inputs['Roughness'].default_value = metallic, roughness
        if glow:
            n.inputs['Emission Color'].default_value, n.inputs['Emission Strength'].default_value = colour, glow
        o.data.materials.append(m)

    dark, edge = (0.035, 0.04, 0.055, 1), (0.09, 0.10, 0.13, 1)
    h = top - floor
    part((0.30, 0.30, h - 0.14), (x, y, floor + (h - 0.14) / 2 + 0.07), dark, 0.6, 0.45)
    part((0.37, 0.37, 0.07), (x, y, top - 0.035), edge, 0.7, 0.4)
    part((0.33, 0.33, 0.03), (x, y, top - 0.10), edge, 0.7, 0.4)
    part((0.38, 0.38, 0.09), (x, y, floor + 0.045), edge, 0.7, 0.4)
    for dx in (-0.115, 0.115):
        part((0.03, 0.02, h - 0.26), (x + dx, y - 0.152, floor + h / 2 - 0.02), edge, 0.7, 0.4)
    part((0.022, 0.02, h * 0.42), (x, y - 0.152, floor + h * 0.52), (0.1, 0.85, 1.0, 1), 0.0, 0.4, 6.0)


# ---------------------------------------------------------------- the poses

def sentry():
    turn("Hips", 'x', -8)
    turn("Hips", 'z', 6)
    turn("Neck", 'x', 10)
    leg("Right", (-0.35, -0.9, -0.12), (-0.05, -0.12, -1), (-0.25, -1, -0.12))
    leg("Left", (0.62, -0.65, 0.38), (0.62, -0.2, -0.75), (0.75, -0.6, -0.05))
    arm_("Left", (0.72, -0.3, -0.5), (0.35, -0.85, -0.12), (0.35, -0.6, -0.7))
    arm_("Right", (-0.55, 0.0, -0.85), (0.62, -0.7, -0.22), (0.8, -0.4, -0.3))
    curl("Left", 25); curl("Right", 30)


def aquastar():
    turn("Hips", 'z', 12)
    turn("Hips", 'y', 3)
    turn("Spine1", 'y', -5)
    turn("Head", 'z', -8); turn("Head", 'y', 6)
    leg("Right", (-0.16, -0.06, -1), (-0.05, 0.1, -1)); flat("Right", -22)
    leg("Left", (0.12, -0.02, -1), (0.1, 0.06, -1)); flat("Left", 28)
    arm_("Right", (-0.6, -0.15, -0.75), (-0.12, -0.5, 0.9), (-0.45, -0.2, 0.9))
    arm_("Left", (0.32, 0.05, -0.95), (0.1, -0.22, -1))
    curl("Right", 70, skip=("Index",)); curl("Left", 30)


def soul():
    turn("Hips", 'z', 8)
    turn("Hips", 'y', 5)
    turn("Spine1", 'y', 5)
    turn("Head", 'x', -8); turn("Head", 'z', -20)
    leg("Left", (-0.02, -0.03, -1), (-0.04, 0.08, -1)); flat("Left", 16)
    leg("Right", (-0.3, -0.42, -1), (0.12, 0.42, -1)); flat("Right", -24, 22)
    arm_("Left", (0.75, -0.1, -0.5), (0.45, -0.85, -0.02), (0.1, -0.6, -0.75))
    arm_("Right", (-0.45, 0.3, -0.85), (0.4, -0.55, -0.7), (0.4, -0.3, -0.85))
    curl("Left", 22); curl("Right", 45)
    pillar()


def lankylegs():
    turn("Hips", 'z', -14)
    turn("Head", 'z', 16)
    leg("Right", (-0.18, -0.1, -1), (-0.1, 0.1, -1))
    leg("Left", (0.2, 0.0, -1), (0.16, 0.12, -1))
    arm_("Right", (-0.3, 0.05, -1), (-0.08, -0.22, -1))
    arm_("Left", (0.32, 0.08, -1), (0.12, -0.18, -1))
    curl("Left", 20); curl("Right", 20)


def caesar():
    turn("Hips", 'z', -58)
    rotate("Hips", Vector((-0.53, 0.85, 0)).normalized(), math.radians(48))
    turn("Spine1", 'z', 14)
    rotate("Neck", Vector((-0.53, 0.85, 0)).normalized(), math.radians(-22))
    turn("Head", 'z', 42); turn("Head", 'x', 10)
    leg("Left", (-0.85, -0.42, -0.02), (-0.9, -0.35, -0.1), (-0.5, -0.5, 0.7))
    leg("Right", (-0.75, 0.05, 0.5), (-0.72, -0.15, -0.65), (-0.95, -0.2, -0.15))
    arm_("Left", (0.5, 0.0, -0.8), (-0.05, -0.5, -0.75), (0.3, -0.9, -0.05))
    arm_("Right", (-0.1, 0.35, -0.9), (-0.6, -0.55, 0.0))
    curl("Right", 35)


POSES = {"SENTRY": sentry, "AQUASTAR": aquastar, "SOUL": soul, "LANKYLEGS": lankylegs, "CAESAR": caesar}
POSES[NAME]()
if GUN:
    GUN.sync()

# ---------------------------------------------------------------- camera, light, render

ANCHOR = {"SENTRY": "Hips", "CAESAR": "Hips"}


def anchor():
    if NAME in ANCHOR:
        return at("Hips")
    p = (at("LeftToeBase") + at("RightToeBase")) / 2
    p.z = min(at(s + "ToeBase").z for s in ("Left", "Right"))
    return p


try:
    sc.render.engine = 'BLENDER_EEVEE'
except TypeError:
    sc.render.engine = 'BLENDER_EEVEE_NEXT'
for o in list(bpy.data.objects):
    if o.type in ('LIGHT', 'CAMERA'):
        bpy.data.objects.remove(o)
SIZE, ORTHO = (700 if test else 2400), 3.0
sc.render.film_transparent = True
sc.render.resolution_x = sc.render.resolution_y = SIZE
sc.render.resolution_percentage = 100
sc.render.filter_size = 0.9
sc.eevee.taa_render_samples = 16 if test else 64
sc.view_settings.view_transform = 'Standard'
w = bpy.data.worlds.new("w")
sc.world = w
w.use_nodes = True
metal = NAME == "LANKYLEGS"                      # polished metal mostly shows its surroundings: light them more
bg = w.node_tree.nodes['Background']
bg.inputs[0].default_value = (0.26, 0.31, 0.40, 1) if metal else (0.10, 0.12, 0.19, 1)
bg.inputs[1].default_value = 0.9


def sun(energy, colour, frm):
    """A sun shining from the direction frm toward the fighter."""
    l = bpy.data.objects.new("L", bpy.data.lights.new("L", 'SUN'))
    l.data.energy, l.data.color, l.data.angle = energy, colour, math.radians(8)
    l.rotation_euler = Vector(frm).to_track_quat('Z', 'Y').to_euler()
    sc.collection.objects.link(l)


sun(2.4, (0.88, 0.94, 1.0), (-0.5, -1.0, 1.1))   # key: cool, from the front left
sun(3.2, (0.25, 0.80, 1.0), (-0.9, 0.9, 0.9))    # the window's cyan behind
sun(2.4, (1.0, 0.25, 0.65), (1.1, 0.7, 0.5))     # neon pink on the other edge
cam = bpy.data.objects.new("C", bpy.data.cameras.new("C"))
sc.collection.objects.link(cam)
sc.camera = cam
cam.data.type, cam.data.ortho_scale = 'ORTHO', ORTHO
PITCH = math.radians(9)                          # looking slightly down, as the throne room's picture does
height = 0.2 if NAME == "CAESAR" else 0.3 if NAME == "SENTRY" else 1.15
look = anchor() + Vector((0, 0, height))
cam.location = look + Vector((0, -math.cos(PITCH), math.sin(PITCH))) * 8
cam.rotation_euler = (math.pi / 2 - PITCH, 0, 0)
bpy.context.view_layer.update()

p = world_to_camera_view(sc, cam, anchor())
with open(os.path.join(out_dir, NAME + ".json"), "w") as fh:
    json.dump({"anchor": [p.x * SIZE, (1 - p.y) * SIZE], "pxPerMetre": SIZE / ORTHO}, fh)
sc.render.filepath = os.path.join(out_dir, NAME + ".png")
bpy.ops.render.render(write_still=True)
