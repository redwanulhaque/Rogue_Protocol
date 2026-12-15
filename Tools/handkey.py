# Hand-keyed Mixamo-rig animation for a campaign enemy: poses a rigged model (Tools/rig_enemy.py) by *directions*,
# so no bone axes need guessing. Used by Tools/enemy_frames.py (load_clip) for moves with no Mixamo clip, e.g. VOID
# CAESAR's Psycho Crusher and Scissor Kick (Tools/general_moves.py).
#
# Everything is in his side-view plane. He faces -Y (screen left in the render), so "forward" is -Y, up is +Z.
# An angle th is a limb direction in that plane: 0 = straight up, 90 = forward, 180 = straight down, 270 = back.
# A pose is a dict (see POSE_KEYS); poses are given at key frames and every frame between is interpolated here
# (angles by shortest path, positions linearly, eased), then keyed densely, so Blender's own interpolation of the
# quaternions never matters.
import bpy, math
from mathutils import Vector, Matrix

FWD = Vector((0.0, -1.0, 0.0))
UP = Vector((0.0, 0.0, 1.0))
SIDE = Vector((1.0, 0.0, 0.0))          # his left (the rest pose is a T-pose facing -Y)


def sag(th, lat=0.0):
    """A direction in the side-view plane (th degrees from straight up, toward forward), leaning lat toward his left."""
    t = math.radians(th)
    return (UP * math.cos(t) + FWD * math.sin(t) + SIDE * lat).normalized()


# bone (without 'mixamorig:') -> pose key holding its angle; lateral lean per side so both limbs show in a side view.
ANGLE_BONES = {
    "Hips": ("hips", 0.0), "Spine": ("spine", 0.0), "Spine1": ("spine", 0.0), "Spine2": ("spine", 0.0),
    "Neck": ("head", 0.0), "Head": ("head", 0.0),
    "LeftArm": ("lArm", 0.18), "LeftForeArm": ("lFore", 0.12),
    "RightArm": ("rArm", -0.18), "RightForeArm": ("rFore", -0.12),
    "LeftUpLeg": ("lThigh", 0.03), "LeftLeg": ("lShin", 0.03), "LeftFoot": ("lFoot", 0.0),
    "RightUpLeg": ("rThigh", -0.03), "RightLeg": ("rShin", -0.03), "RightFoot": ("rFoot", 0.0),
}
POSE_KEYS = ("hips", "spine", "head", "lArm", "lFore", "rArm", "rFore", "lThigh", "lShin", "lFoot", "rThigh",
             "rShin", "rFoot")


def _ease(t):
    t = min(1.0, max(0.0, t)); return t * t * (3 - 2 * t)


def _lerp_angle(a, b, t):
    d = (b - a + 180.0) % 360.0 - 180.0
    return a + d * t


def mix(pa, pb, t, raw):
    """t: eased fraction (positions, angles); raw: straight fraction (the roll, so a spin keeps a steady rate)."""
    out = {"pos": (pa["pos"][0] + (pb["pos"][0] - pa["pos"][0]) * t, pa["pos"][1] + (pb["pos"][1] - pa["pos"][1]) * t)}
    for k in POSE_KEYS:
        out[k] = _lerp_angle(pa[k], pb[k], t)
    # "flip": degrees the whole body is turned head-over-heels in the side-view plane (-360: one backflip);
    # "roll": degrees it is spun about its own long axis (a barrel roll). Both are plain numbers, not angles mod 360.
    out["flip"] = pa.get("flip", 0.0) + (pb.get("flip", 0.0) - pa.get("flip", 0.0)) * t
    out["roll"] = pa.get("roll", 0.0) + (pb.get("roll", 0.0) - pa.get("roll", 0.0)) * raw
    return out


def pose_at(keys, f):
    """keys: [(frame, pose), ...] sorted by frame. Eased between neighbours; held before the first / after the last."""
    if f <= keys[0][0]:
        return keys[0][1]
    for (f0, p0), (f1, p1) in zip(keys, keys[1:]):
        if f <= f1:
            raw = (f - f0) / float(f1 - f0)
            return mix(p0, p1, _ease(raw), raw)
    return keys[-1][1]


class Keyer:
    def __init__(self, arm):
        self.arm = arm
        self.M3 = arm.matrix_world.to_3x3().normalized()
        self.Minv = arm.matrix_world.inverted()
        self.bones = {}          # name -> (rest matrix (armature space), head, tail)
        for b in arm.data.bones:
            self.bones[b.name] = (b.matrix_local.copy(), b.head_local.copy(), b.tail_local.copy(), b.parent.name if b.parent else None)
        self.order = []
        def visit(n):
            self.order.append(n)
            for c in arm.data.bones[n].children:
                visit(c.name)
        for b in arm.data.bones:
            if b.parent is None:
                visit(b.name)

    def dir_a(self, world_dir):
        return (self.M3.inverted() @ world_dir).normalized()

    def solve(self, pose):
        """The pose as {bone: (location, rotation_quaternion)} in each pose bone's own space."""
        hips_w = Vector((0.0, -pose["pos"][0], pose["pos"][1]))            # (forward metres, height) -> world
        hips_a = self.Minv @ hips_w
        flip = pose.get("flip", 0.0)
        roll = pose.get("roll", 0.0)
        axis = self.dir_a(sag(pose["spine"] + flip))
        Rroll = Matrix.Rotation(math.radians(roll), 3, axis)
        R = {}               # bone -> rotation (3x3, armature space) away from the rest pose
        P = {}               # bone -> posed matrix (armature space)
        out = {}
        for n in self.order:
            rest, head, tail, par = self.bones[n]
            short = n.replace("mixamorig:", "")
            if short in ANGLE_BONES:
                key, lat = ANGLE_BONES[short]
                rd = (tail - head).normalized()
                R[n] = Rroll @ rd.rotation_difference(self.dir_a(sag(pose[key] + flip, lat))).to_matrix()
            else:
                R[n] = R[par] if par else Rroll
            if par is None:
                head_p = hips_a
            else:
                _, ph, _, _ = self.bones[par]
                head_p = P[par].translation + R[par] @ (head - ph)
            orient = rest.to_3x3()
            P[n] = Matrix.Translation(head_p) @ (R[n] @ orient).to_4x4()
            if par is None:
                basis = rest.inverted() @ P[n]
            else:
                basis = (P[par] @ self.bones[par][0].inverted() @ rest).inverted() @ P[n]
            loc, rot, _ = basis.decompose()
            out[n] = (loc, rot)
        return out


def build(arm, keys, name, steps=4):
    """keys: [(frame, pose)]. Returns an action keyed every 1/steps frame (linear), so fast spins sample cleanly."""
    kz = Keyer(arm)
    f0, f1 = keys[0][0], keys[-1][0]
    arm.animation_data_create()
    act = bpy.data.actions.new(name)
    arm.animation_data.action = act
    if hasattr(arm.animation_data, "action_slot") and getattr(act, "slots", None):
        arm.animation_data.action_slot = act.slots[0]
    for i in range(int((f1 - f0) * steps) + 1):
        f = f0 + i / float(steps)
        sol = kz.solve(pose_at(keys, f))
        for n, (loc, rot) in sol.items():
            pb = arm.pose.bones[n]
            pb.rotation_mode = 'QUATERNION'
            pb.location, pb.rotation_quaternion = loc, rot
            pb.keyframe_insert("location", frame=f)
            pb.keyframe_insert("rotation_quaternion", frame=f)
    for pb in arm.pose.bones:
        pb.location = (0, 0, 0); pb.rotation_quaternion = (1, 0, 0, 0)
    act = arm.animation_data.action
    arm.animation_data.action = None
    act.use_fake_user = True
    return act
