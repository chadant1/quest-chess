"""Builds the five selectable worlds as vertex-coloured, human-scale scenery.

blender --background --python build_worlds.py -- <Everest|Ocean|Volcano|Moon|Forest> <model dir> <preview dir>

Every world keeps a flat clearing of radius 9.5 m at z = 0, where the life-size battle board appears.
<World>.fbx holds the scenery. <World>_Near.fbx dresses the clearing and is hidden during battles.
"""
import json
import math
import os
import random
import sys

import bmesh
import bpy
from mathutils import Matrix, Vector, noise

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import sculpt as S  # noqa: E402

TAU = math.tau
CLEAR = 9.5


def mix(a, b, t):
    t = max(0, min(1, t))
    return tuple(x + (y - x) * t for x, y in zip(a, b))


def smooth(a, b, x):
    t = max(0, min(1, (x - a) / (b - a)))
    return t * t * (3 - 2 * t)


def fbm(x, y, z=0.0, octaves=5):
    return noise.fractal(Vector((x, y, z)), 1.0, 2.0, octaves)


def ridged(x, y, z=0.0, octaves=6):
    return noise.ridged_multi_fractal(Vector((x, y, z)), .9, 2.1, octaves, 1.0, 2.0)


class World(S.Builder):
    """Builder that also paints a colour on every vertex and keeps open sheets facing the way they were wound."""

    def __init__(self, name, slots, seed):
        super().__init__(name, slots)
        self.cols, self.open_faces, self.paint, self.rnd = [], set(), (1, 1, 1), random.Random(seed)

    def add(self, verts, faces, mat, open_sheet=False):
        first = len(self.faces)
        super().add(verts, faces, mat)
        self.cols += [self.paint(Vector(v)) if callable(self.paint) else self.paint for v in verts]
        if open_sheet:
            self.open_faces.update(range(first, len(self.faces)))

    def shade(self, mark, dark, light, z0, z1):
        """Repaint everything since mark() with a vertical gradient."""
        for i in range(mark, len(self.verts)):
            self.cols[i] = mix(dark, light, (self.verts[i].z - z0) / (z1 - z0))

    def roughen(self, mark, freq, amp):
        off = self.rnd.random() * 100
        for i in range(mark, len(self.verts)):
            v = self.verts[i]
            self.verts[i] = v + noise.noise_vector(Vector((v.x * freq + off, v.y * freq, v.z * freq))) * amp

    def terrain(self, mat, height, colour, r_in, r_out, rings, segs):
        verts, faces = [], []
        for i in range(rings + 1):
            r = r_in * (r_out / r_in) ** (i / rings)
            for a in range(segs):
                t = TAU * (a + .5 * (i % 2)) / segs
                x, y = r * math.cos(t), r * math.sin(t)
                verts.append(Vector((x, y, height(x, y, r))))
        for i in range(rings):
            for a in range(segs):
                b, p, q = (a + 1) % segs, i * segs, (i + 1) * segs
                if i % 2:
                    faces += [(p + a, q + b, p + b), (p + a, q + a, q + b)]
                else:
                    faces += [(p + a, q + a, p + b), (p + b, q + a, q + b)]
        verts.append(Vector((0, 0, height(0, 0, 0))))
        faces += [(len(verts) - 1, a, (a + 1) % segs) for a in range(segs)]
        slope = [0.0] * len(verts)
        for f in faces:
            n = (verts[f[1]] - verts[f[0]]).cross(verts[f[2]] - verts[f[0]])
            s = 1 - abs(n.z) / max(1e-9, n.length)
            for i in f:
                slope[i] = max(slope[i], s)
        keep, it = self.paint, iter(range(len(verts)))
        self.paint = lambda v: colour(v, slope[next(it)])
        self.add(verts, faces, mat, True)
        self.paint = keep

    def rock(self, c, r, mat, dark, light, rough=.45, segs=12, rows=8):
        m = self.mark()
        r = (r, r, r) if isinstance(r, (int, float)) else r
        self.ball((0, 0, 0), r, mat, segs, rows, Matrix.Rotation(self.rnd.random() * TAU, 3, "Z"))
        self.roughen(m, 1.1 / max(r), max(r) * rough)
        self.move(m, Matrix.Translation(c))
        self.shade(m, dark, light, c[2] - r[2], c[2] + r[2])

    def ring_spots(self, count, r0, r1):
        """Well spread random positions in an annulus."""
        for i in range(count):
            t = TAU * (i * .61803 + self.rnd.random() * .12)
            r = math.sqrt(self.rnd.uniform(r0 * r0, r1 * r1))
            yield Vector((r * math.cos(t), r * math.sin(t), 0))

    def build(self, smooth_angle=45):
        bm = bmesh.new()
        layer = bm.loops.layers.color.new("Col")
        vs = [bm.verts.new(v) for v in self.verts]
        closed = []
        for i, (f, m) in enumerate(zip(self.faces, self.mats)):
            try:
                face = bm.faces.new([vs[k] for k in f])
            except ValueError:
                continue
            face.material_index, face.smooth = m, True
            for loop, k in zip(face.loops, f):
                loop[layer] = (*self.cols[k], 1)
            if i not in self.open_faces:
                closed.append(face)
        bmesh.ops.recalc_face_normals(bm, faces=closed)
        bmesh.ops.triangulate(bm, faces=[f for f in bm.faces if len(f.verts) > 4])
        mesh = bpy.data.meshes.new(self.name)
        bm.to_mesh(mesh)
        bm.free()
        for s in self.slots:
            mesh.materials.append(S.material(s))
        mesh.set_sharp_from_angle(angle=math.radians(smooth_angle))
        S.box_uv(mesh, .5)
        ob = bpy.data.objects.new(self.name, mesh)
        bpy.context.scene.collection.objects.link(ob)
        return ob


def crystal(w, base, axis, length, r, mat, sides=6):
    axis = Vector(axis).normalized()
    u = axis.orthogonal().normalized()
    v = axis.cross(u)
    base = Vector(base)
    w.loft([[base + axis * (length * h) + (u * math.cos(TAU * i / sides) + v * math.sin(TAU * i / sides)) * r * k for i in range(sides)]
            for h, k in ((-.1, .75), (.15, 1), (.72, .82), (1, .03))], mat)


# ------------------------------------------------------------------ worlds
def everest():
    snow, blue, rock, dark = (.93, .96, 1), (.62, .76, .93), (.23, .21, .22), (.10, .095, .11)
    w = World("Everest", ["Ground", "Rock", "Cloth", "Glow"], 3)

    def height(x, y, r):
        base = .10 * fbm(x * .3, y * .3) * smooth(1.5, 6, r) if r < CLEAR else .10 * fbm(x * .3, y * .3)
        if r <= CLEAR:
            return base * .5
        t, d = math.atan2(y, x), r - CLEAR
        ridge = max(0, math.cos(1.5 * (t - .6))) ** 5                    # three knife-edge ridges
        fall = d * (1.25 - .85 * ridge) + 9 * smooth(0, 30, d) * (1 - ridge)
        crag = (ridged(x * .035, y * .035) - 1.1) * min(16, d * .33) + fbm(x * .16, y * .16) * min(2.4, d * .16)
        return base - fall * .92 + crag

    def colour(v, s):
        n = fbm(v.x * .25, v.y * .25, v.z * .25) * .16
        return mix(mix(snow, blue, .30 + n * 2 - v.z * .001), mix(rock, dark, .5 + n * 3), smooth(.40 + n, .58 + n, s))
    w.terrain("Ground", height, colour, CLEAR * .55, 420, 74, 150)

    # Distant Himalayan giants rising from the cloud sea.
    rnd = w.rnd
    for i in range(17):
        t = TAU * (i + rnd.random() * .6) / 17
        d, h, rad = rnd.uniform(620, 1500), rnd.uniform(330, 660), rnd.uniform(280, 480)
        cx, cy, off = d * math.cos(t), d * math.sin(t), rnd.random() * 50
        verts, faces, rows, segs = [], [], 20, 46
        arms, twist = rnd.choice((3, 4, 5)), rnd.random() * TAU
        for a in range(rows):
            k = a / (rows - 1)
            for b in range(segs):
                u = TAU * b / segs
                x, y = math.cos(u) * rad * k, math.sin(u) * rad * k
                spur = abs(math.sin(u * arms / 2 + twist + 1.2 * k)) ** .7
                n = ridged(x * .011 + off, y * .011, off, 5)
                verts.append(Vector((cx + x, cy + y, -430 + h * (1 - k) ** 1.05 * (1 - .42 * spur * min(1, k * 5) * (1 - k * .5)) + 62 * (n - 1) * min(1, k * 4) * (1 - k * .6))))
        for a in range(rows - 1):
            for b in range(segs):
                c = (b + 1) % segs
                faces.append((a * segs + b, (a + 1) * segs + b, (a + 1) * segs + c, a * segs + c))
        steep = [0.0] * len(verts)
        for f in faces:
            q = (verts[f[2]] - verts[f[0]]).cross(verts[f[3]] - verts[f[1]])
            for j in f:
                steep[j] += (1 - abs(q.z) / max(1e-9, q.length)) / 4
        haze, it = smooth(600, 1700, d) * .55, iter(steep)
        w.paint = lambda v: mix(mix(snow, (.17, .18, .25), smooth(.30, .52, next(it) + .5 * noise.noise(Vector((v.x * .02, v.y * .02, v.z * .035))))), (.66, .77, .92), haze)
        w.add(verts, faces, "Ground", True)
    w.paint = (1, 1, 1)

    # Blue ice blades and wind-carved rocks around the rim.
    for p in w.ring_spots(26, 10.6, 15):
        z = height(p.x, p.y, p.length)
        w.rock((p.x, p.y, z), (rnd.uniform(.5, 1.5), rnd.uniform(.5, 1.3), rnd.uniform(.4, 1.5)), "Rock", dark, mix(rock, snow, .8), .5)
    for p in w.ring_spots(9, 11, 14):
        z = height(p.x, p.y, p.length)
        for k in range(4):
            w.paint = lambda v: mix((.20, .52, .80), (.80, .95, 1), (v.z - z) / 2.6)
            crystal(w, p + Vector((rnd.uniform(-.5, .5), rnd.uniform(-.5, .5), z - .3)), (rnd.uniform(-.35, .35), rnd.uniform(-.35, .35), 1), rnd.uniform(1, 3), rnd.uniform(.15, .34), "Glow", 5)

    # Prayer flags strung from a summit pole.
    w.paint = (.22, .13, .08)
    top = Vector((-6.8, 6.8, 5.2))
    w.tube([(top.x, top.y, -.4), top], .07, "Rock", 8)
    w.rock((top.x, top.y, .1), (.9, .9, .6), "Rock", dark, (.55, .55, .58), .5)
    five = [(.04, .16, .62), (.92, .92, .90), (.72, .04, .05), (.03, .42, .14), (.95, .68, .05)]
    for end in ((-13.5, -2.5, 1.0), (2.8, 13.0, 1.2), (-12.6, 12.0, -1.0), (7.5, 11.0, .6)):
        a, b = top, Vector(end)
        line = [a.lerp(b, k / 24) - Vector((0, 0, 1.3 * math.sin(math.pi * k / 24))) for k in range(25)]
        w.paint = (.35, .30, .25)
        w.tube(line, .012, "Rock", 4)
        n = int((b - a).length / .48)
        for k in range(1, n):
            t = k / n
            p = a.lerp(b, t) - Vector((0, 0, 1.3 * math.sin(math.pi * t)))
            d = (b - a).normalized() * .19
            blow = Vector((.10, -.10, 0)) * rnd.uniform(.3, 1.4)
            w.paint = five[k % 5]
            grid = [p + d * x + Vector((0, 0, -.15 * y)) + blow * y * y * .25 * (1 + .5 * x) for y in range(4) for x in (-1, 0, 1)]
            w.add(grid, [(y * 3 + x, y * 3 + x + 1, y * 3 + x + 4, y * 3 + x + 3) for y in range(3) for x in range(2)], "Cloth", True)

    n = World("Everest_Near", ["Ground", "Rock", "Cloth", "Glow"], 4)
    for p in n.ring_spots(12, 2.6, 8.6):
        n.rock((p.x, p.y, -.05), (n.rnd.uniform(.2, .8), n.rnd.uniform(.2, .7), n.rnd.uniform(.12, .5)), "Rock", rock, snow, .5)
    for p in n.ring_spots(7, 3.4, 8.4):
        n.rock((p.x, p.y, -.12), (n.rnd.uniform(.9, 1.7), n.rnd.uniform(.7, 1.3), n.rnd.uniform(.2, .4)), "Ground", blue, snow, .15)
    return w, n, (.42, .62, .92), (-6, -8.5, 3.2)


def ocean():
    sand, sand2, rockc = (.80, .72, .53), (.48, .50, .43), (.17, .22, .24)
    corals = [(.95, .22, .28), (1, .48, .12), (.78, .16, .66), (.98, .74, .18), (.20, .72, .70), (.96, .42, .62)]
    w = World("Ocean", ["Ground", "Rock", "Kelp", "Coral", "Glow", "Wood"], 11)
    rnd = w.rnd

    def height(x, y, r):
        dunes = .06 * math.sin(x * 2.2 + 1.5 * fbm(x * .2, y * .2)) + .3 * fbm(x * .06, y * .06) * smooth(CLEAR, 18, r)
        return dunes * (.35 if r < CLEAR else 1) + 34 * smooth(42, 90, r) * (.55 + .5 * ridged(x * .02, y * .02)) - 5 * smooth(18, 40, r) * max(0, fbm(x * .03, y * .03, 7))

    w.terrain("Ground", height, lambda v, s: mix(mix(sand, sand2, .5 + 1.2 * fbm(v.x * .15, v.y * .15)), rockc, smooth(.16, .4, s)), CLEAR * .55, 130, 56, 130)

    def coral(b, p, s, col):
        kind = b.rnd.randrange(4)
        m = b.mark()
        if kind == 0:                                                   # antler coral
            def grow(a, d, r, depth):
                e = a + d
                b.tube([a, a + d * .5 + Vector((0, 0, .03)), e], lambda t: r * (1 - .35 * t), "Coral", 6)
                if depth:
                    for _ in range(3):
                        grow(e, (d + Vector((b.rnd.uniform(-1, 1), b.rnd.uniform(-1, 1), b.rnd.uniform(0, .7))) * d.length * .8) * .78, r * .66, depth - 1)
                else:
                    b.ball(e, r * .8, "Coral", 6, 4)
            grow(Vector((0, 0, -.05)), Vector((0, 0, .42)), .09, 3)
        elif kind == 1:                                                 # tube sponges
            for _ in range(6):
                x, y, h = b.rnd.uniform(-.32, .32), b.rnd.uniform(-.32, .32), b.rnd.uniform(.4, 1.2)
                k = b.mark()
                b.lathe([(.08, 0), (.11, h * .5), (.15, h), (.12, h + .03), (.08, h - .02), (.06, h * .6), (.001, h * .55)], "Coral", 12)
                b.move(k, Matrix.Translation((x, y, 0)) @ Matrix.Rotation(x * .7, 4, "Y") @ Matrix.Rotation(-y * .7, 4, "X"))
        elif kind == 2:                                                 # brain coral
            b.ball((0, 0, .12), (.6, .55, .45), "Coral", 26, 16)
            for i in range(m, len(b.verts)):
                v = b.verts[i]
                b.verts[i] = v * (1 + .07 * math.sin(16 * noise.noise(v * 3.2)))
        else:                                                           # stacked table coral
            for k in range(4):
                a, r = b.rnd.random() * TAU, b.rnd.uniform(.35, .75)
                q = b.mark()
                b.lathe([(.03, 0), (.05, .15), (r, .24), (r * 1.02, .27), (r * .6, .27), (.001, .22)], "Coral", 18)
                b.move(q, Matrix.Translation((.3 * math.cos(a), .3 * math.sin(a), k * .22)))
            b.roughen(m, 2.5, .06)
        b.move(m, Matrix.Translation(p) @ Matrix.Rotation(b.rnd.random() * TAU, 4, "Z") @ Matrix.Scale(s, 4))
        b.shade(m, tuple(c * .28 for c in col), mix(col, (1, 1, .9), .25), p.z, p.z + s * 1.3)

    for i, p in enumerate(w.ring_spots(46, 10.8, 24)):
        p.z = height(p.x, p.y, p.length)
        if i % 4 == 0:
            s = rnd.uniform(.8, 2.6)
            w.rock(p, (s, s * .85, s * .8), "Rock", (.05, .08, .09), (.26, .34, .31), .5)
            p.z += s * .55
        coral(w, p, rnd.uniform(.9, 2.1), corals[i % 6])

    # Kelp: long ribbons, swayed by the shader using vertex alpha-free height.
    for p in w.ring_spots(60, 14, 34):
        z0, h, a = height(p.x, p.y, p.length), rnd.uniform(6, 15), rnd.random() * TAU
        side, pts = Vector((math.cos(a), math.sin(a), 0)), []
        for k in range(13):
            t = k / 12
            c = Vector((p.x + .5 * math.sin(t * 5 + a), p.y + .5 * math.cos(t * 4 + a), z0 + h * t))
            wd = .26 * math.sin(math.pi * min(1, t * .9 + .08)) * (1 + .3 * math.sin(k * 2.3))
            pts += [c - side * wd, c + side * wd]
        w.paint = lambda v: mix((.03, .12, .05), (.38, .52, .10), (v.z - z0) / h)
        w.add(pts, [(k * 2, k * 2 + 1, k * 2 + 3, k * 2 + 2) for k in range(12)], "Kelp", True)

    # Drowned temple.
    stone, moss = (.60, .62, .55), (.16, .28, .22)
    for i in range(7):
        t = .75 + i * .23
        p = Vector((13.5 * math.cos(t), 13.5 * math.sin(t), 0))
        h = 5.4 if i not in (2, 5) else rnd.uniform(1.6, 3)
        m = w.mark()
        w.lathe([(.75, -.4), (.75, .2), (.62, .3), (.55, .45), (.47, h), (.001, h)], "Rock", 40, 14, .12, (.45, h - .02))
        if h > 5:
            w.lathe([(.47, h), (.66, h + .22), (.70, h + .3), (.001, h + .3)], "Rock", 24)
            w.box((0, 0, h + .42), (1.5, 1.5, .24), "Rock")
        w.move(m, Matrix.Translation(p) @ Matrix.Rotation(rnd.uniform(-.05, .05), 4, "X"))
        w.shade(m, moss, stone, 0, 4)
    m = w.mark()
    for i in (0, 3):
        t = .75 + i * .23 + .115
        w.box((13.5 * math.cos(t), 13.5 * math.sin(t), 6.25), (1.1, 3.9, .7), "Rock", Matrix.Rotation(t, 3, "Z"))
    w.shade(m, moss, stone, 4, 6.6)

    # Wrecked galleon: keel, ribs and planks.
    m = w.mark()
    for i in range(17):
        x = (i - 8) * 1.15
        wd = 3.1 * (1 - abs(x / 10.5) ** 2.6)
        hh = 3.6 + .035 * x * x
        for s in (-1, 1):
            if rnd.random() < .16:
                continue
            cut = rnd.uniform(.6, 1)
            w.tube([(x, s * wd * math.sin(math.pi / 2 * k / 8 * cut) ** .8, hh * (1 - math.cos(math.pi / 2 * k / 8 * cut)) * 1.1) for k in range(9)], .13, "Wood", 6)
    w.tube([(x * 1.2, 0, .035 * x * x * .6 - .1) for x in range(-9, 10)], .22, "Wood", 8)
    for row in range(1, 8):
        a = math.pi / 2 * row / 8
        for s in (-1, 1):
            i0 = rnd.randrange(0, 6)
            i1 = rnd.randrange(9, 17)
            pts = []
            for i in range(i0, i1):
                x = (i - 8) * 1.15
                pts.append((x, s * 3.1 * (1 - abs(x / 10.5) ** 2.6) * math.sin(a) ** .8 + s * .14, (3.6 + .035 * x * x) * (1 - math.cos(a)) * 1.1))
            w.loft([[Vector(q) + Vector((0, dy, dz)) for dy, dz in ((-.04, -.2), (.04, -.2), (.04, .2), (-.04, .2))] for q in pts], "Wood")
    w.tube([(1.5, 0, 0), (1.9, .5, 9.5)], lambda t: .24 * (1 - .45 * t), "Wood", 10)
    w.tube([(1.5, -2.6, 6.0), (2.0, 3.2, 7.1)], .11, "Wood", 8)
    w.move(m, Matrix.Translation((-19, 7.5, -.7)) @ Matrix.Rotation(1.15, 4, "Z") @ Matrix.Rotation(.33, 4, "X"))
    w.shade(m, (.055, .075, .05), (.30, .22, .13), -1, 8)

    n = World("Ocean_Near", ["Ground", "Rock", "Kelp", "Coral", "Glow", "Wood"], 13)
    for i, p in enumerate(n.ring_spots(15, 2.8, 8.6)):
        if i % 3 == 0:
            n.rock(p, (.5, .4, .35), "Rock", (.06, .09, .09), (.30, .38, .33), .5)
            p.z = .2
        coral(n, p, n.rnd.uniform(.35, .85), corals[(i + 2) % 6])
    for p in n.ring_spots(9, 2.0, 8):                                   # starfish
        m = n.mark()
        for k in range(5):
            n.tube([(0, 0, .02), (.10 * math.cos(TAU * k / 5), .10 * math.sin(TAU * k / 5), .03), (.19 * math.cos(TAU * k / 5 + .1), .19 * math.sin(TAU * k / 5 + .1), .015)], lambda t: .045 * (1 - .75 * t), "Coral", 6)
        n.move(m, Matrix.Translation(p))
        n.shade(m, (.75, .16, .05), (1, .55, .2), 0, .07)
    return w, n, (.02, .22, .36), (6.5, -9.5, 2.4)


def volcano():
    basalt, ash, hot = (.055, .05, .055), (.20, .18, .18), (1.0, .28, .02)
    w = World("Volcano", ["Ground", "Rock", "Lava", "Glow"], 21)
    rnd = w.rnd

    def height(x, y, r):
        rough = .10 * fbm(x * .5, y * .5) * (.3 if r < CLEAR else 1)
        edge = CLEAR + 3.4 + 2.0 * fbm(x * .11, y * .11, 3)
        shore = -7 * smooth(edge - .7, edge + 1.6, r)
        rim = 46 * smooth(75, 170, r) * (.35 + .55 * ridged(x * .013, y * .013))
        isles = 7.5 * smooth(.42, .62, fbm(x * .055, y * .055, 9) + .12) * smooth(19, 27, r)
        return rough + shore + rim + isles

    w.terrain("Ground", height, lambda v, s: mix(mix(basalt, ash, .5 + 1.4 * fbm(v.x * .2, v.y * .2)), hot, .85 * smooth(-1.9, -3.7, v.z) * smooth(110, 60, v.length)), CLEAR * .55, 260, 72, 150)

    w.paint = (1, 1, 1)
    ring = [Vector((r * math.cos(TAU * a / 48), r * math.sin(TAU * a / 48), -3.6)) for r in (8, 30, 80, 170) for a in range(48)]
    w.add(ring, [(i * 48 + a, (i + 1) * 48 + a, (i + 1) * 48 + (a + 1) % 48, i * 48 + (a + 1) % 48) for i in range(3) for a in range(48)], "Lava", True)

    # The great cone with lava rivers.
    cx, cy, segs, rows = 40, 215, 96, 26
    def cone(t, k, lift=0.0):
        r = 20 + 150 * k ** 1.35
        z = 128 * (1 - k) ** 1.25 - 8 + 9 * ridged(math.cos(t) * 2.2, math.sin(t) * 2.2, k * 2.2) * k ** .5 * (1 - .4 * k)
        return Vector((cx + (r + lift) * math.cos(t), cy + (r + lift) * math.sin(t), z + lift))
    verts = [cone(TAU * a / segs, i / (rows - 1)) for i in range(rows) for a in range(segs)]
    w.paint = lambda v: mix(ash, basalt, .4 + fbm(v.x * .03, v.y * .03, v.z * .05) * 2)
    w.add(verts, [(i * segs + a, (i + 1) * segs + a, (i + 1) * segs + (a + 1) % segs, i * segs + (a + 1) % segs) for i in range(rows - 1) for a in range(segs)], "Ground", True)
    w.paint = (1, 1, 1)
    for n_r, (t0, k0, k1, wide) in enumerate(((4.05, 0, 1, 3.4), (4.62, 0, 1, 4.6), (5.15, 0, .8, 2.8), (4.40, .30, 1, 2.4), (4.86, .42, 1, 2.6))):
        n_s, across, sheet = 60, 5, []
        for i in range(n_s + 1):
            k = k0 + (k1 - k0) * i / n_s
            t = t0 + .16 * fbm(k * 3.2, n_r * 7.0) + .05 * math.sin(k * 17 + n_r)
            half = wide * (.45 + .9 * k + .45 * noise.noise(Vector((k * 9, n_r * 3.0, 0)))) * min(1, 3 * (1 - i / n_s) + .35)
            r = 20 + 150 * k ** 1.35
            sheet += [cone(t + (x / 2 - 1) * half / r, k, 1.5 - .75 * abs(x / 2 - 1)) for x in range(across)]
        w.add(sheet, [(i * across + x, (i + 1) * across + x, (i + 1) * across + x + 1, i * across + x + 1) for i in range(n_s) for x in range(across - 1)], "Lava", True)
    w.add([Vector((cx + 21 * math.cos(TAU * a / 32), cy + 21 * math.sin(TAU * a / 32), 113)) for a in range(32)], [tuple(range(32))], "Lava", True)

    # Hexagonal basalt columns and obsidian spires.
    def columns(p, count, spread, tall):
        for i in range(count):
            q = i ** .5 * .62
            a = i * 2.39996
            x, y = p.x + q * math.cos(a) * spread, p.y + q * math.sin(a) * spread
            h = max(.4, tall * (1 - q / (count ** .5 * .62 + .4)) * rnd.uniform(.75, 1.2))
            m = w.mark()
            w.lathe([(.46, -5), (.46, h - .05), (.42, h), (.001, h)], "Rock", 6)
            w.move(m, Matrix.Translation((x, y, 0)))
            w.shade(m, mix(basalt, hot, .5), (.17, .16, .17), -4.5, max(1, h * .8))
    for t, c, tall in ((.35, 34, 6.5), (1.35, 26, 4.2), (2.45, 40, 8.5), (3.5, 24, 3.6), (5.3, 30, 5.5)):
        columns(Vector((13.4 * math.cos(t), 13.4 * math.sin(t), 0)), c, 1.25, tall)
    for p in w.ring_spots(20, 24, 62):
        w.paint = lambda v: mix(mix(basalt, hot, .75), (.035, .03, .045), (v.z + 4) / 5)
        crystal(w, (p.x, p.y, -5), (rnd.uniform(-.3, .3), rnd.uniform(-.3, .3), 1), rnd.uniform(8, 24), rnd.uniform(1, 2.7), "Rock", 5)
    # Natural arch across the lava.
    m = w.mark()
    w.tube([(-24 + 17 * math.cos(math.pi * k / 16), 14 + 5 * math.sin(math.pi * k / 16), -5 + 17 * math.sin(math.pi * k / 16)) for k in range(17)], lambda t: 2.9 - 1.5 * math.sin(math.pi * t), "Rock", 12)
    w.roughen(m, .35, 1.3)
    w.shade(m, mix(basalt, hot, .6), (.15, .13, .14), -4, 3)

    n = World("Volcano_Near", ["Ground", "Rock", "Lava", "Glow"], 23)
    for p in n.ring_spots(13, 2.7, 8.8):
        s = n.rnd.uniform(.2, .6)
        n.rock((p.x, p.y, 0), (s * 1.3, s, s), "Rock", basalt, ash, .6, 9, 6)
    for i in range(6):                                                  # glowing cracks
        a, p, pts = n.rnd.random() * TAU, None, []
        for k in range(9):
            r = 2.6 + k * .75
            a += n.rnd.uniform(-.13, .13)
            pts.append(Vector((r * math.cos(a), r * math.sin(a), .012)))
        side = [Vector((-q.y, q.x, 0)).normalized() * .055 * math.sin(math.pi * (k + .3) / 9) for k, q in enumerate(pts)]
        n.paint = (1, 1, 1)
        n.add([v for q, d in zip(pts, side) for v in (q + d, q - d)], [(k * 2, k * 2 + 1, k * 2 + 3, k * 2 + 2) for k in range(8)], "Lava", True)
    return w, n, (.16, .04, .02), (5, -9, 3.0)


def moon():
    pale, grey, deep = (.60, .55, .66), (.30, .27, .36), (.13, .11, .18)
    w = World("Moon", ["Ground", "Rock", "Glow", "Metal", "Planet", "Ring"], 31)
    rnd = w.rnd
    craters = [(26, 13, 11), (-30, 22, 15), (-20, -27, 8), (34, -30, 14), (6, 40, 12), (-52, -10, 17), (62, 30, 19), (14, -20, 4.5), (-15, 10, 3.2), (16, 17, 3), (-66, 60, 24), (0, -70, 22)]

    def height(x, y, r):
        z = (.06 * fbm(x * .5, y * .5) * (.35 if r < CLEAR else 1)) + 1.5 * fbm(x * .035, y * .035) * smooth(CLEAR, 22, r)
        for cx, cy, cr in craters:
            d = math.hypot(x - cx, y - cy) / cr
            if d < 1.9:
                z += cr * (.24 * (d * d - 1) if d < 1 else 0) + cr * .13 * math.exp(-((d - 1) / .24) ** 2)
        return z + 60 * smooth(95, 230, r) * max(0, ridged(x * .011, y * .011) - .75)

    w.terrain("Ground", height, lambda v, s: mix(mix(pale, grey, .5 + 1.5 * fbm(v.x * .08, v.y * .08)), deep, smooth(.08, .4, s)), CLEAR * .55, 340, 84, 150)
    for p in w.ring_spots(30, 10.6, 40):
        s = rnd.uniform(.3, 1.9)
        w.rock((p.x, p.y, height(p.x, p.y, p.length)), (s, s * .85, s * .7), "Rock", deep, pale, .55)
    neon = [((.05, .55, .75), (.55, 1, 1)), ((.45, .06, .75), (.95, .55, 1)), ((.05, .65, .40), (.60, 1, .75))]
    for i, p in enumerate(w.ring_spots(13, 11.5, 30)):
        z, (c0, c1) = height(p.x, p.y, p.length), neon[i % 3]
        for k in range(7):
            w.paint = lambda v: mix(c0, c1, (v.z - z) / 4)
            crystal(w, p + Vector((rnd.uniform(-.7, .7), rnd.uniform(-.7, .7), z - .3)), (rnd.uniform(-.7, .7), rnd.uniform(-.7, .7), 1), rnd.uniform(1, 5), rnd.uniform(.16, .5), "Glow")

    # A crashed rocket.
    m = w.mark()
    w.lathe(S.curve([(.9, 0), (1.35, 1.5), (1.45, 3.5), (1.2, 6), (.55, 8), (.001, 9)], 6), "Metal", 32)
    w.shade(m, (.62, .64, .70), (.90, .90, .94), 0, 7)
    w.paint = (.70, .07, .06)
    w.lathe(S.curve([(1.02, 6.75), (.62, 7.95), (.02, 9.12)], 6), "Metal", 32)
    for z in (1.4, 5.6):
        w.torus(1.36 if z < 3 else 1.25, .07, z, "Metal", 32, 6)
    for i in range(3):
        t = TAU * i / 3
        k = w.mark()
        w.loft([[(x, y, z) for x, z in ((.95, .2), (2.4, -1.3), (2.6, .1), (1.35, 2.6))] for y in (-.06, .06)], "Metal")
        w.move(k, Matrix.Rotation(t, 4, "Z"))
    w.paint = (.35, .9, 1)
    w.ball((0, -1.36, 4.6), (.42, .16, .42), "Glow", 18, 10)
    w.paint = (.75, .6, .25)
    k = w.mark()
    w.torus(.44, .07, 0, "Metal", 24, 6)
    w.move(k, Matrix.Translation((0, -1.38, 4.6)) @ Matrix.Rotation(math.pi / 2, 4, "X"))
    w.move(m, Matrix.Translation((-15, 10.5, .5)) @ Matrix.Rotation(-.5, 4, "Z") @ Matrix.Rotation(.75, 4, "Y"))

    # Ringed giant filling the sky.
    tilt = Matrix.Translation((-420, 900, 330)) @ Matrix.Rotation(.42, 4, "X") @ Matrix.Rotation(-.30, 4, "Y")
    bands = [(.86, .62, .40), (.95, .82, .62), (.70, .38, .26), (.98, .90, .76), (.80, .50, .36)]
    m = w.mark()
    w.paint = lambda v: mix(bands[int((v.z + 260) / 34 + .7 * math.sin(v.z * .09)) % 5], bands[int((v.z + 277) / 34) % 5], .45)
    w.ball((0, 0, 0), 260, "Planet", 64, 48)
    w.move(m, tilt)
    m, segs, radii = w.mark(), 96, [330, 365, 372, 430, 438, 520, 545]
    w.paint = lambda v: mix((.92, .80, .62), (.45, .36, .34), .5 + .5 * math.sin(v.length * .21))
    w.add([Vector((r * math.cos(TAU * a / segs), r * math.sin(TAU * a / segs), 0)) for r in radii for a in range(segs)],
          [(i * segs + a, (i + 1) * segs + a, (i + 1) * segs + (a + 1) % segs, i * segs + (a + 1) % segs) for i in (0, 2, 4, 5) for a in range(segs)], "Ring", True)
    w.move(m, tilt)

    n = World("Moon_Near", ["Ground", "Rock", "Glow", "Metal"], 33)
    for p in n.ring_spots(14, 2.6, 8.8):
        s = n.rnd.uniform(.1, .45)
        n.rock((p.x, p.y, 0), (s, s * .85, s * .7), "Rock", deep, pale, .5)
    for i, p in enumerate(n.ring_spots(6, 3.4, 8.2)):
        c0, c1 = neon[i % 3]
        for k in range(5):
            n.paint = lambda v: mix(c0, c1, v.z / .9)
            crystal(n, p + Vector((n.rnd.uniform(-.15, .15), n.rnd.uniform(-.15, .15), -.05)), (n.rnd.uniform(-.7, .7), n.rnd.uniform(-.7, .7), 1), n.rnd.uniform(.3, 1.0), n.rnd.uniform(.05, .11), "Glow")
    return w, n, (.012, .010, .03), (7, -9, 2.2)


def forest():
    moss, soil, bark, bark2 = (.13, .27, .06), (.16, .10, .05), (.13, .08, .05), (.34, .24, .15)
    leaves = [(.10, .30, .05), (.18, .42, .07), (.32, .50, .08), (.07, .24, .10)]
    w = World("Forest", ["Ground", "Rock", "Bark", "Leaves", "Glow", "Water"], 41)
    rnd = w.rnd

    def height(x, y, r):
        z = .05 * fbm(x * .5, y * .5) + 2.6 * fbm(x * .045, y * .045) * smooth(CLEAR, 26, r) + 24 * smooth(48, 110, r) * (.6 + .5 * fbm(x * .02, y * .02))
        return z - 1.7 * math.exp(-(((x - 17) ** 2 + (y - 6) ** 2) / 42) ** 2)

    w.terrain("Ground", height, lambda v, s: mix(mix(moss, soil, .42 + 1.5 * fbm(v.x * .22, v.y * .22)), (.24, .24, .2), smooth(.3, .6, s)), CLEAR * .55, 130, 52, 130)
    w.paint = (.10, .35, .33)
    w.add([Vector((17 + 8.2 * math.cos(TAU * a / 32), 6 + 8.2 * math.sin(TAU * a / 32), -.42)) for a in range(32)], [tuple(range(32))], "Water", True)

    def tree(p, s):
        z, h, bend = height(p.x, p.y, p.length), 15 * s, rnd.random() * TAU
        lean = Vector((math.cos(bend), math.sin(bend), 0)) * 1.4 * s
        m = w.mark()
        trunk = [Vector((p.x, p.y, z - .5)) + lean * (k / 9) ** 2 + Vector((0, 0, (h + .5) * k / 9)) for k in range(10)]
        w.tube(trunk, lambda t: s * (1.15 * (1 - t) ** 1.2 + .22 + .7 * math.exp(-t * 14)), "Bark", 14)
        for k in range(7):                                              # buttress roots
            a = TAU * (k + rnd.random() * .5) / 7
            d, l = Vector((math.cos(a), math.sin(a), 0)), s * rnd.uniform(2.2, 4)
            w.tube([Vector((p.x, p.y, z + 1.5 * s)) + d * s * .7, Vector((p.x, p.y, z + .45 * s)) + d * (s * .9 + l * .35), Vector((p.x, p.y, z - .02)) + d * (s + l * .7), Vector((p.x, p.y, z - .45)) + d * (s + l)],
                   lambda t: s * .36 * (1 - .75 * t), "Bark", 8)
        tips = [trunk[-1]]
        for k in range(7):
            t = .45 + .5 * k / 7
            a = k * 2.4 + bend
            b0 = trunk[int(t * 9)]
            tip = b0 + Vector((math.cos(a), math.sin(a), .55)) * s * rnd.uniform(3.6, 6)
            w.tube([b0, b0.lerp(tip, .5) + Vector((0, 0, -.35 * s)), tip], lambda u: s * .27 * (1 - .75 * u), "Bark", 7)
            tips.append(tip)
        w.roughen(m, .9, .20 * s)
        w.shade(m, mix(bark, moss, .5), bark2, z, z + h * .6)
        for tip in tips:                                                # leafy crowns made of small blades
            col = rnd.choice(leaves)
            for k in range(3):
                c = tip + Vector((rnd.uniform(-1.6, 1.6), rnd.uniform(-1.6, 1.6), rnd.uniform(-.5, 1.1))) * s
                r = s * rnd.uniform(1.4, 2.3)
                for q in range(26):
                    d = Vector((rnd.gauss(0, 1), rnd.gauss(0, 1), rnd.gauss(.15, .8))).normalized()
                    u = d.orthogonal().normalized()
                    u = Matrix.Rotation(rnd.random() * TAU, 3, d) @ u
                    v, o, l = d.cross(u), c + d * r * rnd.uniform(.65, 1), s * rnd.uniform(.55, 1.0)
                    w.paint = mix(tuple(x * .35 for x in col), mix(col, (.75, .85, .25), .25), .5 + .5 * d.z)
                    w.add([o - u * l, o - v * l * .5 + d * .15 * l, o + u * l - d * .3 * l, o + v * l * .5 + d * .15 * l], [(0, 1, 2, 3)], "Leaves", True)

    for t, d, s in ((.2, 21, 1.15), (.95, 17, .95), (1.6, 15.5, 1.3), (2.35, 18, 1.0), (2.95, 14.8, .9), (3.6, 17, 1.25), (4.25, 20, .95), (5.05, 16.5, 1.1), (5.75, 22, 1.2),
                    (.55, 33, 1.3), (1.3, 30, 1.1), (2.05, 32, 1.4), (2.75, 31, 1.2), (3.3, 34, 1.3), (4.0, 31, 1.2), (4.7, 33, 1.35), (5.4, 34, 1.2), (6.1, 36, 1.3)):
        tree(Vector((d * math.cos(t), d * math.sin(t), 0)), s)

    def mushroom(b, p, s, cap):
        m = b.mark()
        b.lathe(S.curve([(.16, -.1), (.12, .25), (.085, .7), (.10, 1.0)], 5), "Bark", 14)
        b.move(m, Matrix.Translation(p) @ Matrix.Scale(s, 4))
        b.shade(m, (.55, .50, .42), (.92, .90, .80), p.z, p.z + s)
        m = b.mark()
        b.lathe([(.001, .93), (.42, .88), (.56, .86)] + S.curve([(.57, .90), (.50, 1.08), (.30, 1.27), (.001, 1.36)], 5), "Glow", 26)
        b.move(m, Matrix.Translation(p) @ Matrix.Scale(s, 4))
        b.shade(m, cap, mix(cap, (1, 1, 1), .45), p.z + .85 * s, p.z + 1.4 * s)
    glow = [(.05, .55, .85), (.70, .15, .75), (.10, .75, .45), (.95, .45, .10)]
    for i, p in enumerate(w.ring_spots(34, 10.8, 25)):
        p.z = height(p.x, p.y, p.length)
        mushroom(w, p, rnd.choice((.5, .8, 1.2, 2.2, 3.2)), glow[i % 4])

    def fern(b, p, s):
        for k in range(8):
            a = TAU * (k + b.rnd.random() * .5) / 8
            out = Vector((math.cos(a), math.sin(a), 0))
            b.paint = lambda v: mix((.03, .13, .03), (.30, .55, .12), (v - p).length / (s * 1.1))
            b.leaf(p, (0, 0, 1), out, s * b.rnd.uniform(.8, 1.2), s * .11, 1.7, "Leaves", thick=.004, steps=6, lean=.35, lobes=4)
    for p in w.ring_spots(48, 10.4, 24):
        p.z = height(p.x, p.y, p.length)
        fern(w, p, rnd.uniform(.6, 1.6))

    # Standing stones with glowing runes.
    for i in range(9):
        t = TAU * (i + .5) / 9
        p, h = Vector((11.7 * math.cos(t), 11.7 * math.sin(t), 0)), rnd.uniform(2.6, 4)
        m = w.mark()
        w.box((0, 0, h / 2 - .3), (.7, 1.35, h + .6), "Rock", None, .78)
        w.move(m, Matrix.Rotation(t, 4, "Z") @ Matrix.Translation((11.7, 0, 0)) @ Matrix.Rotation(rnd.uniform(-.1, .1), 4, "X"))
        w.shade(m, (.12, .18, .08), (.44, .45, .42), 0, h * .7)
        w.paint = glow[2]
        inner = Vector((-math.cos(t), -math.sin(t), 0))
        side = Vector((-inner.y, inner.x, 0))
        for k in range(3):
            c = p + inner * .345 + Vector((0, 0, h * (.35 + .17 * k)))
            pts = [c + side * (.17 * math.cos(q * 2.1 + k)) + Vector((0, 0, .16 * math.sin(q * 1.7 + i))) for q in range(5)]
            w.tube(pts, .016, "Glow", 5)

    n = World("Forest_Near", ["Ground", "Rock", "Bark", "Leaves", "Glow", "Water"], 43)
    for p in n.ring_spots(20, 2.6, 8.8):
        fern(n, p, n.rnd.uniform(.25, .6))
    for i, p in enumerate(n.ring_spots(13, 2.4, 8.6)):
        mushroom(n, p, n.rnd.uniform(.15, .5), glow[i % 4])
    for p in n.ring_spots(7, 3, 8.6):
        s = n.rnd.uniform(.2, .5)
        n.rock(p, (s * 1.3, s, s * .7), "Rock", (.10, .16, .06), (.42, .43, .38), .4)
    return w, n, (.30, .42, .30), (5.5, -8.5, 2.4)


WORLDS = {"Everest": everest, "Ocean": ocean, "Volcano": volcano, "Moon": moon, "Forest": forest}
GLOWING = {"Lava": ((1, .22, .02), 6), "Glow": (None, 1.1), "Ring": (None, .5), "Planet": (None, .25)}


def preview(name, obs, sky, eye, previews):
    for ob in obs:
        for i, m in enumerate(ob.data.materials):
            m = ob.data.materials[i] = S.look_material("w" + m.name.split(".")[0], (1, 1, 1), 0, .7)
            nt = m.node_tree
            b = next(x for x in nt.nodes if x.type == "BSDF_PRINCIPLED")
            at = nt.nodes.new("ShaderNodeVertexColor")
            at.layer_name = "Col"
            nt.links.new(at.outputs[0], b.inputs["Base Color"])
            g = GLOWING.get(m.name[1:].split(".")[0])
            if g:
                b.inputs["Emission Strength"].default_value = g[1]
                if g[0]:
                    b.inputs["Emission Color"].default_value = (*g[0], 1)
                else:
                    nt.links.new(at.outputs[0], b.inputs["Emission Color"])
    sc = bpy.context.scene
    sun = bpy.data.lights.new("sun", "SUN")
    sun.energy, sun.color = {"Everest": (4, (1, .93, .82)), "Ocean": (2.2, (.5, .85, 1)), "Volcano": (.9, (1, .55, .35)), "Moon": (3, (1, .95, .9)), "Forest": (3.4, (1, .9, .65))}[name]
    so = bpy.data.objects.new("sun", sun)
    so.rotation_euler = (.85, .25, -.6)
    sc.collection.objects.link(so)
    wo = bpy.data.worlds.new("sky")
    sc.world = wo
    wo.use_nodes = True
    bg = next(x for x in wo.node_tree.nodes if x.type == "BACKGROUND")
    bg.inputs[0].default_value, bg.inputs[1].default_value = (*sky, 1), .9
    cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam"))
    cam.data.lens, cam.data.clip_end = 20, 4000
    cam.location = eye
    cam.rotation_euler = (Vector((-eye[0] * .5, 9, 3.2)) - Vector(eye)).to_track_quat("-Z", "Y").to_euler()
    sc.collection.objects.link(cam)
    sc.camera = cam
    sc.render.engine = "CYCLES"
    sc.cycles.samples, sc.cycles.use_denoising, sc.cycles.max_bounces = 10, True, 3
    sc.render.resolution_x, sc.render.resolution_y = 1000, 520
    sc.render.filepath = os.path.join(previews, "world_%s.png" % name)
    bpy.ops.render.render(write_still=True)


def main():
    name, models, previews = sys.argv[sys.argv.index("--") + 1:][:3]
    S.reset()
    far, near, sky, eye = WORLDS[name]()
    obs = [far.build(), near.build()]
    for ob in obs:
        S.export([ob], os.path.join(models, ob.name + ".fbx"))
    print("RESULT " + json.dumps({o.name: S.tris(o.data) for o in obs}))
    preview(name, obs, sky, eye, previews)


main()
