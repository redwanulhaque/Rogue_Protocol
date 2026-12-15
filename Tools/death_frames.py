"""Death_NN: a fighter falling over backward ("Dying Backwards", Assets/Art/Characters), for the campaign's KO.

Shared by Tools/fighter1..4_arena_frames.py: each runs it with its own body and helpers, when started as
    blender -b --factory-startup -P Tools/fighterN_arena_frames.py -- <raw_dir> death [test]
It blends from the fighter's stance into the clip, then plays the fall with ONE footing (the feet stay where they
are, the body travels back in the picture), and stops once he lies still (the game holds the last frame).
A lying body is much wider than a standing one, so the camera is widened for these frames only (same pixels per
metre); they are cropped on their own by Tools/make_death_frames.py, so the other frames keep their boxes.
Writes <raw_dir>/death.json: the feet point in render pixels, pxPerMetre, playback fps and frame count.
The campaign's enemies use it too, all with GRUNT's own clip (ZOMBIE_DEATH): GRUNT (Tools/grunt_enemy_frames.py
<raw_dir> death), ELECTRO (electro_enemy_frames.py) and the enemies of Tools/enemy_frames.py (VEKTOR, AEGIS, ...).
run() takes the clip, its frames and speed, and which way he falls on screen.
run_rise() renders the opposite, Rise_NN: VOID CAESAR getting back up for round 2 (Tools/enemy_frames.py GENERAL
<raw_dir> rise), from where the fall left him.
"""
import json
import math
import os

import bpy
from mathutils import Vector

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
CLIP = os.path.join(ROOT, "Assets", "Art", "Characters", "Dying Backwards.fbx")
CLIP_FPS = 30.0
FIRST, LAST = 14, 90            # clip frames: still standing (before the fall starts) .. lying still
SPEED = 1.25                    # x the clip's own speed (the fall reads better a little quicker)
PLAY_FPS = 30
# The campaign enemies' fall: GRUNT's Mixamo "Zombie Death", clip frames the hit .. lying still.
ZOMBIE_DEATH = dict(clip=os.path.join(ROOT, "Assets", "Art", "Campaign", "Stages", "Stage_1_GRUNT", "Zombie Death.fbx"),
                    first=1, last=68, speed=1.25)
# VOID CAESAR getting up between the rounds: Mixamo "Stand Up", from lying on his back (it lies still until about 44)
# to standing (from about 198 he only breathes).
STAND_UP = dict(clip=os.path.join(ROOT, "Assets", "Art", "Campaign", "Stages", "Stage_8_GENERAL", "Stand Up.fbx"),
                first=44, last=198, speed=1.2)
RISE_IN, RISE_OUT = 16, 12      # rendered frames blending from the fall's last pose, and into the stance
EASE_IN = 5                     # rendered frames blending from the stance into the clip
WIDE_ORTHO = 4.6                # metres the widened camera sees (the standard ones see 2.6 - 3.4)
BACK_SHIFT = 0.9                # metres the widened camera moves back (screen left): he falls that way


def _fcurves(action):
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


def _hips_rest(armature):
    return armature.data.bones['mixamorig:Hips'].head_local.length


def _load(arm, clip=CLIP):
    """The clip, its hip travel rescaled to this body (rotations carry over)."""
    before = set(bpy.data.objects)
    bpy.ops.import_scene.fbx(filepath=clip)
    objs = [o for o in bpy.data.objects if o not in before]
    theirs = [o for o in objs if o.type == 'ARMATURE'][0]
    act = theirs.animation_data.action
    act.use_fake_user = True
    k = _hips_rest(arm) / _hips_rest(theirs)
    for fc in _fcurves(act):
        if fc.data_path == 'pose.bones["mixamorig:Hips"].location':
            for kp in fc.keyframe_points:
                kp.co[1] *= k
                kp.handle_left[1] *= k
                kp.handle_right[1] *= k
    for o in objs:
        bpy.data.objects.remove(o)
    return act


def _skip(name):
    """Vertex groups (or objects) left out of the floor test: hair and the back of the head may flatten on it."""
    n = name.lower()
    return "hair" in n or n.endswith(":head") or n.endswith("headtop_end")


class _Floor:
    """Lifts a pose that would sink into the floor: lying down, these bodies are thicker than the clip's (and the
    floor is where the soles stand in the stance)."""

    def __init__(self, skip_verts=None):
        """skip_verts: {mesh name: vertex indices} also left out (ELECTRO's wings, which fold under him)."""
        self.parts = []
        for o in bpy.data.objects:
            if o.type != 'MESH' or o.hide_render or _skip(o.name):
                continue
            names = {vg.index: vg.name for vg in o.vertex_groups}
            skip = (skip_verts or {}).get(o.name, ())
            keep = []
            for v in o.data.vertices:
                if v.index in skip:
                    continue
                top = max(v.groups, key=lambda e: e.weight, default=None)
                if top is None or not _skip(names.get(top.group, "")):
                    keep.append(v.index)
            self.parts.append((o, keep))
        self.floor = None

    def lowest(self):
        deps = bpy.context.evaluated_depsgraph_get()
        low = 1e9
        for o, keep in self.parts:
            ev = o.evaluated_get(deps)
            me = ev.to_mesh()
            mw = ev.matrix_world
            verts = me.vertices
            for i in keep:
                if i < len(verts):
                    z = (mw @ verts[i].co).z
                    if z < low:
                        low = z
            ev.to_mesh_clear()
        return low

    def settle(self, arm):
        low = self.lowest()
        if self.floor is None:
            self.floor = low
        elif low < self.floor:
            arm.location.z += self.floor - low
            bpy.context.view_layer.update()


def run(g, test=False, clip=CLIP, first=FIRST, last=LAST, speed=SPEED, back=-1.0):
    """back: the screen direction he falls toward (-1: screen left, as the fighters, filmed facing right)."""
    arm, sc = g["arm"], g["sc"]
    set_frame, capture, apply_blend, pin_feet = g["set_frame"], g["capture"], g["apply_blend"], g["pin_feet"]
    out_dir, ACT = g["out_dir"], g["ACT"]
    ss = g["ss"]
    act = _load(arm, clip)
    px_per_m, res = _widen(g, test, back)

    def render(name):
        sc.render.filepath = os.path.join(out_dir, name + ".png")
        bpy.ops.render.render(write_still=True)

    s0 = int(ACT["stance"].frame_range[0])
    set_frame(ACT["stance"], s0); pin_feet(); stance, stance_loc = capture(), arm.location.copy()
    floor = _Floor(g.get("floor_skip")); floor.settle(arm)          # the stance's soles set the floor
    set_frame(act, first); pin_feet(); start, loc = capture(), arm.location.copy()

    frames = _samples(first, last, speed)
    if test:
        frames = frames[::6] + [float(last)]

    n = 0
    for i in range(EASE_IN):
        t = ss(i / EASE_IN)
        apply_blend(stance, start, t); arm.location = stance_loc.lerp(loc, t)
        bpy.context.view_layer.update(); floor.settle(arm); render(f"Death_{n:02d}"); n += 1
    for f in frames:
        set_frame(act, f); arm.location = loc; bpy.context.view_layer.update()
        floor.settle(arm); render(f"Death_{n:02d}"); n += 1

    _write_info(g, "death.json", px_per_m, res, n)
    print(f"death: {n} frames at {res}px")


def run_rise(g, test=False, clip=None, first=1, last=1, speed=1.0, back=-1.0, fall=None):
    """Getting back up after the fall: from the last pose of `fall` (run()'s clip and frames), through the stand-up
    clip, into the stance. Same camera as the fall, so the two sets join without a jump."""
    arm, sc = g["arm"], g["sc"]
    set_frame, capture, apply_blend, pin_feet = g["set_frame"], g["capture"], g["apply_blend"], g["pin_feet"]
    ACT, ss = g["ACT"], g["ss"]
    fall_act, act = _load(arm, fall["clip"]), _load(arm, clip)
    px_per_m, res = _widen(g, test, back)

    set_frame(ACT["stance"], int(ACT["stance"].frame_range[0])); pin_feet()
    stance, stance_loc = capture(), arm.location.copy()
    floor = _Floor(g.get("floor_skip")); floor.settle(arm)
    set_frame(fall_act, fall["first"]); pin_feet(); fall_loc = arm.location.copy()
    set_frame(fall_act, fall["last"]); lying = capture()
    set_frame(act, last); pin_feet(); end, loc = capture(), arm.location.copy()      # he ends standing on the spot

    n = 0

    def render():
        nonlocal n
        bpy.context.view_layer.update(); floor.settle(arm)
        if not test or n % 6 == 0:
            sc.render.filepath = os.path.join(g["out_dir"], f"Rise_{n:03d}.png")
            bpy.ops.render.render(write_still=True)
        n += 1

    # The clip is already moving while the fall's pose fades out of it, so he stirs rather than slides.
    for i, f in enumerate(_samples(first, last, speed)):
        set_frame(act, f)
        if i < RISE_IN:
            t = ss(i / RISE_IN)
            apply_blend(lying, capture(), t); arm.location = fall_loc.lerp(loc, t)
        else:
            arm.location = loc
        render()
    for i in range(1, RISE_OUT + 1):
        t = ss(i / RISE_OUT)
        apply_blend(end, stance, t); arm.location = loc.lerp(stance_loc, t)
        render()
    _write_info(g, "rise.json", px_per_m, res, n)
    print(f"rise: {n} frames at {res}px")


def _samples(first, last, speed):
    """The clip frames to render for PLAY_FPS at this speed."""
    frames, f = [], float(first)
    while f < last:
        frames.append(f)
        f += CLIP_FPS * speed / PLAY_FPS
    return frames + [float(last)]


def _widen(g, test, back):
    """Widens the camera, keeping its pixels per metre, and moves it back over where he lies. -> (px per metre, size)"""
    sc, cam = g["sc"], g["cam"]
    px_per_m = sc.render.resolution_x / cam.data.ortho_scale
    if test:
        px_per_m *= 0.5
    res = int(math.ceil(WIDE_ORTHO * px_per_m))
    cam.data.ortho_scale = res / px_per_m
    sc.render.resolution_x = sc.render.resolution_y = res
    screen_x = cam.matrix_world.to_3x3() @ Vector((1.0, 0.0, 0.0))
    cam.location = cam.location + screen_x * (back * BACK_SHIFT) + Vector((0.0, 0.0, -0.4))
    bpy.context.view_layer.update()
    return px_per_m, res


def _write_info(g, name, px_per_m, res, frames):
    """The feet point in render pixels, the scale and the playback rate, for Tools/make_death_frames.py."""
    from bpy_extras.object_utils import world_to_camera_view
    p = world_to_camera_view(g["sc"], g["cam"], g["HOME"])
    with open(os.path.join(g["out_dir"], name), "w") as fh:
        json.dump({"x": p.x * res, "y": (1 - p.y) * res, "pxPerMetre": px_per_m, "fps": PLAY_FPS, "frames": frames}, fh)
