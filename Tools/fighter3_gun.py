# AQUASTAR's blaster for the Blender render scripts (fighter3_arena_frames.py, fighter3_menu_frames.py): a small
# sci-fi pistol, built here from a few boxes and a tube, held in her right hand in every frame she is rendered in.
# Her model has no gun of its own, and her hands are closed fists; the grip sits inside the right fist and the
# barrel points out of its front, the way the Mixamo pistol clips hold a gun (thumb up, palm facing inward).
# It is not parented: Blaster.sync() puts it where her hand is, and the render scripts call that just before
# every render, so it follows every clip, blend and turn. Blaster.muzzle() is the barrel's tip (where her bullet
# leaves in the game).
import bpy, bmesh, math
from mathutils import Matrix, Vector

HAND = 'mixamorig:RightHand'
KNUCKLE = 'mixamorig:RightHandIndex1'       # where the fingers start: the hand points from its wrist to here
THUMB = 'mixamorig:RightHandThumb1'         # the thumb side of the hand is the pistol's top
GRIP_AT = 0.5                               # the grip's centre: this far from her wrist to her knuckles
GRIP_SIDE = 0.005                           # ... and this far toward the palm
MUZZLE = Vector((0.245, 0.0, 0.07))         # the barrel's tip, in the pistol's own axes

# The pistol's own axes: x = the way it points, y = to its left, z = up. Origin = the middle of the grip.
METAL, GRIP, GLOW = 0, 1, 2


def box(centre, size, mat, tilt=0.0):
    rot = Matrix.Rotation(math.radians(tilt), 3, 'Y')
    verts = [rot @ Vector((x * size[0], y * size[1], z * size[2])) + Vector(centre)
             for x in (-.5, .5) for y in (-.5, .5) for z in (-.5, .5)]
    return verts, [(0, 1, 3, 2), (4, 6, 7, 5), (0, 4, 5, 1), (2, 3, 7, 6), (0, 2, 6, 4), (1, 5, 7, 3)], mat


def tube(x0, x1, yz, radius, mat, sides=16):
    ring = [(yz[0] + math.cos(math.tau * i / sides) * radius, yz[1] + math.sin(math.tau * i / sides) * radius)
            for i in range(sides)]
    verts = [Vector((x, y, z)) for x in (x0, x1) for y, z in ring]
    faces = [(i, (i + 1) % sides, sides + (i + 1) % sides, sides + i) for i in range(sides)]
    return verts, faces + [tuple(range(sides)), tuple(range(sides, 2 * sides))], mat


PARTS = [box((0.0, 0.0, -0.005), (0.036, 0.032, 0.12), GRIP, tilt=12),          # grip, raked back
         box((0.085, 0.0, 0.072), (0.20, 0.036, 0.042), METAL),                  # slide
         box((0.105, 0.0, 0.040), (0.12, 0.03, 0.018), METAL),                   # frame under the slide
         box((0.17, 0.0, 0.1), (0.012, 0.006, 0.008), GRIP),                     # sight
         tube(0.18, 0.245, (0.0, 0.07), 0.011, METAL),                           # barrel
         tube(0.236, 0.246, (0.0, 0.07), 0.0125, GLOW),                          # glowing muzzle ring
         box((0.09, 0.0185, 0.074), (0.12, 0.004, 0.012), GLOW),                 # glowing strips on both sides
         box((0.09, -0.0185, 0.074), (0.12, 0.004, 0.012), GLOW)]


def material(name, colour, metallic=0.0, roughness=0.5, glow=0.0):
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    bsdf = mat.node_tree.nodes['Principled BSDF']
    bsdf.inputs['Base Color'].default_value = colour
    bsdf.inputs['Metallic'].default_value = metallic
    bsdf.inputs['Roughness'].default_value = roughness
    if glow:
        bsdf.inputs['Emission Color'].default_value = colour
        bsdf.inputs['Emission Strength'].default_value = glow
    return mat


def build():
    verts, faces, mats = [], [], []
    for v, f, m in PARTS:
        faces += [tuple(i + len(verts) for i in face) for face in f]
        mats += [m] * len(f)
        verts += v
    mesh = bpy.data.meshes.new("Blaster")
    mesh.from_pydata(verts, [], faces)
    mesh.update()
    bm = bmesh.new()
    bm.from_mesh(mesh)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)       # (every box and tube outward)
    bm.to_mesh(mesh)
    bm.free()
    for p, m in zip(mesh.polygons, mats):
        p.material_index = m
    for mat in (material("Blaster metal", (0.10, 0.11, 0.14, 1), 0.85, 0.35),
                material("Blaster grip", (0.03, 0.03, 0.04, 1), 0.1, 0.6),
                material("Blaster glow", (0.1, 0.9, 1.0, 1), 0.0, 0.4, glow=5.0)):
        mesh.materials.append(mat)
    obj = bpy.data.objects.new("Blaster", mesh)
    bpy.context.scene.collection.objects.link(obj)
    return obj


class Blaster:
    def __init__(self, arm):
        self.arm = arm
        bones = arm.data.bones
        hand = bones[HAND]
        wrist = hand.head_local
        along = (bones[KNUCKLE].head_local - wrist)
        forward = along.normalized()
        thumb = bones[THUMB].head_local - wrist
        up = (thumb - forward * thumb.dot(forward)).normalized()          # the thumb side, square to the hand
        left = up.cross(forward)                                          # = the palm's side
        grip = wrist + along * GRIP_AT + left * GRIP_SIDE
        rest = Matrix.Translation(grip) @ Matrix((forward, left, up)).transposed().to_4x4()
        self.local = hand.matrix_local.inverted() @ rest                  # the pistol in the hand bone's own frame
        self.obj = build()

    def world(self):
        bpy.context.view_layer.update()
        return self.arm.matrix_world @ self.arm.pose.bones[HAND].matrix @ self.local

    def sync(self):
        """Puts the pistol in her hand, wherever the pose has it now."""
        self.obj.matrix_world = self.world()

    def muzzle(self):
        """The barrel's tip, in world space."""
        return self.world() @ MUZZLE
