"""Small procedural sculpting kit shared by the QuestChess Blender scripts.

Units: 1.0 = one board square = 1 metre at battle scale. Models face -Y and stand on z = 0.
"""
import math
import random

import bmesh
import bpy
from mathutils import Matrix, Vector
from mathutils.bvhtree import BVHTree

TAU = math.tau


class Builder:
    """Collects closed parts, each with a material slot, into one mesh."""

    def __init__(self, name, slots):
        self.name, self.slots = name, slots
        self.verts, self.faces, self.mats = [], [], []

    def add(self, verts, faces, mat):
        o, m = len(self.verts), self.slots.index(mat)
        self.verts += [Vector(v) for v in verts]
        self.faces += [tuple(i + o for i in f) for f in faces]
        self.mats += [m] * len(faces)

    def loft(self, rings, mat, loop=False):
        """Skin equal-length closed rings. loop=True joins last to first, otherwise ends are capped."""
        n, k = len(rings[0]), len(rings)
        verts = [p for r in rings for p in r]
        faces = []
        for i in range(k if loop else k - 1):
            j = (i + 1) % k
            for a in range(n):
                b = (a + 1) % n
                faces.append((i * n + a, i * n + b, j * n + b, j * n + a))
        if not loop:
            faces.append(tuple(range(n)))
            faces.append(tuple(range((k - 1) * n, k * n)))
        self.add(verts, faces, mat)

    def lathe(self, profile, mat, segs=40, flutes=0, depth=0.0, zspan=(0, 0)):
        rings = []
        for r, z in profile:
            ring = []
            for a in range(segs):
                t = TAU * a / segs
                rr = max(r, 1e-4)
                if flutes and zspan[0] < z < zspan[1]:
                    fade = min(1, (z - zspan[0]) / .06, (zspan[1] - z) / .06)
                    rr *= 1 - depth * fade * abs(math.cos(t * flutes / 2)) ** 2
                ring.append((rr * math.cos(t), rr * math.sin(t), z))
            rings.append(ring)
        self.loft(rings, mat)

    def torus(self, radius, r, z, mat, segs=40, sides=8, squash=1.0):
        rings = []
        for a in range(segs):
            t = TAU * a / segs
            rings.append([((radius + r * math.cos(u)) * math.cos(t), (radius + r * math.cos(u)) * math.sin(t),
                           z + r * squash * math.sin(u)) for u in (TAU * i / sides for i in range(sides))])
        self.loft(rings, mat, loop=True)

    def ball(self, c, r, mat, segs=12, rows=8, rot=None):
        r = (r, r, r) if isinstance(r, (int, float)) else r
        verts, faces = [], []
        for i in range(1, rows):
            p = math.pi * i / rows
            for a in range(segs):
                t = TAU * a / segs
                verts.append(Vector((r[0] * math.sin(p) * math.cos(t), r[1] * math.sin(p) * math.sin(t), r[2] * math.cos(p))))
        top, bottom = len(verts), len(verts) + 1
        verts += [Vector((0, 0, r[2])), Vector((0, 0, -r[2]))]
        for i in range(rows - 2):
            for a in range(segs):
                b = (a + 1) % segs
                faces.append((i * segs + a, i * segs + b, (i + 1) * segs + b, (i + 1) * segs + a))
        for a in range(segs):
            b = (a + 1) % segs
            faces += [(top, b, a), (bottom, (rows - 2) * segs + a, (rows - 2) * segs + b)]
        if rot is not None:
            verts = [rot @ v for v in verts]
        self.add([v + Vector(c) for v in verts], faces, mat)

    def beads(self, radius, z, r, count, mat, phase=0.0):
        for i in range(count):
            t = TAU * (i + phase) / count
            self.ball((radius * math.cos(t), radius * math.sin(t), z), r, mat, 8, 5)

    def tube(self, pts, r, mat, sides=8, loop=False):
        pts = [Vector(p) for p in pts]
        n, rings, ref = len(pts), [], None
        for i, p in enumerate(pts):
            a = pts[(i - 1) % n] if loop or i else p
            b = pts[(i + 1) % n] if loop or i < n - 1 else p
            d = (b - a).normalized()
            if ref is None:
                ref = d.orthogonal().normalized()
            ref = (ref - d * ref.dot(d)).normalized()
            s = d.cross(ref)
            rr = r(i / max(1, n - 1)) if callable(r) else r
            rings.append([p + ref * rr * math.cos(TAU * k / sides) + s * rr * math.sin(TAU * k / sides) for k in range(sides)])
        self.loft(rings, mat, loop=loop)

    def leaf(self, base, up, out, length, width, curl, mat, thick=.012, steps=8, lean=0.0, lobes=0):
        """Closed acanthus / flame blade that grows along `up` and rolls over towards `out`."""
        up, out = Vector(up).normalized(), Vector(out).normalized()
        side = up.cross(out).normalized()
        p, rings = Vector(base), []
        for i in range(steps + 1):
            t = i / steps
            ang = lean + curl * t ** 1.8
            d = up * math.cos(ang) + out * math.sin(ang)
            nrm = out * math.cos(ang) - up * math.sin(ang)
            w = width * max(.04, (1 - t ** 3) * (.55 + .45 * math.sin(math.pi * min(1, t * 1.15))))
            if lobes:
                w *= 1 - .22 * (.5 - .5 * math.cos(TAU * lobes * t))
            th = thick * (1 - .6 * t)
            ridge = [(-1, .10), (-.5, .02), (0, .30), (.5, .02), (1, .10)]
            front = [p + side * (x * w) + nrm * (h * w + th) for x, h in ridge]
            back = [p + side * (x * w * .92) + nrm * (h * w * .4 - th) for x, h in reversed(ridge)]
            rings.append(front + back)
            p = p + d * (length / steps)
        self.loft(rings, mat)
        return p

    def leaves(self, radius, z, count, length, width, curl, mat, phase=0.0, lean=0.0, lobes=0):
        tips = []
        for i in range(count):
            t = TAU * (i + phase) / count
            out = Vector((math.cos(t), math.sin(t), 0))
            tips.append(self.leaf(out * radius + Vector((0, 0, z)), (0, 0, 1), out, length, width, curl, mat, lean=lean, lobes=lobes))
        return tips

    def arc_block(self, r0, r1, a0, a1, z0, z1, mat, steps=4):
        rings = []
        for i in range(steps + 1):
            t = a0 + (a1 - a0) * i / steps
            c, s = math.cos(t), math.sin(t)
            rings.append([(r0 * c, r0 * s, z0), (r1 * c, r1 * s, z0), (r1 * c, r1 * s, z1), (r0 * c, r0 * s, z1)])
        self.loft(rings, mat)

    def box(self, c, size, mat, rot=None, taper=1.0):
        x, y, z = (s / 2 for s in size)
        lo = [Vector(v) for v in ((-x, -y, -z), (x, -y, -z), (x, y, -z), (-x, y, -z))]
        hi = [Vector((v.x * taper, v.y * taper, z)) for v in lo]
        if rot is not None:
            lo, hi = [rot @ v for v in lo], [rot @ v for v in hi]
        c = Vector(c)
        self.loft([[v + c for v in lo], [v + c for v in hi]], mat)

    def arch_panel(self, angle, radius, z, w, h, depth, mat, grow=0.0):
        """Round-topped window lying against a cylinder of the given radius."""
        w, h0 = w / 2 + grow, h - w / 2
        outline = [(-w, -grow), (w, -grow)] + [(w * math.cos(math.pi * i / 8), h0 + w * math.sin(math.pi * i / 8)) for i in range(9)]
        out = Vector((math.cos(angle), math.sin(angle), 0))
        side = Vector((-out.y, out.x, 0))
        self.loft([[out * r + side * x + Vector((0, 0, z + y)) for x, y in outline] for r in (radius - depth, radius)], mat)

    def mark(self):
        return len(self.verts)

    def move(self, mark, matrix):
        """Transform every vertex added since mark()."""
        self.verts[mark:] = [matrix @ v for v in self.verts[mark:]]

    def add_mesh(self, mesh, mat):
        self.add([v.co for v in mesh.vertices], [tuple(p.vertices) for p in mesh.polygons], mat)

    def build(self, smooth_angle=38):
        bm = bmesh.new()
        vs = [bm.verts.new(v) for v in self.verts]
        for f, m in zip(self.faces, self.mats):
            try:
                face = bm.faces.new([vs[i] for i in f])
                face.material_index, face.smooth = m, True
            except ValueError:
                pass
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        mesh = bpy.data.meshes.new(self.name)
        bmesh.ops.triangulate(bm, faces=[f for f in bm.faces if len(f.verts) > 4])
        bm.to_mesh(mesh)
        bm.free()
        for s in self.slots:
            mesh.materials.append(material(s))
        mesh.set_sharp_from_angle(angle=math.radians(smooth_angle))
        box_uv(mesh)
        ob = bpy.data.objects.new(self.name, mesh)
        bpy.context.scene.collection.objects.link(ob)
        return ob


def curve(points, n=5):
    """Smooth Catmull-Rom profile through 2D control points."""
    out, p = [], [points[0]] + list(points) + [points[-1]]
    for i in range(1, len(p) - 2):
        for k in range(n):
            t = k / n
            out.append(tuple(.5 * (2 * p[i][j] + (p[i + 1][j] - p[i - 1][j]) * t
                                   + (2 * p[i - 1][j] - 5 * p[i][j] + 4 * p[i + 1][j] - p[i + 2][j]) * t * t
                                   + (3 * p[i][j] - p[i - 1][j] - 3 * p[i + 1][j] + p[i + 2][j]) * t ** 3) for j in (0, 1)))
    return out + [tuple(points[-1])]


def material(name):
    return bpy.data.materials.get(name) or bpy.data.materials.new(name)


def box_uv(mesh, scale=1.0):
    """World-scale box projection so tiling marble and metal textures work on every model."""
    uv = (mesh.uv_layers.active or mesh.uv_layers.new(name="UVMap")).data
    for p in mesh.polygons:
        n = p.normal
        axis = max(range(3), key=lambda i: abs(n[i]))
        a, b = ((1, 2), (0, 2), (0, 1))[axis]
        for li in p.loop_indices:
            co = mesh.vertices[mesh.loops[li].vertex_index].co
            uv[li].uv = (co[a] * scale, co[b] * scale)


def modified(mesh, *mods):
    """Apply modifiers given as (type, {settings}) to a mesh and return the resulting mesh."""
    ob = bpy.data.objects.new("tmp", mesh)
    bpy.context.scene.collection.objects.link(ob)
    for kind, settings in mods:
        m = ob.modifiers.new(kind, kind)
        for k, v in settings.items():
            setattr(m, k, v)
    dg = bpy.context.evaluated_depsgraph_get()
    result = bpy.data.meshes.new_from_object(ob.evaluated_get(dg))
    bpy.data.objects.remove(ob)
    return result


def tris(mesh):
    return sum(len(p.vertices) - 2 for p in mesh.polygons)


def shatter(ob, count, seed, target_tris=3200, voxel=.022):
    """Cut a solid copy of `ob` into Voronoi chunks. Outer faces keep their material, cuts get 'Core'."""
    src = ob.data
    solid = modified(src.copy(), ("REMESH", {"mode": "VOXEL", "voxel_size": voxel}))
    solid = modified(solid, ("DECIMATE", {"ratio": min(1, target_tris / max(1, tris(solid)))}))
    tree = BVHTree.FromPolygons([v.co for v in src.vertices], [tuple(p.vertices) for p in src.polygons])
    slots = [m.name for m in src.materials] + ["Core"]
    core = len(slots) - 1
    for p in solid.polygons:
        hit = tree.find_nearest(p.center)
        p.material_index = src.polygons[hit[2]].material_index if hit[2] is not None else 0

    rnd = random.Random(seed)
    pts = [p.center.copy() for p in solid.polygons]
    seeds = [rnd.choice(pts) * .75 + Vector((0, 0, rnd.choice(pts).z * .25))]
    while len(seeds) < count:  # spread the seeds out so chunks are similar in size
        cands = [Vector((c.x * .7, c.y * .7, c.z)) for c in rnd.sample(pts, 14)]
        seeds.append(max(cands, key=lambda c: min((c - s).length for s in seeds)))

    chunks = []
    for i, s in enumerate(seeds):
        bm = bmesh.new()
        bm.from_mesh(solid)
        for j, o in enumerate(seeds):
            if i == j or not bm.faces:
                continue
            res = bmesh.ops.bisect_plane(bm, geom=bm.verts[:] + bm.edges[:] + bm.faces[:], plane_co=(s + o) / 2,
                                         plane_no=(o - s).normalized(), clear_outer=True)
            cut = [e for e in res["geom_cut"] if isinstance(e, bmesh.types.BMEdge)]
            if cut:
                for f in bmesh.ops.holes_fill(bm, edges=cut, sides=0)["faces"]:
                    f.material_index, f.smooth = core, False
        if len(bm.faces) < 4:
            bm.free()
            continue
        bmesh.ops.triangulate(bm, faces=bm.faces)
        me = bpy.data.meshes.new("%s_Shard%02d" % (ob.name, len(chunks)))
        bm.to_mesh(me)
        bm.free()
        for n in slots:
            me.materials.append(material(n))
        box_uv(me)
        lo = Vector([min(v.co[k] for v in me.vertices) for k in range(3)])
        hi = Vector([max(v.co[k] for v in me.vertices) for k in range(3)])
        c = (lo + hi) / 2
        me.transform(Matrix.Translation(-c))
        piece = bpy.data.objects.new(me.name, me)
        piece.location = c
        bpy.context.scene.collection.objects.link(piece)
        chunks.append(piece)
    return chunks


def with_lods(ob, ratios=(.28, .07)):
    """Rename to _LOD0 and add simplified copies; Unity builds a LODGroup from the names."""
    base, out = ob.name, [ob]
    for i, r in enumerate(ratios):
        me = modified(ob.data.copy(), ("DECIMATE", {"ratio": r}))
        me.set_sharp_from_angle(angle=math.radians(50))
        lod = bpy.data.objects.new("%s_LOD%d" % (base, i + 1), me)
        bpy.context.scene.collection.objects.link(lod)
        out.append(lod)
    ob.name = base + "_LOD0"
    return out


def export(objects, path):
    bpy.ops.object.select_all(action="DESELECT")
    for o in objects:
        o.hide_set(False)
        o.select_set(True)
    bpy.context.view_layer.objects.active = objects[0]
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, apply_scale_options="FBX_SCALE_ALL",
                             bake_space_transform=True, object_types={"MESH"}, use_mesh_modifiers=False,
                             mesh_smooth_type="FACE", use_tspace=False, add_leaf_bones=False, bake_anim=False)


def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)


# ---------------------------------------------------------------- preview rendering
LOOKS = {
    "ivory": {"Body": ((.83, .76, .62), 0, .28), "Trim": ((1.0, .66, .22), 1, .22), "Gem": ((.02, .12, .75), .1, .06), "Core": ((.9, .85, .75), 0, .8)},
    "obsidian": {"Body": ((.022, .02, .03), 0, .16), "Trim": ((.85, .36, .20), 1, .25), "Gem": ((.8, .01, .02), .1, .06), "Core": ((.12, .03, .03), 0, .8)},
}


def look_material(name, rgb, metal, rough):
    m = material(name)
    m.use_nodes = True
    b = next(n for n in m.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    b.inputs["Base Color"].default_value = (*rgb, 1)
    b.inputs["Metallic"].default_value = metal
    b.inputs["Roughness"].default_value = rough
    return m


def preview_copy(ob, look, loc, rot=0.0):
    me = ob.data.copy()
    for i, m in enumerate(me.materials):
        base = m.name.split(".")[0]
        if base in LOOKS[look]:
            me.materials[i] = look_material(look + base, *LOOKS[look][base])
    c = bpy.data.objects.new("preview", me)
    c.location, c.rotation_euler = loc, (0, 0, rot)
    bpy.context.scene.collection.objects.link(c)
    return c


def render(path, eye, target, lens=50, size=(1500, 800), samples=40):
    sc = bpy.context.scene
    world = sc.world or bpy.data.worlds.new("World")
    sc.world = world
    world.use_nodes = True
    bg = next((n for n in world.node_tree.nodes if n.type == "BACKGROUND"), None)
    if bg:
        bg.inputs[0].default_value, bg.inputs[1].default_value = (.35, .42, .55, 1), .5
    for loc, energy, sz, col in (((-5, -6, 7), 900, 4, (1, .93, .82)), ((6, -4, 4), 380, 5, (.75, .85, 1)), ((1, 6, 5), 700, 4, (1, .8, .6))):
        l = bpy.data.lights.new("key", "AREA")
        l.energy, l.size, l.color = energy, sz, col
        lo = bpy.data.objects.new("key", l)
        lo.location = Vector(target) + Vector(loc)
        lo.rotation_euler = (-Vector(loc)).to_track_quat("-Z", "Y").to_euler()
        sc.collection.objects.link(lo)
    cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam"))
    cam.data.lens = lens
    cam.location = eye
    cam.rotation_euler = (Vector(target) - Vector(eye)).to_track_quat("-Z", "Y").to_euler()
    sc.collection.objects.link(cam)
    sc.camera = cam
    sc.render.engine = "CYCLES"
    sc.cycles.samples, sc.cycles.use_denoising = samples, True
    sc.render.resolution_x, sc.render.resolution_y = size
    sc.view_settings.view_transform = "AgX"
    sc.render.filepath = path
    bpy.ops.render.render(write_still=True)
