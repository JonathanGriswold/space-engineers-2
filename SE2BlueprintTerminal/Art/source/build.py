"""Builds one detail level of one of the two terminals from Keen's Mod SDK meshes plus our own parts.

blender -b --factory-startup -P build.py -- full|insert <detail level 0-3> <out.fbx>
"""
import sys, os
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from kit import *
import bmesh

NAME = "BLUEPRINT TERMINAL"
SCREEN, DRAWER = "Terminal01", "Drawer"


def drop(test):
    """Delete the faces of the loaded meshes for which test(material, centre) holds."""
    n = 0
    for o in [o for o in bpy.data.objects if o.type == 'MESH']:
        mats = [base(s.material) for s in o.material_slots]; bm = bmesh.new(); bm.from_mesh(o.data)
        gone = [f for f in bm.faces if test(mats[f.material_index], o.matrix_world @ f.calc_center_median())]
        if gone:
            n += len(gone); bmesh.ops.delete(bm, geom=gone, context='FACES')
            if len(bm.faces): bm.to_mesh(o.data)
            else: bpy.data.objects.remove(o)
        bm.free()
    return n


def ship(u, v, s):
    """Side view of a small ship as line segments, about 1.0 wide, centred on (u, v)."""
    hull = [(-.46, -.05), (-.40, .03), (-.22, .06), (-.12, .15), (.06, .15), (.14, .07), (.36, .07), (.36, .12), (.46, .12), (.46, -.10), (.36, -.10), (.36, -.06), (.20, -.13), (-.30, -.13), (-.46, -.05)]
    lines = list(zip(hull, hull[1:]))
    lines += [((-.12, .15), (-.07, .06)), ((-.22, .06), (.14, .07)), ((.36, .07), (.36, -.06)), ((-.40, .03), (-.30, -.13)), ((-.18, -.13), (-.18, -.19)), ((-.24, -.19), (-.12, -.19)), ((.12, -.13), (.12, -.19)), ((.06, -.19), (.18, -.19))]
    return [((u + a * s, v + b * s), (u + c * s, v + d * s)) for (a, b), (c, d) in lines]


def blueprint(name, u0, v0, u1, v1, y, detail):
    """The blue sheet with a white drawing on it."""
    if detail >= 3: return [quad(name, u0, v0, u1, v1, y, solid(BLUE), STICKERS)]
    w, h = u1 - u0, v1 - v0; m = .018; polys = []
    size = min(w * .74, h * 1.75); cu, cv = u0 + w * .44, v0 + h * .54
    thick = .005 if detail < 2 else .007
    polys += [stroke(a, b, thick) for a, b in ship(cu, cv, size)]
    if detail < 2:
        edge = [(u0 + m, v0 + m), (u1 - m, v0 + m), (u1 - m, v1 - m), (u0 + m, v1 - m)]
        polys += [stroke(edge[i], edge[(i + 1) % 4], .003) for i in range(4)]
        # dimension lines under and beside the ship, title block in the corner
        a, b, low = cu - size * .46, cu + size * .46, cv - size * .25
        polys += [stroke((a, low), (b, low), .0025), stroke((a, low - .012), (a, low + .012), .0025), stroke((b, low - .012), (b, low + .012), .0025)]
        side, lo, hi = cu + size * .56, cv - size * .19, cv + size * .15
        polys += [stroke((side, lo), (side, hi), .0025), stroke((side - .012, lo), (side + .012, lo), .0025), stroke((side - .012, hi), (side + .012, hi), .0025)]
        tu, tv = u1 - m - .15, v0 + m + .062
        polys += [stroke((tu, v0 + m), (tu, tv), .0025), stroke((tu, tv), (u1 - m, tv), .0025), stroke((tu, tv - .031), (u1 - m, tv - .031), .0025)]
    if detail == 0:
        step = .046; i = 1
        while u0 + m + i * step < u1 - m: polys.append(stroke((u0 + m + i * step, v0 + m), (u0 + m + i * step, v1 - m), .0007)); i += 1
        i = 1
        while v0 + m + i * step < v1 - m: polys.append(stroke((u0 + m, v0 + m + i * step), (u1 - m, v0 + m + i * step), .0007)); i += 1
    return shapes(name, y, rect(u0, v0, u1, v1), polys, BLUE, WHITE)


def screws(name, spots, r, y, section=None):
    for i, (u, v) in enumerate(spots): quad(f"{name}{i}", u - r, v - r, u + r, v + r, y, (.0020, .9760, .0235, .9975), PARTS, section)


def screen(w, low, h, y):
    """A display as Keen builds them: the standard picture, and right in front of it the part the game draws on.
    The game hides that part while it has nothing of its own to show, so without the picture there's a hole."""
    quad("Display", -w / 2, low, w / 2, low + h, y - .001, (.054, .419, .367, .597), "Display01", SCREEN)
    quad("CustomDisplay01", -w / 2, low, w / 2, low + h, y, (0, 0, 1, 1), "CustomDisplay01", SCREEN)


def drawer(u0, v0, u1, v1, y0, y1, detail, seam, flat=False):
    """Drawer front that stands proud of the panel, with a grip bar, a blue band and its label.
    flat: for a panel right on the collision shape. What sticks out too far there can't be clicked, see aimcheck.py."""
    w, h, mid = u1 - u0, v1 - v0, (u0 + u1) / 2; b = (.007 if flat else .012) if detail < 2 else 0
    out, r, post = (.004, .0055, .0095) if flat else (.016, .0085, .0245)
    if detail < 3: plate("Drawer_seam", rect(u0 - .014, v0 - .014, u1 + .014, v1 + .014, .02), y0 - .02, seam, 0, DARK, DRAWER)
    plate("Drawer_front", rect(u0, v0, u1, v1, .018 if detail < 2 else 0), y0 - .01, y1, b, METAL, DRAWER)
    band = v1 - .045
    quad("Drawer_band", u0 + .03, band, u1 - .03, band + .016, y1 + .0006, solid(BLUE), STICKERS, DRAWER)
    if detail >= 3: return
    text("Drawer_label", "STORAGE ACCESS", mid, band - .068, .046, y1 + .0006, section=DRAWER)
    grip, hv = min(.56, w * .5), v0 + h * .30
    plate("Drawer_recess", rect(mid - grip / 2 - .05, hv - .042, mid + grip / 2 + .05, hv + .042, .02 if detail < 2 else 0), y1 - .004, y1 + (.002 if flat else .003), .002 if detail == 0 else 0, DARK, DRAWER)
    bar("Drawer_grip", mid - grip / 2, mid + grip / 2, hv, y1 + out, r, (14, 8, 5)[detail], CHROME, DRAWER)
    if detail < 2:
        for i, s in enumerate((-1, 1)): c = mid + s * (grip / 2 - .02); plate(f"Drawer_post{i}", rect(c - .016, hv - .02, c + .016, hv + .02, .004), y1, y1 + post, .003, DARK, DRAWER)
        screws("Drawer_screw", [(u0 + .045, v0 + .045), (u1 - .045, v0 + .045)], .014, y1 + .0006, DRAWER)


def full(detail):
    load(SDK + r"\TradeTerminal\250\Models\NonFractured\TradeTerminal250" + ("" if not detail else f"_LOD{detail}") + ".fbx")
    # The Trade Terminal's name (front and both sides) and the stickers on its dummy bin.
    n = drop(lambda m, c: (m == FONT and c.z > .85) or (m == STICKERS and 0 < c.x < 1.16 and -.2 < c.y < -.1 and -.3 < c.z < .66))
    print("REMOVED", n)
    if detail < 3:
        text("Name", NAME, -.5735, .990, .0675, -.1145, gap=.17, fit=.60)
        quad("Name_line", -.875, .9715, -.272, .9755, -.1145, solid(WHITE), STICKERS)
        for s in (1, -1): text(f"Name_side{s}", NAME, s * -.4205, .934, .031, 0, fit=.29, turn=lambda u, v, s=s: Vector((s * 1.2185, s * u, v)))
    # Blueprint board on the upper part of the old bin, drawer on the lower part.
    b0, b1 = (-1.045, .118), (-.112, .535)
    if detail < 3: plate("Board", rect(*b0, *b1, .02 if detail < 2 else 0), -.135, -.108, .006 if detail < 2 else 0, DARK)
    blueprint("Sheet", b0[0] + .028, b0[1] + .028, b1[0] - .028, b1[1] - .028, -.1070 if detail < 3 else -.095, detail)
    if detail == 0:
        for i, u in enumerate((-.90, -.257)): plate(f"Clip{i}", rect(u - .035, .497, u + .035, .546, .006), -.12, -.099, .003, CHROME)
    drawer(-1.120, -.205, -.037, .062, -.125, -.106, detail, -.118, flat=True)


def insert_far():
    """Farthest level: a box with the screen and the drawer on it. Keen's own is just the box."""
    plate("Panel", rect(-.75, -.75, .75, .75), -.125, .06, 0, METAL)
    add("Back", [(.75, -.75, -.125), (-.75, -.75, -.125), (-.75, .75, -.125), (.75, .75, -.125)], [(0, 1, 2, 3)], [(0, 0), (.6, 0), (.6, .6), (0, .6)], METAL)
    w, h, low = .78, .78 / 1.75, .005
    quad("Bezel", -w / 2 - .05, low - .05, w / 2 + .05, low + h + .05, .066, (0, 0, .4, .3), DARK, SCREEN)
    screen(w, low, h, .070)
    drawer(-.52, -.555, .52, -.135, .045, .098, 3, .056)


def insert(detail):
    if detail == 3: return insert_far()
    stock = SDK + r"\Walls\Inserts\Conveyor\Models\NonFractured\WallInsertConveyor" + (f"_LOD{detail}" if detail else "") + ".fbx"
    load(stock)
    # Front half of the conveyor port goes; the back half stays the way in for items.
    n = drop(lambda m, c: m == "ConveyorsAtlas" and c.y > .001)
    print("REMOVED", n)
    soft = detail < 2
    plate("Panel", rect(-.662, -.662, .662, .662, .125), -.03, .045, 0, METAL)
    if detail < 3:
        plate("Header", rect(-.50, .525, .50, .628, .025 if soft else 0), .04, .062, .005 if soft else 0, DARK)
        text("Name", NAME, 0, .549, .056, .0626, gap=.17, fit=.90)
    # Screen, 1.75 : 1
    w, h, low = .78, .78 / 1.75, .005
    if detail < 3: frame("Bezel", rect(-w / 2 - .05, low - .05, w / 2 + .05, low + h + .05, .035), rect(-w / 2, low, w / 2, low + h, .0001), .04, .098, .066, DARK, SCREEN)
    screen(w, low, h, .070)
    if detail < 2:
        for i, u in enumerate((-.605, .475)): quad(f"Vent{i}", u, .10, u + .13, .10 + .13 * 1.5, .0456, (.9195, .8785, .9980, .9975), PARTS)
        screws("Panel_screw", [(-.54, .44), (.54, .44), (-.54, .02), (.54, .02)], .016, .0456)
    drawer(-.52, -.555, .52, -.135, .045, .098, detail, .056)


kind, detail, out = sys.argv[sys.argv.index("--") + 1:]
reset()
measure_font(SDK.replace("Assets\\Blocks", "Content\\BlockMaterials") + r"\Decals\Fonts\BarlowCondensed\AtlasFont_BarlowCondensed_add.dds")
(full if kind == "full" else insert)(int(detail))
for m in list(bpy.data.materials):
    if not m.users: bpy.data.materials.remove(m)
used = sorted({s.material.name for o in bpy.data.objects if o.type == 'MESH' for s in o.material_slots if s.material})
export(out)
print("BUILT", kind, detail, "triangles", triangles(), "materials", used)
