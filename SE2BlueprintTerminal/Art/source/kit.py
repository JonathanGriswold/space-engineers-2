"""Small modelling kit for the Blueprint Terminal models. Runs inside Blender.

Front of a block = Blender +Y (game -Z). Somebody facing the front has +X on their left, so
everything here is laid out in "front view" coordinates: u = to the viewer's right (= -X), v = up.
"""
import bpy, math, os
from mathutils import Vector, geometry

SDK = os.environ.get("SE2_MOD_SDK", r"C:\Program Files (x86)\Steam\steamapps\common\Space Engineers 2 - Mod SDK") + r"\GameData\Vanilla\Assets\Blocks"
METAL, DARK, CHROME, PARTS, STICKERS, FONT = ("PaintedMetalColorable", "PaintedMetalDarker", "Chrome",
    "AtlasDecal_Parts02", "AtlasDecal_Stickers02", "AtlasFont_BarlowCondensed")

# Solid colour bands in the sticker atlas (v of the middle of the band).
BLUE, WHITE, BLACK, AMBER = .9107, .8867, .8787, .9027

# Letters in the font atlas: u0, v0, u1, v1 (clean white quadrant). Filled by measure_font().
GLYPHS = {}


def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def load(path):
    before = set(bpy.data.objects)
    bpy.ops.wm.fbx_import(filepath=path)
    return [o for o in bpy.data.objects if o not in before and o.type == 'MESH']


def bounds(o):
    pts = [o.matrix_world @ v.co for v in o.data.vertices]
    return (Vector(min(p[i] for p in pts) for i in range(3)), Vector(max(p[i] for p in pts) for i in range(3)))


def base(m):
    return m.name.split('.')[0] if m else ''


def material(name):
    for m in bpy.data.materials:
        if m.name == name: return m
    for m in bpy.data.materials:
        if base(m) == name: return m
    return bpy.data.materials.new(name)


def add(name, verts, faces, uvs, mat, section=None):
    """verts in front view (u, v, depth y); faces wound counter-clockwise as the viewer sees them."""
    me = bpy.data.meshes.new(name)
    me.from_pydata([(-u, y, v) for u, v, y in verts], [], faces)
    layer = me.uv_layers.new(name="UVMap")
    i = 0
    for f in faces:
        for k in range(len(f)):
            layer.data[i].uv = uvs[i]; i += 1
    me.materials.append(material(mat)); me.update()
    o = bpy.data.objects.new(name, me); bpy.context.scene.collection.objects.link(o)
    if section: o["SECTION"] = section
    return o


def quad(name, u0, v0, u1, v1, y, uv, mat, section=None):
    a, b, c, d = uv
    return add(name, [(u0, v0, y), (u1, v0, y), (u1, v1, y), (u0, v1, y)], [(0, 1, 2, 3)], [(a, b), (c, b), (c, d), (a, d)], mat, section)


def boxmap(u, v, y, n):
    s = .4  # texture repeats per metre, as on Keen's own painted metal
    if abs(n[2]) >= max(abs(n[0]), abs(n[1])): return (u * s, v * s)
    if abs(n[0]) >= abs(n[1]): return (y * s, v * s)
    return (u * s, y * s)


def plate(name, outline, y0, y1, bevel, mat, section=None, s=1.0):
    """A slab with this outline (front view, counter-clockwise), from depth y0 out to y1, front edge bevelled."""
    n = len(outline); rings = [(y0, 0.0), (y1 - bevel, 0.0), (y1, bevel)] if bevel else [(y0, 0.0), (y1, 0.0)]
    verts = []
    for y, inset in rings: verts += [(*p, y) for p in shrink(outline, inset)]
    faces = []
    for r in range(len(rings) - 1):
        for i in range(n):
            j = (i + 1) % n; faces.append((r * n + i, r * n + j, (r + 1) * n + j, (r + 1) * n + i))
    top = (len(rings) - 1) * n; faces.append(tuple(range(top, top + n)))
    uvs = []
    for f in faces:
        a, b, c = (Vector(verts[f[k]]) for k in (0, 1, 2)); nrm = (b - a).cross(c - a)
        uvs += [boxmap(*verts[k], nrm) for k in f]
    return add(name, verts, faces, uvs, mat, section)


def shrink(outline, d):
    if not d: return list(outline)
    out, n = [], len(outline)
    for i in range(n):
        p, q, r = (Vector(outline[(i + k) % n]) for k in (-1, 0, 1))
        a, b = (q - p).normalized(), (r - q).normalized()
        na, nb = Vector((-a.y, a.x)), Vector((-b.y, b.x))
        m = (na + nb) / (1 + na.dot(nb)); out.append(tuple(q + m * d))
    return out


def rect(u0, v0, u1, v1, cut=0.0):
    if not cut: return [(u0, v0), (u1, v0), (u1, v1), (u0, v1)]
    return [(u0 + cut, v0), (u1 - cut, v0), (u1, v0 + cut), (u1, v1 - cut), (u1 - cut, v1), (u0 + cut, v1), (u0, v1 - cut), (u0, v0 + cut)]


def frame(name, outer, inner, y0, y1, yin, mat, section=None):
    """A raised rim between two outlines with the same number of corners. Its inside wall goes back to yin."""
    n = len(outer); b = min(.006, (y1 - y0) / 3)
    rings = [(outer, y0), (outer, y1 - b), (shrink(outer, b), y1), (inner, y1), (inner, yin)]
    verts = [(*p, y) for ring, y in rings for p in ring]
    faces = [(r * n + i, r * n + (i + 1) % n, (r + 1) * n + (i + 1) % n, (r + 1) * n + i) for r in range(len(rings) - 1) for i in range(n)]
    uvs = []
    for f in faces:
        a, b_, c = (Vector(verts[f[k]]) for k in (0, 1, 2)); nrm = (b_ - a).cross(c - a)
        uvs += [boxmap(*verts[k], nrm) for k in f]
    return add(name, verts, faces, uvs, mat, section)


def bar(name, u0, u1, v, y, r, sides, mat, section=None):
    """A horizontal round bar with hard ends."""
    ring = [(v + r * math.cos(2 * math.pi * i / sides), y + r * math.sin(2 * math.pi * i / sides)) for i in range(sides)]
    ends = [(u, a, b) for u in (u0, u1) for a, b in ring]; verts = ends + ends; n = sides
    faces = [(i, (i + 1) % n, (i + 1) % n + n, i + n) for i in range(n)] + [tuple(reversed(range(2 * n, 3 * n))), tuple(range(3 * n, 4 * n))]
    uvs = []
    for i in range(n): a, b = i / n * .2, (i + 1) / n * .2; uvs += [(u0 * .7, a), (u0 * .7, b), (u1 * .7, b), (u1 * .7, a)]
    for f in faces[n:]: uvs += [(verts[k][1] * .7, verts[k][2] * .7) for k in f]
    o = add(name, verts, faces, uvs, mat, section)
    for p in o.data.polygons[:n]: p.use_smooth = True
    return o


def solid(v):
    """A tiny patch of one solid colour in the sticker atlas."""
    return (.30, v - .0008, .3016, v + .0008)


def shapes(name, y, sheet, polys, back, front, section=None):
    """Flat artwork: polygons in one colour on a sheet of another, cut so that nothing overlaps."""
    pts, faces = [], []
    for poly in [sheet] + polys: faces.append(list(range(len(pts), len(pts) + len(poly)))); pts += [Vector(p) for p in poly]
    vs, _, fs, _, _, src = geometry.delaunay_2d_cdt(pts, [], faces, 1, 1e-5)
    out = {back: [], front: []}
    for f, s in zip(fs, src): out[front if any(k > 0 for k in s) else back].append(f)
    objs = []
    for colour, tris in out.items():
        if not tris: continue
        used = sorted({i for t in tris for i in t}); at = {k: i for i, k in enumerate(used)}
        a, b, c, d = solid(colour); w = [(p.x, p.y) for p in vs]; lo = [min(p[k] for p in w) for k in (0, 1)]; hi = [max(p[k] for p in w) for k in (0, 1)]
        uv = lambda p: (a + (c - a) * (p[0] - lo[0]) / (hi[0] - lo[0]), b + (d - b) * (p[1] - lo[1]) / (hi[1] - lo[1]))
        faces = [tuple(at[i] for i in t) for t in tris]
        for i, t in enumerate(faces):
            p, q, r = (w[used[k]] for k in t)
            if (q[0] - p[0]) * (r[1] - p[1]) - (q[1] - p[1]) * (r[0] - p[0]) < 0: faces[i] = t[::-1]
        objs.append(add(f"{name}_{int(colour * 1000)}", [(*w[i], y) for i in used], faces, [uv(w[used[k]]) for t in faces for k in t], STICKERS, section))
    return objs


def stroke(p, q, w):
    """A line as a thin polygon."""
    p, q = Vector(p), Vector(q); d = (q - p).normalized() * w / 2; n = Vector((-d.y, d.x))
    return [tuple(p - d - n), tuple(q + d - n), tuple(q + d + n), tuple(p - d + n)]


def measure_font(path):
    """Find each letter's box in the font atlas by flood fill from a point inside it (1024 px picture, clean white quadrant)."""
    import numpy as np
    im = bpy.data.images.load(path); im.colorspace_settings.name = 'Non-Color'
    w, h = im.size; a = np.empty(w * h * 4, np.float32); im.pixels.foreach_get(a)
    on = a.reshape(h, w, 4)[::-1, :, 3] > .4; k = w // 1024
    # letter: any pixel box (x0, y0, x1, y1) that touches this letter only
    near = {'B': (883, 250, 889, 262), 'L': (763, 330, 768, 340), 'U': (918, 90, 923, 120), 'E': (728, 330, 733, 350), 'P': (967, 250, 972, 262), 'R': (924, 250, 929, 262),
            'I': (984, 320, 1014, 340), 'N': (748, 260, 753, 280), 'T': (846, 260, 852, 280), 'M': (518, 260, 523, 280), 'A': (581, 290, 596, 294), 'S': (712, 100, 717, 108),
            'O': (570, 120, 576, 130), 'G': (658, 120, 663, 130), 'C': (615, 120, 620, 130), 'D': (518, 340, 523, 350)}
    for ch, (x0, y0, x1, y1) in near.items():
        ys, xs = np.nonzero(on[y0 * k:y1 * k, x0 * k:x1 * k])
        if not len(ys): raise RuntimeError(f"no ink for {ch}")
        todo = [(int(ys[0]) + y0 * k, int(xs[0]) + x0 * k)]; seen = set(todo); X0 = Y0 = 10 ** 9; X1 = Y1 = 0
        while todo:
            y, x = todo.pop(); X0, X1, Y0, Y1 = min(X0, x), max(X1, x), min(Y0, y), max(Y1, y)
            for ny, nx in ((y + 1, x), (y - 1, x), (y, x + 1), (y, x - 1)):
                if 0 <= ny < h and 0 <= nx < w and on[ny, nx] and (ny, nx) not in seen: seen.add((ny, nx)); todo.append((ny, nx))
        GLYPHS[ch] = ((X0 - 1) / w, 1 - (Y1 + 2) / h, (X1 + 2) / w, 1 - (Y0 - 1) / h)
    bpy.data.images.remove(im)


def text(name, s, u, v, height, y, gap=.16, space=.42, align='centre', turn=None, section=None, fit=None):
    """A line of capitals; v = baseline. Letters are quads on the font atlas. turn = own mapping (u, v) -> world."""
    cap = GLYPHS['E'][3] - GLYPHS['E'][1]; size = lambda ch: (GLYPHS[ch][2] - GLYPHS[ch][0]) / cap
    total = sum(space if ch == ' ' else size(ch) for ch in s) + gap * (len(s) - 1)
    if fit and total * height > fit: height = fit / total
    x = u - {'centre': total * height / 2, 'left': 0, 'right': total * height}[align]; verts, faces, uvs = [], [], []
    for ch in s:
        if ch == ' ': x += (space + gap) * height; continue
        a, b, c, d = GLYPHS[ch]; w, h = size(ch) * height, (d - b) / cap * height; low = v - (h - height) / 2; i = len(verts)
        verts += [(x, low, y), (x + w, low, y), (x + w, low + h, y), (x, low + h, y)]; faces.append((i, i + 1, i + 2, i + 3)); uvs += [(a, b), (c, b), (c, d), (a, d)]; x += w + gap * height
    o = add(name, verts, faces, uvs, FONT, section)
    if turn:
        for p in o.data.vertices: p.co = turn(-p.co.x, p.co.z)
        o.data.update()
    return o


def export(path):
    for o in bpy.data.objects:
        for k in ("ant_landscape", "radial_duplicator"):
            if k in o: del o[k]
        if o.type == 'MESH' and "ant_landscape" in o.data: del o.data["ant_landscape"]
    bpy.ops.export_scene.fbx(filepath=path, object_types={'MESH'}, use_custom_props=True, mesh_smooth_type='FACE', use_tspace=True,
        add_leaf_bones=False, bake_anim=False, axis_forward='-Z', axis_up='Y', apply_scale_options='FBX_SCALE_UNITS')


def triangles():
    return sum(len(p.vertices) - 2 for o in bpy.data.objects if o.type == 'MESH' for p in o.data.polygons)
