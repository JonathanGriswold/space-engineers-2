"""Can a player hit the click zones? Replays the game's test (RaycastEntityDetectorComponent and
BlockPhysicsUtils.RaycastBlockPrecisely, 4.1.1) against the finished meshes. Runs inside Blender:

    blender -b --python aimcheck.py -- <mesh.fbx> <collision.gltf> <full|insert>

The game first hits the block's simple collision shape, then the visible mesh. A mesh hit more than
1% of the ray (5 m, so 5 cm) in front of the collision shape doesn't count, and the ray goes on to
whatever stands behind the block. So nothing you should click may stick out further than that.
"""
import bpy, bmesh, sys, os, re, json, math, base64, struct
from mathutils import Vector, Matrix, Quaternion
from mathutils.bvhtree import BVHTree

mesh, collision, kind = sys.argv[sys.argv.index("--") + 1:]
RAY, TOLERANCE = 5.0, .01
# The clickable zones come from the plugin itself: name, centre, size, tilt (game coordinates). TZ as in build.ps1.
TZ = {"full": -.25, "insert": 0}[kind]
code = open(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "Game", "NewBlock.cs"), encoding="utf-8-sig").read()
code = code.split({"full": "new(Model,", "insert": "new(InsertModel,"}[kind], 1)[1].split("\n        new(", 1)[0]
three = lambda s: tuple(float(p) for p in s.split(","))
ZONES = [(m[1], three(m[2]), three(m[3]), float(m[4] or 0)) for m in
         re.finditer(r'Zone\("(\w+)", Opens\w+, \(([^)]+)\), \(([^)]+)\), "\w+"(?:, tilt: ([\d.]+))?\)', code)]
assert len(ZONES) >= 2, "no zones found in NewBlock.cs"
to_blender = lambda p: Vector((p[0] - .125, -(p[2] - TZ), p[1] - .125))


def collision_hulls(path):
    g = json.load(open(path, encoding="utf-8")); found = []
    data = [base64.b64decode(b["uri"].split(",", 1)[1]) if b["uri"].startswith("data:") else open(os.path.join(os.path.dirname(path), b["uri"]), "rb").read() for b in g["buffers"]]
    shapes = g["extensions"]["MSFT_collision_primitives"]["colliders"]

    def points(m):
        for p in g["meshes"][m]["primitives"]:
            a = g["accessors"][p["attributes"]["POSITION"]]; v = g["bufferViews"][a["bufferView"]]
            start = v.get("byteOffset", 0) + a.get("byteOffset", 0); step = v.get("byteStride", 12)
            for i in range(a["count"]): yield Vector(struct.unpack_from("<3f", data[v["buffer"]], start + i * step))

    def walk(i, parent):
        n = g["nodes"][i]
        q = n.get("rotation", (0, 0, 0, 1))
        here = parent @ (Matrix(n["matrix"]) if "matrix" in n else Matrix.LocRotScale(Vector(n.get("translation", (0, 0, 0))), Quaternion((q[3], *q[:3])), Vector(n.get("scale", (1, 1, 1)))))
        ref = n.get("extensions", {}).get("MSFT_rigid_bodies", {}).get("collider")
        if ref is not None:
            s = shapes[ref]
            if "convex" in s: pts = [here @ p for p in points(s["convex"]["mesh"])]
            elif "box" in s:
                h = [d / 2 for d in s["box"]["size"]]; pts = [here @ Vector((x * h[0], y * h[1], z * h[2])) for x in (-1, 1) for y in (-1, 1) for z in (-1, 1)]
            else: print("NO SHAPE", n.get("name")); pts = []
            if pts: found.append((n.get("name"), [Vector((p.x, -p.z, p.y)) for p in pts]))
        for c in n.get("children", []): walk(c, here)
    for r in g["scenes"][g.get("scene", 0)]["nodes"]: walk(r, Matrix())
    return found


def tree(verts, faces): return BVHTree.FromPolygons(verts, faces)


bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.wm.fbx_import(filepath=mesh)
verts, faces = [], []
for o in [o for o in bpy.data.objects if o.type == 'MESH']:
    o.data.calc_loop_triangles(); k = len(verts); verts += [o.matrix_world @ v.co for v in o.data.vertices]
    faces += [tuple(k + i for i in t.vertices) for t in o.data.loop_triangles]
visible, hulls = tree(verts, faces), []
for name, pts in collision_hulls(collision):
    b = bmesh.new()
    for p in pts: b.verts.new(p)
    bmesh.ops.convex_hull(b, input=b.verts); b.verts.ensure_lookup_table(); b.verts.index_update()
    lo, hi = ([f(p[i] for p in pts) for i in range(3)] for f in (min, max))
    print("HULL", name, "x %.3f..%.3f  y %.3f..%.3f  z %.3f..%.3f" % (lo[0], hi[0], lo[1], hi[1], lo[2], hi[2]))
    hulls.append(tree([v.co.copy() for v in b.verts], [[v.index for v in f.verts] for f in b.faces])); b.free()


def first(trees, eye, way):
    hits = [h for h in (t.ray_cast(eye, way, RAY) for t in trees) if h[0] is not None]
    return min(hits, key=lambda h: h[3])[3] if hits else None


def in_zone(eye, way, reach, zone):
    """Does the line from the eye to the visible hit touch the zone's box?"""
    _, at, size, tilt = zone; c = to_blender(at)
    turn = Matrix.Rotation(math.radians(tilt), 3, 'X')       # game X axis = Blender X axis
    e, w = turn.transposed() @ (eye - c), turn.transposed() @ way
    t0, t1 = 0.0, reach
    for i, h in enumerate((size[0] / 2, size[2] / 2, size[1] / 2)):
        if abs(w[i]) < 1e-9:
            if abs(e[i]) > h: return False
            continue
        a, b = sorted(((-h - e[i]) / w[i], (h - e[i]) / w[i])); t0, t1 = max(t0, a), min(t1, b)
    return t0 <= t1


bad = 0
for i, zone in enumerate(ZONES):
    name, at, size, tilt = zone; c = to_blender(at); turn = Matrix.Rotation(math.radians(tilt), 3, 'X')
    count = dict(ok=0, through=0, other=0, blocked=0); worst = 0
    for side in (-45, -30, -15, 0, 15, 30, 45):
        for up in (-10, 0, 15, 30, 45):
            for far in (.8, 1.6, 2.6):
                a, b = math.radians(side), math.radians(up)
                eye = c + far * Vector((math.sin(a) * math.cos(b), math.cos(a) * math.cos(b), math.sin(b)))
                for fu in (-.45, -.225, 0, .225, .45):
                    for fv in (-.45, -.2, 0, .2, .45):
                        target = c + turn @ Vector((fu * size[0], 0, fv * size[1])); way = (target - eye).normalized()
                        if way.dot(turn @ Vector((0, -1, 0))) < .4: continue       # nobody aims this flat along the surface
                        solid, seen = first(hulls, eye, way), first([visible], eye, way)
                        if seen is None: continue
                        if solid is None or solid / RAY - TOLERANCE >= seen / RAY:
                            count["through"] += 1; worst = max(worst, (solid - seen) if solid else 9); continue
                        hit = [z[0] for z in ZONES if in_zone(eye, way, seen, z)]
                        if hit and hit[-1] == name: count["ok"] += 1
                        elif (eye - target).length - seen > .12: count["blocked"] += 1      # something of the block stands in between
                        else: count["other"] += 1
    aimed = count["ok"] + count["through"] + count["other"]
    share = 100 * count["ok"] / max(aimed, 1)
    mid = c + Vector((0, 1.5, 0)); s, v = first(hulls, mid, Vector((0, -1, 0))), first([visible], mid, Vector((0, -1, 0)))
    print(f"ZONE {kind} {name}: {share:.0f}% of aims work  {count}  mesh is {100 * ((s if s else 9) - v):.1f} cm in front of the collision shape at the middle, farthest through-shot {100 * worst:.1f} cm along the view")
    # Through the block is what must not happen. Missing at the very rim of a zone is harmless (Keen's keyboard zone does).
    if count["through"] > .03 * aimed or share < 80: bad += 1
print("AIM", "OK" if not bad else f"PROBLEM in {bad} zone(s)")
