"""Builds one chess piece, its shards and preview files.

blender --background --python build_pieces.py -- <Pawn|Knight|Bishop|Rook|Queen|King> <model dir> <preview dir>
blender --background --python build_pieces.py -- lineup <unused> <preview dir>
"""
import json
import math
import os
import sys

import bpy
from mathutils import Matrix, Vector
from mathutils.bvhtree import BVHTree

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import sculpt as S  # noqa: E402

SLOTS = ["Body", "Trim", "Gem"]
FRONT = -math.pi / 2
TAU = math.tau


def foot(b, r=.40, leaves=10, leaf_len=.24):
    """Stepped plinth with rope ring, beading and acanthus leaves, shared by the whole set."""
    b.lathe([(0, 0), (r * .97, 0), (r, .015), (r, .05), (r * .95, .062), (r * .95, .085), (r * .99, .10), (r * .96, .13),
             (r * .86, .16), (r * .78, .175), (r * .74, .20), (0, .20)], "Body", 48)
    b.torus(r * .965, .017, .073, "Trim", 48, 6)
    b.beads(r * .87, .165, .017, 26, "Trim")
    b.leaves(r * .66, .185, leaves, leaf_len, .068, 1.15, "Trim", lean=-.12, lobes=2)
    for i in range(4):
        t = FRONT + TAU * i / 4
        b.ball((r * math.cos(t), r * math.sin(t), .073), (.034, .034, .026), "Gem", 10, 6)


def stem(b, z0, z1, r0, waist, r1, flutes=12):
    prof = S.curve([(r0, z0), (r0 * .86, z0 + (z1 - z0) * .18), (waist, z0 + (z1 - z0) * .6), (r1, z1)], 6)
    b.lathe(prof, "Body", 72, flutes, .13, (z0 + .02, z1 - .01))


def collar(b, z, r, beads=18, gem=False):
    b.lathe([(r * .6, z - .035), (r * .9, z - .03), (r * 1.12, z), (r * 1.12, z + .018), (r * .85, z + .045), (r * .6, z + .05)], "Body", 40)
    b.torus(r * 1.13, .014, z + .009, "Trim", 40, 6)
    b.torus(r * .88, .012, z - .04, "Trim", 36, 6)
    b.beads(r * .93, z + .043, .013, beads, "Trim")
    if gem:
        b.ball((0, -r * 1.15, z + .009), (.034, .024, .034), "Gem", 10, 6)


def pawn():
    b = S.Builder("Pawn", SLOTS)
    foot(b, .36, 9, .20)
    stem(b, .19, .60, .235, .115, .125)
    collar(b, .62, .165)
    # A guard's helm: round head, gold brow band, nose guard, crest and spike.
    b.lathe(S.curve([(.09, .66), (.155, .70), (.185, .79), (.165, .89), (.09, .955), (.001, .975)], 6), "Body", 40)
    b.torus(.186, .017, .80, "Trim", 40, 8, 1.3)
    b.beads(.196, .80, .011, 20, "Trim")
    b.leaf((0, -.178, .835), (0, 0, -1), (0, -1, 0), .15, .03, .25, "Trim")
    for i in range(6):
        t = FRONT + TAU * i / 6
        pts = [((.19 * math.cos(a) + .004) * math.cos(t), (.19 * math.cos(a) + .004) * math.sin(t), .80 + .182 * math.sin(a)) for a in (i2 * math.pi / 16 for i2 in range(9))]
        b.tube(pts, .009, "Trim", 6)
    b.ball((0, -.185, .853), (.03, .022, .036), "Gem", 10, 6)
    b.torus(.035, .014, .982, "Trim", 20, 6)
    b.lathe(S.curve([(.03, .98), (.034, 1.01), (.014, 1.05), (.001, 1.12)], 4), "Trim", 16)
    return b.build(), 13


def rook():
    b = S.Builder("Rook", SLOTS)
    foot(b, .41, 10, .22)
    b.lathe(S.curve([(.29, .19), (.255, .30), (.235, .55), (.24, .82), (.285, .93)], 6), "Body", 48)
    # Staggered masonry courses.
    for row in range(5):
        z = .42 + row * .088
        r = .247 - .003 * min(row, 3) + (.004 if row == 4 else 0)
        for k in range(12):
            a0 = TAU * (k + (row % 2) * .5) / 12
            b.arc_block(r - .03, r + .012, a0 + .025, a0 + TAU / 12 - .025, z, z + .076, "Body", 3)
    # Glowing arched windows with gold surrounds.
    for i in range(4):
        t = FRONT + TAU * i / 4
        b.arch_panel(t, .272, .53, .105, .25, .06, "Trim", grow=.022)
        b.arch_panel(t, .279, .53, .105, .25, .06, "Gem")
        c, s = math.cos(t), math.sin(t)
        b.box((.283 * c, .283 * s, .645), (.012, .012, .23), "Trim")
        side = Vector((-s, c, 0)) * .05
        b.tube([Vector((.281 * c, .281 * s, .66)) - side, Vector((.281 * c, .281 * s, .66)) + side], .007, "Trim", 6)
    # Corbels, parapet and battlements.
    for k in range(16):
        t = TAU * k / 16
        b.arc_block(.25, .335, t - .07, t + .07, .905, .975, "Body", 2)
    b.torus(.30, .016, .90, "Trim", 48, 6)
    b.lathe([(.05, .97), (.335, .97), (.345, .985), (.345, 1.06), (.335, 1.075), (.26, 1.075), (.255, 1.04), (.05, 1.04)], "Body", 48)
    b.torus(.346, .015, 1.022, "Trim", 48, 6)
    for k in range(8):
        a = TAU * k / 8
        b.arc_block(.262, .342, a - .24, a + .24, 1.06, 1.20, "Body", 4)
        b.arc_block(.254, .350, a - .26, a + .26, 1.195, 1.222, "Trim", 4)
        b.ball((.348 * math.cos(a), .348 * math.sin(a), 1.13), (.026, .026, .032), "Gem" if k % 2 == 0 else "Trim", 10, 6)
    # A beacon burns inside the tower.
    b.lathe(S.curve([(.16, 1.03), (.10, 1.06), (.075, 1.10), (.15, 1.15), (.16, 1.17)], 4) + [(.001, 1.16)], "Trim", 24)
    for i in range(7):
        t = TAU * i / 7
        out = (math.cos(t), math.sin(t), 0)
        b.leaf((.05 * out[0], .05 * out[1], 1.14), (0, 0, 1), out, .20, .045, -.45, "Gem", lean=.25)
    return b.build(), 16


def bishop():
    b = S.Builder("Bishop", SLOTS)
    foot(b, .38, 10, .24)
    stem(b, .19, .86, .25, .105, .125)
    b.torus(.133, .013, .57, "Trim", 36, 6)
    collar(b, .88, .185, gem=True)
    b.leaves(.10, .90, 8, .15, .045, .95, "Trim", lean=.35)
    # Mitre with a real diagonal cleft.
    head = S.Builder("mitre", ["Body"])
    head.lathe([(.001, .93)] + S.curve([(.10, .94), (.165, 1.0), (.195, 1.10), (.175, 1.23), (.105, 1.35), (.03, 1.43), (.001, 1.44)], 7), "Body", 56)
    cut = S.Builder("cut", ["Body"])
    cut.box((.13, 0, 1.31), (.34, .6, .034), "Body", Matrix.Rotation(math.radians(-52), 3, "Y"))
    h, c = head.build(), cut.build()
    b.add_mesh(S.modified(h.data, ("BOOLEAN", {"operation": "DIFFERENCE", "object": c, "solver": "EXACT"})), "Body")
    bpy.data.objects.remove(h)
    bpy.data.objects.remove(c)
    b.torus(.193, .016, 1.075, "Trim", 44, 6, 1.4)
    b.beads(.205, 1.075, .012, 24, "Trim")
    # Raised cross on the front of the mitre.
    tilt = Matrix.Rotation(math.radians(-14), 3, "X")
    b.box((0, -.176, 1.20), (.030, .026, .19), "Trim", tilt)
    b.box((0, -.178, 1.215), (.105, .026, .030), "Trim", tilt)
    b.ball((0, -.196, 1.215), (.022, .016, .022), "Gem", 10, 6)
    b.torus(.032, .013, 1.445, "Trim", 20, 6)
    b.ball((0, 0, 1.49), .043, "Trim", 16, 10)
    b.lathe(S.curve([(.016, 1.52), (.018, 1.545), (.001, 1.60)], 4), "Trim", 12)
    return b.build(), 16


def queen():
    b = S.Builder("Queen", SLOTS)
    foot(b, .41, 12, .28)
    stem(b, .19, 1.06, .275, .115, .135, 14)
    b.torus(.150, .015, .62, "Trim", 36, 6)
    b.leaves(.125, .63, 9, .15, .04, .85, "Trim", lean=.1)
    collar(b, 1.08, .205, 20, True)
    collar(b, 1.165, .155, 16)
    # Flared coronet: petals, orbs and hanging jewels.
    b.lathe(S.curve([(.11, 1.19), (.125, 1.25), (.175, 1.36), (.255, 1.47), (.262, 1.49)], 6)
            + S.curve([(.235, 1.495), (.20, 1.50), (.17, 1.55), (.10, 1.605), (.001, 1.625)], 5), "Body", 64, 16, .09, (1.22, 1.485))
    b.torus(.262, .017, 1.487, "Trim", 56, 8)
    for tip in b.leaves(.245, 1.49, 8, .20, .062, .75, "Trim", lean=.02):
        b.ball(tip + Vector((0, 0, .012)), .025, "Trim", 10, 7)
    for tip in b.leaves(.238, 1.49, 8, .115, .04, .6, "Trim", phase=.5, lean=.05):
        b.ball(tip + Vector((0, 0, .012)), .021, "Gem", 10, 7)
    for i in range(8):
        t = FRONT + TAU * i / 8
        b.ball((.232 * math.cos(t), .232 * math.sin(t), 1.425), (.026, .026, .036), "Gem", 10, 6)
    b.torus(.135, .012, 1.585, "Trim", 36, 6)
    b.torus(.04, .013, 1.632, "Trim", 20, 6)
    b.ball((0, 0, 1.69), .055, "Gem", 16, 10)
    b.tube([(.057 * math.cos(a), 0, 1.69 + .057 * math.sin(a)) for a in (TAU * i / 20 for i in range(20))], .008, "Trim", 6, True)
    b.lathe(S.curve([(.02, 1.74), (.022, 1.765), (.001, 1.82)], 4), "Trim", 12)
    return b.build(), 18


def king():
    b = S.Builder("King", SLOTS)
    foot(b, .42, 12, .30)
    stem(b, .19, 1.14, .29, .13, .15, 16)
    b.torus(.168, .016, .66, "Trim", 36, 6)
    b.beads(.178, .66, .013, 16, "Trim")
    # Shield on the front of the column.
    shield = [(-.085, .09), (0, .11), (.085, .09), (.085, 0), (.05, -.08), (0, -.125), (-.05, -.08), (-.085, 0)]
    for grow, y, mat in ((1.18, -.195, "Trim"), (1.0, -.205, "Body")):
        b.loft([[(x * grow, yy, .80 + z * grow) for x, z in shield] for yy in (-.10, y)], mat)
    b.ball((0, -.205, .80), (.04, .022, .05), "Gem", 12, 8)
    collar(b, 1.16, .225, 22, True)
    collar(b, 1.25, .17, 18)
    # Imperial crown.
    b.lathe(S.curve([(.12, 1.27), (.14, 1.33), (.205, 1.43), (.235, 1.46)], 5) + [(.245, 1.465), (.25, 1.55), (.235, 1.56), (.001, 1.56)], "Body", 56)
    b.torus(.25, .015, 1.468, "Trim", 48, 6)
    b.torus(.252, .015, 1.552, "Trim", 48, 6)
    for i in range(12):
        t = FRONT + TAU * i / 12
        b.ball((.25 * math.cos(t), .25 * math.sin(t), 1.51), (.028, .028, .024), "Gem" if i % 3 == 0 else "Trim", 10, 6)
    b.lathe(S.curve([(.215, 1.55), (.205, 1.63), (.14, 1.70), (.06, 1.72), (.001, 1.72)], 6), "Body", 40)
    b.leaves(.245, 1.555, 8, .13, .05, .55, "Trim", lean=.05)
    for i in range(4):
        t = FRONT + TAU * (i + .5) / 4
        pts = []
        for k in range(13):
            a = math.pi / 2 * k / 12
            r = .25 * math.cos(a) ** .75 if k < 12 else 0
            pts.append((r * math.cos(t), r * math.sin(t), 1.56 + .205 * math.sin(a)))
        b.tube(pts, .017, "Trim", 8)
        for p in pts[1:11:2]:
            b.ball(Vector(p) * 1.0 + Vector((math.cos(t) * .012, math.sin(t) * .012, .012)), .015, "Trim", 8, 5)
    b.ball((0, 0, 1.80), .05, "Trim", 16, 10)
    b.torus(.051, .009, 1.80, "Gem", 24, 6)
    # Flared cross.
    centre = Vector((0, 0, 1.935))
    for i in range(4):
        rot = Matrix.Rotation(TAU * i / 4, 3, "Y")
        arm = [[rot @ Vector((x * w, y * .017, h)) + centre for x, y in ((-1, -1), (1, -1), (1, 1), (-1, 1))] for w, h in ((.014, .0), (.018, .03), (.048, .085))]
        b.loft(arm, "Trim")
    b.ball(centre, (.026, .028, .026), "Gem", 12, 8)
    return b.build(), 18


def knight():
    b = S.Builder("Knight", SLOTS)
    foot(b, .40, 10, .20)
    b.lathe(S.curve([(.30, .19), (.29, .25), (.25, .30), (.24, .33)], 4) + [(.001, .34)], "Body", 48)
    b.torus(.262, .017, .295, "Trim", 44, 6)

    # Horse built from overlapping ellipsoids (forward, height, half-width, depth), fused by a voxel remesh.
    raw = S.Builder("horse", ["Body"])
    neck = [(-.02, .30, .20, .235), (.00, .42, .185, .235), (-.035, .56, .160, .215), (-.075, .70, .135, .185), (-.085, .84, .115, .160),
            (-.055, .97, .105, .145), (.00, 1.07, .10, .125)]
    head = [(.00, 1.07, .098, .115), (.075, 1.045, .098, .118), (.15, .985, .086, .105), (.225, .915, .070, .083), (.295, .85, .060, .068),
            (.345, .805, .062, .064), (.365, .785, .055, .055)]
    for path in (neck, head):
        for i in range(len(path) - 1):
            for k in range(6):
                f, z, w, d = (path[i][j] + (path[i + 1][j] - path[i][j]) * k / 6 for j in range(4))
                raw.ball((0, -f, z), (w, d, d), "Body", 20, 12)
    for s in (-1, 1):
        raw.ball((s * .052, -.055, 1.0), (.062, .098, .098), "Body", 18, 12)            # cheek
        raw.ball((s * .062, -.115, 1.085), (.036, .062, .026), "Body", 14, 10, Matrix.Rotation(.5, 3, "X"))  # brow
        raw.ball((s * .036, -.352, .822), (.034, .036, .032), "Body", 14, 10)            # nostril flare
        raw.ball((s * .10, -.12, .40), (.10, .13, .15), "Body", 16, 10)                  # chest
        ear = [Vector((s * .058, .012, 1.14)), Vector((s * .068, .004, 1.20)), Vector((s * .072, -.012, 1.26)), Vector((s * .066, -.030, 1.315))]
        raw.tube(ear, lambda t: .034 * (1 - t) ** .6 + .005, "Body", 10)
    raw.ball((0, -.315, .765), (.044, .052, .030), "Body", 14, 10)                       # lower lip
    ob = raw.build()
    me = S.modified(ob.data, ("REMESH", {"mode": "VOXEL", "voxel_size": .0095}), ("SMOOTH", {"factor": .5, "iterations": 9}))
    me = S.modified(me, ("DECIMATE", {"ratio": min(1, 5200 / S.tris(me))}))
    bpy.data.objects.remove(ob)
    b.add_mesh(me, "Body")
    tree = BVHTree.FromPolygons([v.co for v in me.vertices], [tuple(p.vertices) for p in me.polygons])

    def on_skin(origin, direction, lift):
        """Point on the outside of the horse, seen from far away along `direction`."""
        d = Vector(direction).normalized()
        hit = tree.ray_cast(Vector(origin) + d * 1.5, -d)
        return hit[0] + d * lift if hit[0] else None

    def strap(centre, axis, r, segs=28, lift=.004, studs=0):
        axis = Vector(axis).normalized()
        u = axis.orthogonal().normalized()
        v = axis.cross(u)
        pts = [on_skin(centre, u * math.cos(TAU * i / segs) + v * math.sin(TAU * i / segs), lift) for i in range(segs)]
        pts = [p for p in pts if p]
        b.tube(pts, r, "Trim", 6, True)
        if studs:
            for p in pts[::max(1, len(pts) // studs)]:
                b.ball(p + (p - Vector(centre)).normalized() * r, r * 1.05, "Trim", 8, 5)

    muzzle = Vector((0, -.72, -.62))
    strap((0, -.275, .87), muzzle, .011)
    strap((0, -.075, 1.02), Vector((0, -.45, -.9)), .011)
    strap((0, .055, .60), Vector((0, .12, 1)), .020, 36, .006, 12)
    strap((0, .035, .52), Vector((0, .05, 1)), .013, 36, .006)

    # Gold chamfron down the face, following the skull.
    rows, back = [], []
    for i in range(12):
        t = i / 11
        f, z = -.02 + .335 * t, 1.10 - .285 * t
        w = .052 * (1 - .55 * t) * (1 + .25 * math.sin(math.pi * t))
        row = []
        for x in (-1, -.5, 0, .5, 1):
            p = on_skin((x * w, -f + .03, z - .035), (0, -.62, .78), .010 + .008 * (1 - abs(x)))
            row.append(p if p else (rows[-1][len(row)] if rows else Vector((x * w, -f, z))))
        rows.append(row)
        back.append([p - Vector((0, -.62, .78)) * .022 for p in reversed(row)])
    b.loft([r + k for r, k in zip(rows, back)], "Trim")
    b.ball(rows[2][2], (.026, .026, .032), "Gem", 12, 8)
    b.leaf(rows[0][2] + Vector((0, .01, -.01)), (0, -.75, 1), (0, -1, .1), .085, .030, .7, "Trim")

    for s in (-1, 1):
        eye = on_skin((0, -.128, 1.05), (s, -.18, .06), -.006)
        if eye:
            b.ball(eye, (.015, .022, .019), "Gem", 12, 8)
        disc = on_skin((0, -.055, .985), (s, 0, 0), .002)
        if disc:
            b.ball(disc, (.012, .036, .036), "Trim", 16, 8)
            b.ball(disc + Vector((s * .010, 0, 0)), (.010, .017, .017), "Gem", 10, 6)
    gem = on_skin((0, .045, .56), (0, -1, 0), .012)
    b.ball(gem, (.045, .026, .055), "Gem", 14, 9)
    b.leaf(gem + Vector((0, .004, -.05)), (0, -.12, -1), (0, -1, 0), .15, .05, .3, "Trim", lobes=2)

    # Mane: overlapping flame-shaped locks either side of the crest.
    n = 11
    for i in range(n):
        t = i / (n - 1)
        z = 1.13 - .66 * t
        for s in (-1, 1):
            root = on_skin((s * .022, -.02 + .05 * t, z - .02), (0, 1, .25), -.014)
            if not root:
                continue
            up = Vector((s * .20, .62 + .15 * t, .55 - .55 * t))
            out = Vector((s * .35, .25, -1))
            b.leaf(root, up, out, .185 + .05 * math.sin(math.pi * t), .044, 1.35, "Trim" if (i + (s > 0)) % 3 == 0 else "Body", thick=.014)
    return b.build(), 18


PIECES = {"Pawn": pawn, "Knight": knight, "Bishop": bishop, "Rook": rook, "Queen": queen, "King": king}


def main():
    what, models, previews = sys.argv[sys.argv.index("--") + 1:][:3]
    S.reset()
    if what == "lineup":
        x = 0
        for name in ("Rook", "Knight", "Bishop", "Queen", "King", "Pawn"):
            with bpy.data.libraries.load(os.path.join(previews, name + ".blend")) as (src, dst):
                dst.objects = [name]
            ob = dst.objects[0]
            S.preview_copy(ob, "ivory", (x, 0, 0), .45 if name == "Knight" else .15)
            S.preview_copy(ob, "obsidian", (x + .1, 1.5, 0), .45 if name == "Knight" else .15)
            x += 1.02
        floor = S.Builder("floor", ["Floor"])
        floor.box((2.5, 0, -.05), (30, 30, .1), "Floor")
        floor.build()
        S.look_material("Floor", (.10, .085, .075), 0, .45)
        S.render(os.path.join(previews, "lineup.png"), (2.6, -7.6, 2.5), (2.6, .5, .78), 46, (1400, 680), 16)
        return
    ob, chunks = PIECES[what]()
    shards = S.shatter(ob, chunks, seed=len(what) * 7)
    lods = S.with_lods(ob)
    S.export(lods, os.path.join(models, what + ".fbx"))
    S.export(shards, os.path.join(models, what + "_Shards.fbx"))
    top = max(v.co.z for v in ob.data.vertices)
    reach = max(math.hypot(v.co.x, v.co.y) for v in ob.data.vertices)
    info = {"piece": what, "tris": [S.tris(o.data) for o in lods], "height": round(top, 3), "radius": round(reach, 3),
            "shards": len(shards), "shard_tris": sum(S.tris(s.data) for s in shards)}
    for s in shards + lods[1:]:
        bpy.data.objects.remove(s)
    ob.name = what
    bpy.data.libraries.write(os.path.join(previews, what + ".blend"), {ob})
    print("RESULT " + json.dumps(info))


main()
