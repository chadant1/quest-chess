"""Builds the board, pedestal and weapons.

blender --background --python build_props.py -- <Board|Pedestal|Hammer|Cannon|Bomb> <model dir> <preview dir>
blender --background --python build_props.py -- <boardshot|weaponshot> <unused> <preview dir>
"""
import json
import math
import os
import sys

import bpy
from mathutils import Matrix, Vector

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import sculpt as S  # noqa: E402

TAU = math.tau


def square(b, cx, cy, profile, mat):
    b.loft([[(cx - h, cy - h, z), (cx + h, cy - h, z), (cx + h, cy + h, z), (cx - h, cy + h, z)] for h, z in profile], mat)


def frame(b, section, mat):
    """Sweep a (half width, height) cross-section around a square with mitred corners."""
    b.loft([[(sx * h, sy * h, z) for h, z in section] for sx, sy in ((-1, -1), (1, -1), (1, 1), (-1, 1))], mat, loop=True)


def spiral(b, centre, r0, turns, start, flip, tube, mat, z):
    pts = []
    for i in range(22):
        t = i / 21
        a = start + flip * TAU * turns * t
        r = r0 * (1 - .86 * t)
        pts.append((centre[0] + r * math.cos(a), centre[1] + r * math.sin(a), z))
    b.tube(pts, lambda t: tube * (1 - .45 * t), mat, 6)
    b.ball(pts[-1], tube * 1.7, mat, 8, 5)
    return pts[0]


def letter(b, text, x, y, rot, size, mat):
    cu = bpy.data.curves.new("t", "FONT")
    cu.body, cu.size, cu.extrude, cu.align_x, cu.align_y, cu.resolution_u = text, size, .012, "CENTER", "CENTER", 3
    ob = bpy.data.objects.new("t", cu)
    bpy.context.scene.collection.objects.link(ob)
    me = bpy.data.meshes.new_from_object(ob.evaluated_get(bpy.context.evaluated_depsgraph_get()))
    m = b.mark()
    b.add_mesh(me, mat)
    b.move(m, Matrix.Translation((x, y, .062)) @ Matrix.Rotation(rot, 4, "Z"))
    bpy.data.objects.remove(ob)


def board():
    """Playing surface is z = 0, a1 is centred on (-3.5, -3.5). White sits at -Y."""
    b = S.Builder("Board", ["Light", "Dark", "Trim", "Gem", "Frame"])
    tile = [(.47, -.12), (.487, -.012), (.475, 0), (.425, 0), (.417, -.010), (.392, -.010), (.384, 0)]
    for f in range(8):
        for r in range(8):
            square(b, f - 3.5, r - 3.5, tile, "Dark" if (f + r) % 2 == 0 else "Light")
    square(b, 0, 0, [(4.03, -.3), (4.03, -.022)], "Trim")  # gold shows through the joints
    for i in range(1, 8):
        for j in range(1, 8):
            b.ball((i - 4, j - 4, -.004), (.034, .034, .013), "Trim", 8, 4)

    frame(b, [(4.02, -.3), (4.02, .035), (4.05, .055), (4.30, .055), (4.33, .075), (4.36, .06), (4.98, .06), (5.03, .09), (5.09, .09),
              (5.14, .05), (5.14, -.02), (5.06, -.09), (5.0, -.16), (4.97, -.60), (5.05, -.68), (5.2, -.76), (5.26, -.82), (5.26, -.95),
              (4.02, -.95)], "Frame")
    square(b, 0, 0, [(4.1, -.95), (4.1, -.9)], "Frame")
    for h, z, r in ((4.035, .05, .020), (4.33, .078, .016), (5.06, .095, .022), (5.13, -.03, .018), (5.0, -.17, .016), (5.06, -.67, .020), (5.27, -.88, .024)):
        frame(b, [(h + r * math.cos(TAU * k / 6), z + r * math.sin(TAU * k / 6)) for k in range(6)], "Trim")

    for side in range(4):
        m = b.mark()
        # Scrollwork along the top of the frame.
        for i in range(8):
            x = i - 3.5
            for flip in (-1, 1):
                spiral(b, (x + flip * .235, -4.70), .20, 1.35, math.pi / 2, flip, .024, "Trim", .068)
            b.leaf((x, -4.50, .068), (0, -1, 0), (0, 0, 1), .38, .062, .16, "Trim", lobes=2)
            b.ball((x, -4.47, .075), (.045, .045, .03), "Gem", 10, 6)
            b.ball((x + .5, -4.70, .07), (.03, .10, .018), "Trim", 8, 5)
        # Carved arcade on the skirt.
        for i in range(17):
            x = (i - 8) * .585
            b.box((x, -4.995, -.40), (.075, .07, .42), "Frame")
            b.box((x, -5.0, -.185), (.115, .09, .035), "Trim")
            b.box((x, -5.0, -.60), (.115, .09, .035), "Trim")
        for i in range(16):
            x = (i - 7.5) * .585
            arc = [(x + .20 * math.cos(math.pi * k / 10), -4.985, -.40 + .17 * math.sin(math.pi * k / 10)) for k in range(11)]
            b.tube(arc, .016, "Trim", 6)
            b.ball((x, -4.985, -.40), (.052, .026, .075), "Gem" if i % 2 == 0 else "Trim", 10, 6)
            b.leaf((x, -4.985, -.60), (0, 0, 1), (0, -1, 0), .13, .06, .7, "Trim", lobes=2)
        b.move(m, Matrix.Rotation(side * math.pi / 2, 4, "Z"))

        # Corner finial.
        m = b.mark()
        b.lathe([(.0, .03), (.33, .03), (.34, .06), (.34, .12), (.31, .14), (.27, .16), (.20, .20), (.14, .27), (.12, .33), (.17, .37), (.19, .39), (.17, .41), (0, .41)], "Frame", 32)
        b.torus(.34, .016, .09, "Trim", 36, 6)
        b.beads(.285, .16, .018, 20, "Trim")
        b.leaves(.20, .18, 8, .20, .06, 1.1, "Trim", lobes=2)
        b.leaves(.15, .39, 8, .20, .062, -.45, "Trim", lean=.35)
        b.ball((0, 0, .55), .125, "Gem", 18, 12)
        b.lathe(S.curve([(.05, .66), (.04, .69), (.012, .74), (.001, .80)], 4), "Trim", 14)
        b.move(m, Matrix.Rotation(side * math.pi / 2, 4, "Z") @ Matrix.Translation((4.70, 4.70, 0)))

    for i in range(8):
        for end, rot in ((-1, 0), (1, math.pi)):
            letter(b, "abcdefgh"[i], i - 3.5, end * 4.18, rot, .24, "Trim")
            letter(b, str(i + 1), end * 4.18, i - 3.5, rot, .24, "Trim")
    return b.build(30)


def pedestal():
    """Human scale. The board (0.79 m wide at table size) rests on z = 0.70."""
    b = S.Builder("Pedestal", ["Frame", "Trim", "Gem"])
    m = b.mark()
    b.lathe([(0, 0), (.36, 0), (.37, .02), (.37, .06), (.33, .08), (.33, .10), (.28, .13), (0, .13)], "Frame", 8)
    b.move(m, Matrix.Rotation(math.pi / 8, 4, "Z"))
    b.torus(.255, .014, .14, "Trim", 40, 6)
    b.lathe(S.curve([(.22, .13), (.16, .18), (.105, .30), (.095, .42), (.115, .54), (.20, .62)], 7), "Frame", 80, 14, .16, (.17, .60))
    b.leaves(.175, .15, 10, .17, .05, 1.0, "Trim", lobes=2)
    b.torus(.105, .014, .36, "Trim", 36, 6)
    b.beads(.114, .36, .010, 18, "Trim")
    b.leaves(.105, .40, 10, .20, .042, 1.25, "Trim", lobes=2)
    for i in range(4):
        t = TAU * (i + .5) / 4
        c, s = math.cos(t), math.sin(t)
        pts = [(.115 * c, .115 * s, .44), (.20 * c, .20 * s, .43), (.29 * c, .29 * s, .50), (.31 * c, .31 * s, .59), (.27 * c, .27 * s, .64)]
        b.tube([Vector((p[0] * c, p[0] * s, p[1])) for p in S.curve([(math.hypot(x, y), z) for x, y, z in pts], 4)], lambda u: .024 * (1 - .4 * u), "Trim", 8)
        b.ball((.21 * c, .21 * s, .47), .022, "Gem", 12, 8)
    square(b, 0, 0, [(.22, .60), (.30, .635), (.335, .65), (.345, .66), (.345, .69), (.335, .70)], "Frame")
    frame(b, [(.345 + .009 * math.cos(TAU * k / 6), .675 + .009 * math.sin(TAU * k / 6)) for k in range(6)], "Trim")
    return b.build()


def hammer():
    """Grip at the origin, handle along +Z, striking faces along +/-X."""
    b = S.Builder("Hammer", ["Steel", "Trim", "Gem", "Leather"])
    b.lathe([(0, -.30), (.020, -.30), (.021, -.28), (.018, .62), (0, .62)], "Leather", 16)
    for i in range(20):
        b.torus(.0205, .0055, -.16 + i * .0165, "Leather", 14, 6)
    for z in (-.18, .185, .40):
        b.torus(.024, .008, z, "Trim", 20, 6)
    b.ball((0, 0, -.33), (.036, .036, .036), "Trim", 14, 9)
    b.ball((0, 0, -.37), (.018, .018, .022), "Gem", 10, 7)
    m = b.mark()
    for s in (-1, 1):
        k = b.mark()
        prof = [(0, .02), (.062, .02), (.070, .035), (.070, .055), (.058, .07), (.058, .10), (.082, .135), (.088, .15), (.088, .185), (.078, .197), (0, .197)]
        b.lathe(prof, "Steel", 8)
        b.torus(.076, .009, .046, "Trim", 32, 6)
        b.torus(.092, .008, .168, "Trim", 32, 6)
        b.leaves(.060, .07, 8, .075, .026, .55, "Trim")
        b.move(k, Matrix.Rotation(s * math.pi / 2, 4, "Y"))
    b.box((0, 0, 0), (.09, .125, .15), "Steel")
    for s in (-1, 1):
        b.ball((0, s * .064, 0), (.032, .014, .044), "Gem", 14, 8)
        k = b.mark()
        b.torus(.043, .007, 0, "Trim", 24, 6)
        b.move(k, Matrix.Translation((0, s * .064, 0)) @ Matrix.Rotation(math.pi / 2, 4, "X"))
    b.lathe(S.curve([(.034, .07), (.036, .09), (.014, .13), (.001, .20)], 4), "Trim", 14)
    b.move(m, Matrix.Translation((0, 0, .60)))
    return [b.build(32)]


def cannon():
    """Barrel pivots at its own origin and fires along -Y. The carriage stands on z = 0, pivot height 0.62."""
    b = S.Builder("Cannon_Barrel", ["Steel", "Trim", "Gem"])
    prof = [(0, -.52), (.02, -.52), (.045, -.49), (.045, -.46), (.022, -.44), (.03, -.42), (.12, -.40), (.165, -.37), (.17, -.33), (.155, -.31), (.15, .0),
            (.135, .03), (.115, .55), (.112, .72), (.135, .77), (.155, .81), (.155, .84), (.14, .86), (.085, .86), (.08, .84), (.08, .30), (0, .30)]
    b.lathe(prof, "Steel", 40)
    for z, r in ((-.31, .163), (-.02, .154), (.05, .140), (.32, .130), (.60, .118), (.72, .118), (.825, .158)):
        b.torus(r, .012, z, "Trim", 40, 6)
    b.beads(.166, -.28, .012, 22, "Trim")
    b.leaves(.128, .08, 9, .20, .05, .10, "Trim", lobes=2)
    b.leaves(.150, -.05, 9, .20, .05, .06, "Trim", lean=math.pi, lobes=2)
    for i in range(6):
        t = TAU * i / 6
        b.ball((.142 * math.cos(t), .142 * math.sin(t), .79), .017, "Gem", 10, 6)
    b.move(0, Matrix.Rotation(math.pi / 2, 4, "X"))
    k = b.mark()
    b.lathe([(0, -.25), (.045, -.25), (.045, .25), (0, .25)], "Steel", 18)
    b.move(k, Matrix.Rotation(math.pi / 2, 4, "Y"))
    barrel = b.build(32)

    c = S.Builder("Cannon_Carriage", ["Wood", "Trim", "Gem", "Steel"])
    for s in (-1, 1):
        side = [(-.42, .52), (-.30, .66), (.0, .665), (.10, .60), (.55, .30), (1.0, .10), (1.05, .05), (.98, .02), (.50, .13), (.0, .40), (-.40, .42)]
        c.loft([[(s * .20 + dx, y, z) for y, z in side] for dx in (-.03, .03)], "Wood")
        c.tube([(s * .235, y, z) for y, z in side], .010, "Trim", 6, True)
        for y, z in ((-.33, .55), (.06, .54), (.33, .36)):
            c.ball((s * .232, y, z), (.018, .028, .028), "Gem" if y > 0 else "Trim", 10, 6)
        # Wheel
        m = c.mark()
        c.lathe([(.40, -.035), (.46, -.035), (.465, 0), (.46, .035), (.40, .035), (.395, 0), (.40, -.035)], "Wood", 40)
        c.torus(.468, .012, .024, "Trim", 48, 6)
        c.torus(.468, .012, -.024, "Trim", 48, 6)
        c.lathe([(0, -.07), (.06, -.07), (.08, -.04), (.08, .04), (.06, .07), (.03, .09), (0, .095)], "Trim", 24)
        for i in range(12):
            t = TAU * i / 12
            v = Vector((math.cos(t), math.sin(t), 0))
            c.tube([v * .06, v * .22, v * .41], lambda u: .024 - .010 * math.sin(math.pi * u), "Wood", 8)
            c.ball(v * .465, .016, "Trim", 8, 5)
        c.move(m, Matrix.Translation((s * .33, 0, .48)) @ Matrix.Rotation(s * math.pi / 2, 4, "Y"))
    for y, z in ((-.34, .50), (.45, .26), (.85, .10)):
        c.box((0, y, z), (.40, .07, .07), "Wood")
    m = c.mark()
    c.lathe([(0, -.36), (.03, -.36), (.03, .36), (0, .36)], "Steel", 14)
    c.move(m, Matrix.Translation((0, 0, .48)) @ Matrix.Rotation(math.pi / 2, 4, "Y"))
    return [barrel, c.build(32)]


def bomb():
    b = S.Builder("Bomb", ["Steel", "Trim", "Gem", "Rope"])
    b.ball((0, 0, 0), .13, "Steel", 32, 20)
    b.torus(.131, .010, 0, "Trim", 40, 6)
    m = b.mark()
    b.torus(.131, .008, 0, "Trim", 40, 6)
    b.move(m, Matrix.Rotation(math.pi / 2, 4, "X"))
    for i in range(4):
        t = TAU * i / 4 + math.pi / 4
        b.ball((.129 * math.cos(t), .129 * math.sin(t), 0), (.018, .018, .024), "Gem", 10, 6)
    b.lathe([(0, .11), (.045, .11), (.047, .125), (.047, .155), (.038, .16), (.016, .16), (.014, .14), (0, .14)], "Trim", 24)
    b.tube([Vector((x, 0, z)) for x, z in S.curve([(0, .13), (.005, .19), (.035, .235), (.075, .245), (.10, .225)], 5)], .007, "Rope", 7)
    return [b.build(40)]


MAKERS = {"Board": lambda: [board()], "Pedestal": lambda: [pedestal()], "Hammer": hammer, "Cannon": cannon, "Bomb": bomb}
PROP_LOOKS = {"Light": ((.80, .72, .58), 0, .22), "Dark": ((.045, .022, .018), 0, .18), "Frame": ((.030, .045, .042), 0, .25), "Trim": ((1.0, .62, .22), 1, .25),
              "Gem": ((.0, .35, .22), .1, .08), "Steel": ((.10, .105, .12), 1, .32), "Leather": ((.10, .035, .015), 0, .6),
              "Wood": ((.14, .045, .018), 0, .4), "Rope": ((.5, .38, .2), 0, .9)}


def load(previews, name):
    with bpy.data.libraries.load(os.path.join(previews, name + ".blend")) as (src, dst):
        dst.objects = list(src.objects)
    return [o for o in dst.objects if o]


def place(ob, loc, rot=(0, 0, 0), scale=1.0):
    me = ob.data.copy()
    for i, m in enumerate(me.materials):
        base = m.name.split(".")[0]
        me.materials[i] = S.look_material("prop" + base, *PROP_LOOKS[base])
    c = bpy.data.objects.new("p", me)
    c.location, c.rotation_euler, c.scale = loc, rot, (scale,) * 3
    bpy.context.scene.collection.objects.link(c)


def shot(kind, previews):
    fl = S.Builder("floor", ["Floor"])
    fl.box((0, 0, -.05), (60, 60, .1), "Floor")
    floor = fl.build()
    S.look_material("Floor", (.10, .10, .11), 0, .5)
    if kind == "boardshot":
        floor.location.z = -.95
        place(load(previews, "Board")[0], (0, 0, 0))
        for f, name in enumerate(("Rook", "Knight", "Bishop", "Queen", "King", "Bishop", "Knight", "Rook")):
            ob = load(previews, name)[0]
            S.preview_copy(ob, "ivory", (f - 3.5, -3.5, 0), math.pi)
            S.preview_copy(ob, "obsidian", (f - 3.5, 3.5, 0), 0)
        p = load(previews, "Pawn")[0]
        for f in range(8):
            S.preview_copy(p, "ivory", (f - 3.5, -.5 if f == 4 else -2.5, 0), math.pi)
            S.preview_copy(p, "obsidian", (f - 3.5, .5 if f == 3 else 2.5, 0), 0)
        S.render(os.path.join(previews, "board.png"), (-7.4, -9.6, 7.6), (-.1, -.5, 0), 42, (1200, 800), 16)
    else:
        place(load(previews, "Pedestal")[0], (-1.5, .3, 0))
        for o in load(previews, "Cannon"):
            place(o, (0, 0, .62 if "Barrel" in o.name else 0), (-.12 if "Barrel" in o.name else 0, 0, -.75))
        place(load(previews, "Hammer")[0], (1.05, -.2, .42), (0, .18, .35))
        place(load(previews, "Bomb")[0], (1.55, -.35, .13), (0, 0, .4))
        S.render(os.path.join(previews, "weapons.png"), (.1, -4.4, 1.6), (.05, 0, .45), 48, (1200, 640), 16)


def main():
    what, models, previews = sys.argv[sys.argv.index("--") + 1:][:3]
    S.reset()
    if what.endswith("shot"):
        return shot(what, previews)
    obs = MAKERS[what]()
    for ob in obs:
        S.export([ob], os.path.join(models, ob.name + ".fbx"))
    bpy.data.libraries.write(os.path.join(previews, what + ".blend"), set(obs))
    print("RESULT " + json.dumps({o.name: S.tris(o.data) for o in obs}))


main()
