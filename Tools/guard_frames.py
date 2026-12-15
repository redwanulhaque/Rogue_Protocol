# The boxing guard of every campaign enemy but VOID CAESAR (his is rendered by enemy_frames.py's "extras" mode): his
# Mixamo block clip (SourceArt/Enemies/GENERAL/general block.fbx) on this enemy's own rig, eased in from the enemy's own
# idle stance up to the frame where the hands are highest. The game raises the guard, waits on the last frame and drops
# straight back to the idle, so nothing after it is rendered. Used by the enemy scripts' "guard" mode:
#   blender -b --factory-startup -P Tools/enemy_frames.py -- <RANK> <raw_dir> guard [test]
#   blender -b --factory-startup -P Tools/grunt_enemy_frames.py -- <raw_dir> guard [test]
#   blender -b --factory-startup -P Tools/electro_enemy_frames.py -- <raw_dir> guard [test]
#   python Tools/make_guard_frames.py <RANK> <raw_dir>
# ("test": only the idle stance, one frame on the way up and the raised guard, small)
import json
import math
import os

import bpy
from mathutils import Matrix

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
CLIP = os.path.join(ROOT, "SourceArt", "Enemies", "GENERAL", "general block.fbx")
PLAY_FPS = 60
EASE_IN = 6
# Degrees added to facing the way the idle's hips do (GRUNT's idle stance is open to the camera).
TURN = {"GRUNT": -90.0}
# Where the guard stops, if not where the hands are highest: on these broad shoulders that is above the head.
HOLD = {"LIEUTENANT": 4, "CAPTAIN": 4}


def run(g, clip, rank, test=False):
    """g: the enemy script's arm, sc, capture, apply_blend, pin_feet, ss, world, render, out_dir and
    set_frame(frame, action or None for the idle)."""
    arm, sc = g["arm"], g["sc"]
    world, set_frame, pin_feet, capture = g["world"], g["set_frame"], g["pin_feet"], g["capture"]

    def heading():
        v = world('RightUpLeg') - world('LeftUpLeg')
        return math.atan2(v.y, v.x)

    def turn_hips(angle):
        pb = arm.pose.bones['mixamorig:Hips']
        M = arm.matrix_world
        head = M @ pb.head
        R = Matrix.Translation(head) @ Matrix.Rotation(angle, 4, 'Z') @ Matrix.Translation(-head)
        pb.matrix = M.inverted() @ (R @ (M @ pb.matrix))
        bpy.context.view_layer.update()

    if test:
        sc.render.resolution_x = sc.render.resolution_y = 800
        sc.eevee.taa_render_samples = 16
    first, last = (int(v) for v in clip.frame_range)
    set_frame(g["idle_first"], None); pin_feet()
    idle_pose, idle_loc, idle_heading = capture(), arm.location.copy(), heading()
    set_frame(first, clip)
    yaw = idle_heading - heading() + math.radians(TURN.get(rank, 0.0))

    def at(f):
        set_frame(f, clip)
        turn_hips(yaw)

    # The guard is up where the hands are highest.
    best, hold = -1e9, first
    for f in range(first, last + 1):
        at(f)
        h = world('LeftHand').z + world('RightHand').z
        if h > best:
            best, hold = h, f
    hold = HOLD.get(rank, hold)
    at(first); pin_feet()
    loc, start_pose = arm.location.copy(), capture()
    shots = []
    for i in range(EASE_IN):
        shots.append(("ease", g["ss"](i / EASE_IN)))
    step = g["clip_fps"] / PLAY_FPS
    f = float(first)
    while f < hold:
        shots.append(("clip", f)); f += step
    shots.append(("clip", float(hold)))
    for n, (kind, v) in enumerate(shots):
        if test and n not in (0, len(shots) // 2, len(shots) - 1):
            continue
        if kind == "ease":
            g["apply_blend"](idle_pose, start_pose, v)
            arm.location = idle_loc.lerp(loc, v)
        else:
            at(v)
            arm.location = loc
        bpy.context.view_layer.update()
        g["render"](f"Guard_{n:02d}")
    with open(os.path.join(g["out_dir"], "guard.json"), "w") as fh:
        json.dump({"frames": len(shots), "fps": PLAY_FPS, "hold": len(shots) - 1}, fh, indent=2)
    print(f"guard: {len(shots)} frames, up at clip frame {hold} of {last}, turned {math.degrees(yaw):.1f}")
