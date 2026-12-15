# VOID CAESAR's hand-keyed moves (no Mixamo clip has them): the Psycho Crusher (a spinning charge, body flat, fists first)
# and the Scissor Kick (a backflip into a diagonal kick). Poses are side-view angles, see Tools/handkey.py. 24 fps keys.
def P(pos=(0.0, 0.92), hips=0, spine=0, head=0, lArm=165, lFore=60, rArm=155, rFore=50,
      lThigh=172, lShin=180, lFoot=110, rThigh=188, rShin=180, rFoot=110, flip=0, roll=0):
    return dict(flip=flip, roll=roll, pos=pos, hips=hips, spine=spine, head=head, lArm=lArm, lFore=lFore, rArm=rArm,
                rFore=rFore, lThigh=lThigh, lShin=lShin, lFoot=lFoot, rThigh=rThigh, rShin=rShin, rFoot=rFoot)


def at(pose, fwd):
    """The pose carried forward by fwd metres."""
    q = dict(pose); q["pos"] = (pose["pos"][0] + fwd, pose["pos"][1]); return q


GUARD = P()
CROUCH = P(pos=(-0.1, 0.60), spine=15, head=5, lArm=200, lFore=120, rArm=205, rFore=110,
           lThigh=125, lShin=196, lFoot=105, rThigh=135, rShin=214, rFoot=105)
CROUCH_LOW = P(pos=(-0.15, 0.56), spine=28, head=8, lArm=205, lFore=125, rArm=210, rFore=115,
               lThigh=120, lShin=198, lFoot=105, rThigh=130, rShin=216, rFoot=105)
LAUNCH = P(pos=(0.25, 0.85), hips=40, spine=55, head=50, lArm=125, lFore=105, rArm=120, rFore=100,
           lThigh=215, lShin=235, lFoot=240, rThigh=150, rShin=225, rFoot=230)
DIVE = P(pos=(1.0, 1.05), hips=82, spine=86, head=80, lArm=88, lFore=92, rArm=92, rFore=90,
         lThigh=268, lShin=272, lFoot=275, rThigh=262, rShin=256, rFoot=262)
DIVE_END = P(pos=(5.0, 1.05), hips=82, spine=86, head=80, lArm=88, lFore=92, rArm=92, rFore=90,
             lThigh=268, lShin=272, lFoot=275, rThigh=262, rShin=256, rFoot=262, roll=1440)   # four turns, spinning
TUMBLE = P(pos=(5.4, 0.92), roll=1440, hips=55, spine=45, head=30, lArm=115, lFore=125, rArm=110, rFore=120,
           lThigh=230, lShin=215, lFoot=205, rThigh=200, rShin=190, rFoot=190)
LAND = P(pos=(5.6, 0.58), roll=1440, hips=20, spine=30, head=12, lArm=150, lFore=90, rArm=140, rFore=80,
         lThigh=115, lShin=195, lFoot=105, rThigh=140, rShin=215, rFoot=105)

CRUSHER = [(1, GUARD), (8, CROUCH), (13, CROUCH_LOW), (17, LAUNCH), (21, DIVE), (40, DIVE_END), (44, TUMBLE),
           (49, LAND), (56, at(dict(GUARD, roll=1440), 5.6))]

# Scissor Kick: a backflip into a diagonal kick. The body turns head over heels (flip -360 = one backflip); with the flip
# at about -330 the lead leg, thrust straight out in the body's own frame, points down-forward: the kick, the rear leg
# swung behind it, before he comes round and lands.
SC_WIND = P(pos=(-0.08, 0.72), hips=-4, spine=-8, head=0, lArm=190, lFore=100, rArm=185, rFore=95,
            lThigh=135, lShin=190, lFoot=105, rThigh=150, rShin=205, rFoot=105)
SC_TUCK = P(pos=(0.35, 1.02), hips=0, spine=12, head=10, lArm=150, lFore=60, rArm=145, rFore=55,
            lThigh=55, lShin=200, lFoot=190, rThigh=65, rShin=210, rFoot=195, flip=-110)
SC_OPEN = P(pos=(0.75, 1.08), hips=0, spine=8, head=5, lArm=200, lFore=120, rArm=40, rFore=30,
            lThigh=88, lShin=110, lFoot=105, rThigh=235, rShin=250, rFoot=250, flip=-245)
SC_KICK = P(pos=(1.15, 1.10), hips=0, spine=6, head=0, lArm=235, lFore=205, rArm=62, rFore=42,
            lThigh=100, lShin=100, lFoot=100, rThigh=248, rShin=265, rFoot=262, flip=-330)
SC_PEAK = P(pos=(1.45, 0.98), hips=0, spine=6, head=0, lArm=240, lFore=210, rArm=65, rFore=45,
            lThigh=96, lShin=94, lFoot=95, rThigh=252, rShin=268, rFoot=265, flip=-350)
SC_LAND = P(pos=(1.6, 0.68), hips=0, spine=10, head=5, lArm=165, lFore=70, rArm=150, rFore=60,
            lThigh=130, lShin=190, lFoot=105, rThigh=160, rShin=205, rFoot=105, flip=-360)

SCISSOR = [(1, GUARD), (6, SC_WIND), (9, SC_TUCK), (13, SC_OPEN), (16, SC_KICK), (19, SC_PEAK), (22, SC_LAND),
           (28, at(dict(GUARD, flip=-360), 1.6))]

# Low kick: from a crouch, the lead leg chambered then swept out low along the floor (shin height), and back.
LK_CROUCH = P(pos=(-0.05, 0.62), spine=14, head=5, lArm=200, lFore=120, rArm=205, rFore=110,
              lThigh=125, lShin=196, lFoot=105, rThigh=135, rShin=214, rFoot=105)
LK_CHAMBER = P(pos=(0.0, 0.60), spine=10, head=4, lArm=195, lFore=100, rArm=200, rFore=95,
               lThigh=75, lShin=205, lFoot=130, rThigh=135, rShin=214, rFoot=105)
LK_SWEEP = P(pos=(0.25, 0.60), spine=-6, head=0, lArm=235, lFore=215, rArm=150, rFore=95,
             lThigh=117, lShin=113, lFoot=108, rThigh=140, rShin=218, rFoot=105)
LOWKICK = [(1, GUARD), (5, LK_CROUCH), (9, LK_CHAMBER), (12, LK_SWEEP), (15, LK_SWEEP), (19, LK_CHAMBER),
           (23, LK_CROUCH), (28, GUARD)]

MOVES = {"crusher": CRUSHER, "scissor": SCISSOR, "lowkick": LOWKICK}
