"""
Generates 6 reusable, realistic, WebGL-optimized tall Hyderabad skyscraper models
(HITEC City / Financial District / Kokapet / Gachibowli style) using headless Blender 5.1.

Outputs into /Users/imadmac/projects/f1_game/F1IndiaUnity/Assets/_Project/Art/Models/Hyderabad/:
  1. Hyd_Tower_CyberGlass.fbx      (~95m, 24F stepped IT corporate tower)
  2. Hyd_Tower_FinancialTwin.fbx   (~125m, 32F chamfered bronze-gold twin-wing skyscraper)
  3. Hyd_Tower_LuxuryHighRise.fbx  (~110m, 30F Kokapet / My Home residential tower)
  4. Hyd_Tower_CyberGateway.fbx    (~75m, 18F curved cylindrical Cyber Towers hub)
  5. Hyd_Tower_MidRiseOffice.fbx   (~52m, 13F Gachibowli framed commercial block)
  6. Hyd_Tower_IconicSpire.fbx     (~155m, 40F Financial District supertall landmark)

Conventions:
  - Metric 1m = 1 Unity unit, pivot at ground center (0, 0, 0)
  - Clean authored world-meter UVs scaled so 1 facade tile = 14.4m x 14.4m (~4 stories)
  - Exported with axis_forward='-Z', axis_up='Y'
"""

import math
import os
import bpy
import bmesh
from mathutils import Matrix, Vector

OUT_DIR = "/Users/imadmac/projects/f1_game/F1IndiaUnity/Assets/_Project/Art/Models/Hyderabad"
BLEND_OUT = "/Users/imadmac/projects/f1_game/blender/hyderabad/hyderabad_towers_kit.blend"
os.makedirs(OUT_DIR, exist_ok=True)
os.makedirs(os.path.dirname(BLEND_OUT), exist_ok=True)

FACADE_TILE_M = 14.4  # 4 stories @ 3.6m per story = 1 tile

MAT_DEFS = {
    "Mat_HydGlassBlue":         ("#4A7694", 0.14, 0.45, None),
    "Mat_HydGlassGold":         ("#826C52", 0.14, 0.48, None),
    "Mat_HydResidentialFacade": ("#D2C9B8", 0.65, 0.08, None),
    "Mat_PrecastFacade":        ("#66625C", 0.72, 0.0,  None),
    "Mat_RawConcrete":          ("#ABA69A", 0.78, 0.0,  None),
    "Mat_WarmPlaster":          ("#E2D8C4", 0.76, 0.0,  None),
    "Mat_BrushedMetal":         ("#A8AEB4", 0.34, 0.78, None),
    "Mat_SteelCharcoal":        ("#2A2F36", 0.40, 0.72, None),
    "Mat_SolarDark":            ("#142038", 0.24, 0.50, None),
    "Mat_WoxsenCoral":          ("#D94B57", 0.36, 0.15, None),
    "Mat_EmissiveWarm":         ("#FFD288", 0.25, 0.0,  "#FFD288"),
}


def hex_to_rgba(h):
    h = h.lstrip("#")
    r, g, b = (int(h[i:i + 2], 16) / 255.0 for i in (0, 2, 4))
    def lin(c):
        return c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4
    return (lin(r), lin(g), lin(b), 1.0)


def reset_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.context.scene.unit_settings.system = 'METRIC'
    bpy.context.scene.unit_settings.scale_length = 1.0


def build_materials():
    mats = {}
    for name, (hx, rough, metal, em) in MAT_DEFS.items():
        mat = bpy.data.materials.new(name=name)
        mat.use_nodes = True
        bsdf = mat.node_tree.nodes.get("Principled BSDF")
        if bsdf:
            bsdf.inputs["Base Color"].default_value = hex_to_rgba(hx)
            bsdf.inputs["Roughness"].default_value = rough
            bsdf.inputs["Metallic"].default_value = metal
            if em and "Emission Color" in bsdf.inputs:
                bsdf.inputs["Emission Color"].default_value = hex_to_rgba(em)
                bsdf.inputs["Emission Strength"].default_value = 3.2
        mats[name] = mat
    return mats


class TowerBuilder:
    def __init__(self, name, mats):
        self.name = name
        self.mats = mats
        self.bm = bmesh.new()
        self.uv_layer = self.bm.loops.layers.uv.new("UVMap")
        self.mat_list = []
        self.mat_idx = {}

    def _midx(self, name):
        if name not in self.mat_idx:
            self.mat_idx[name] = len(self.mat_list)
            self.mat_list.append(self.mats[name])
        return self.mat_idx[name]

    def _assign_world_uv(self, faces, mat_name, tile_m=FACADE_TILE_M, smooth=False):
        idx = self._midx(mat_name)
        for f in faces:
            f.normal_update()
            f.material_index = idx
            f.smooth = smooth
            n = f.normal
            ax, ay, az = abs(n.x), abs(n.y), abs(n.z)
            for loop in f.loops:
                co = loop.vert.co
                if az >= ax and az >= ay:
                    loop[self.uv_layer].uv = (co.x / tile_m, co.y / tile_m)
                elif ax >= ay:
                    loop[self.uv_layer].uv = (co.y / tile_m, co.z / tile_m)
                else:
                    loop[self.uv_layer].uv = (co.x / tile_m, co.z / tile_m)

    def box(self, center, size, mat_name, rot=(0, 0, 0), tile_m=None):
        prev = set(self.bm.faces)
        xf = (
            Matrix.Translation(Vector(center))
            @ Matrix.Rotation(math.radians(rot[2]), 4, 'Z')
            @ Matrix.Rotation(math.radians(rot[1]), 4, 'Y')
            @ Matrix.Rotation(math.radians(rot[0]), 4, 'X')
            @ Matrix.Diagonal((size[0], size[1], size[2], 1.0))
        )
        bmesh.ops.create_cube(self.bm, size=1.0, matrix=xf)
        new_faces = [f for f in self.bm.faces if f.is_valid and f not in prev]
        if tile_m is None:
            tile_m = FACADE_TILE_M if ("Glass" in mat_name or "Residential" in mat_name) else 7.2
        self._assign_world_uv(new_faces, mat_name, tile_m=tile_m, smooth=False)

    def cyl(self, center, r1, r2, height, segs, mat_name, tile_m=None, smooth=True):
        prev = set(self.bm.faces)
        cx, cy, cz = center
        xf = Matrix.Translation(Vector((cx, cy, cz + height * 0.5)))
        bmesh.ops.create_cone(
            self.bm, cap_ends=True, cap_tris=False, segments=segs,
            radius1=r1, radius2=r2, depth=height, matrix=xf
        )
        new_faces = [f for f in self.bm.faces if f.is_valid and f not in prev]
        if tile_m is None:
            tile_m = FACADE_TILE_M if ("Glass" in mat_name or "Residential" in mat_name) else 7.2
        idx = self._midx(mat_name)
        for f in new_faces:
            f.normal_update()
            f.material_index = idx
            f.smooth = smooth and (abs(f.normal.z) < 0.7)
            for loop in f.loops:
                co = loop.vert.co
                if abs(f.normal.z) >= 0.7:
                    loop[self.uv_layer].uv = (co.x / tile_m, co.y / tile_m)
                else:
                    ang = math.atan2(co.y - cy, co.x - cx)
                    circum = 2.0 * math.pi * max(r1, r2, 1.0)
                    u = ((ang / (2.0 * math.pi)) + 0.5) * (circum / tile_m)
                    v = (co.z - cz) / tile_m
                    loop[self.uv_layer].uv = (u, v)

    def chamfer_prism(self, center, w, d, h, chamfer, mat_name, tile_m=FACADE_TILE_M):
        cx, cy, cz = center
        hw, hd = w * 0.5, d * 0.5
        c = min(chamfer, hw * 0.45, hd * 0.45)
        pts = [
            (-hw + c, -hd), (hw - c, -hd), (hw, -hd + c), (hw, hd - c),
            (hw - c, hd), (-hw + c, hd), (-hw, hd - c), (-hw, -hd + c),
        ]
        bot = [self.bm.verts.new((cx + px, cy + py, cz)) for px, py in pts]
        top = [self.bm.verts.new((cx + px, cy + py, cz + h)) for px, py in pts]
        faces = [
            self.bm.faces.new(list(reversed(bot))),
            self.bm.faces.new(top),
        ]
        for i in range(len(pts)):
            j = (i + 1) % len(pts)
            faces.append(self.bm.faces.new((bot[i], bot[j], top[j], top[i])))
        self._assign_world_uv(faces, mat_name, tile_m=tile_m, smooth=False)

    def export(self, col):
        bmesh.ops.recalc_face_normals(self.bm, faces=self.bm.faces)
        mesh = bpy.data.meshes.new(self.name)
        self.bm.to_mesh(mesh)
        self.bm.free()
        for m in self.mat_list:
            mesh.materials.append(m)
        mesh.update()
        obj = bpy.data.objects.new(self.name, mesh)
        col.objects.link(obj)

        bpy.ops.object.select_all(action='DESELECT')
        obj.select_set(True)
        bpy.context.view_layer.objects.active = obj
        path = os.path.join(OUT_DIR, f"{self.name}.fbx")
        bpy.ops.export_scene.fbx(
            filepath=path,
            use_selection=True,
            object_types={'MESH'},
            axis_forward='-Z',
            axis_up='Y',
            apply_unit_scale=True,
            apply_scale_options='FBX_SCALE_ALL',
            mesh_smooth_type='FACE',
            use_mesh_modifiers=True,
            add_leaf_bones=False,
            bake_space_transform=True,
        )
        tris = sum(max(0, len(p.vertices) - 2) for p in mesh.polygons)
        print(f"[EXPORTED] {self.name}.fbx | {tris} tris | {os.path.getsize(path)/1024:.1f} KB")
        return obj


# ---------------------------------------------------------------------------
# 1. HITEC City Stepped Corporate Glass Tower (~95m, 24F)
# ---------------------------------------------------------------------------
def build_cyber_glass(mats):
    t = TowerBuilder("Hyd_Tower_CyberGlass", mats)
    # Podium lobby
    t.box((0, 0, 5.5), (36.0, 28.0, 11.0), "Mat_PrecastFacade")
    t.box((0, 0, 5.2), (32.0, 29.0, 8.0), "Mat_HydGlassBlue")
    t.box((0, -15.4, 5.0), (14.0, 4.2, 0.55), "Mat_SteelCharcoal")  # entrance canopy
    # Main tower shaft (11..68m)
    t.box((0, 0, 39.5), (30.0, 22.0, 57.0), "Mat_HydGlassBlue")
    # Horizontal brushed-metal mechanical spandrel belts
    for z in (11.2, 34.0, 56.0, 68.0):
        t.box((0, 0, z), (31.0, 23.0, 1.4), "Mat_BrushedMetal")
    # Upper stepped setback (68..90m)
    t.box((-3.0, 0, 79.0), (22.0, 20.0, 22.0), "Mat_HydGlassBlue")
    t.box((-3.0, 0, 90.4), (23.2, 21.2, 1.6), "Mat_SteelCharcoal")
    # Subtle vertical aluminum corner blades
    for sx in (-1, 1):
        for sy in (-1, 1):
            t.box((sx * 15.2, sy * 11.2, 39.5), (0.85, 0.85, 57.5), "Mat_BrushedMetal")
    # Crown accent LED & comm spire
    t.box((-3.0, -10.7, 90.4), (21.0, 0.35, 0.55), "Mat_EmissiveWarm")
    t.box((-3.0,  10.7, 90.4), (21.0, 0.35, 0.55), "Mat_EmissiveWarm")
    t.box((-3.0, 0, 93.2), (10.0, 8.0, 4.0), "Mat_SteelCharcoal")
    t.cyl((6.0, 0, 91.2), 0.38, 0.14, 14.0, 6, "Mat_BrushedMetal")
    return t


# ---------------------------------------------------------------------------
# 2. Financial District Chamfered Twin-Wing Bronze/Gold Tower (~125m, 32F)
# ---------------------------------------------------------------------------
def build_financial_twin(mats):
    t = TowerBuilder("Hyd_Tower_FinancialTwin", mats)
    # Stone podium
    t.chamfer_prism((0, 0, 0), 42.0, 28.0, 12.0, 4.2, "Mat_PrecastFacade")
    # Twin chamfered gold-glass wings flanking recessed dark core
    t.chamfer_prism((-10.5, 0, 12.0), 19.0, 24.0, 104.0, 3.0, "Mat_HydGlassGold")
    t.chamfer_prism(( 10.5, 0, 12.0), 19.0, 24.0, 92.0,  3.0, "Mat_HydGlassGold")
    t.box((0, 0, 56.0), (8.0, 14.0, 88.0), "Mat_SteelCharcoal")  # central skybridge core
    # Horizontal skybridges tying the twin wings together
    for z in (44.0, 74.0):
        t.box((0, 0, z), (12.0, 15.0, 4.2), "Mat_HydGlassBlue")
    # Vertical steel exoskeleton fins along front/rear facades
    for wx in (-10.5, 10.5):
        h_top = 116.0 if wx < 0 else 104.0
        for fx in (-6.0, 0.0, 6.0):
            t.box((wx + fx, -12.3, 12.0 + (h_top - 12.0) * 0.5), (0.65, 0.9, h_top - 12.0), "Mat_SteelCharcoal")
            t.box((wx + fx,  12.3, 12.0 + (h_top - 12.0) * 0.5), (0.65, 0.9, h_top - 12.0), "Mat_SteelCharcoal")
        # Illuminated crown cap
        t.chamfer_prism((wx, 0, h_top), 20.0, 25.0, 2.2, 3.2, "Mat_SteelCharcoal")
        t.box((wx, -12.6, h_top + 1.1), (13.0, 0.35, 0.65), "Mat_EmissiveWarm")
        t.box((wx,  12.6, h_top + 1.1), (13.0, 0.35, 0.65), "Mat_EmissiveWarm")
    t.cyl((-10.5, 0, 118.2), 0.45, 0.14, 15.0, 6, "Mat_BrushedMetal")
    return t


# ---------------------------------------------------------------------------
# 3. Kokapet / My Home–Style Luxury High-Rise Residential (~110m, 30F)
# ---------------------------------------------------------------------------
def build_luxury_highrise(mats):
    t = TowerBuilder("Hyd_Tower_LuxuryHighRise", mats)
    # Podium clubhouse base
    t.box((0, 0, 5.0), (34.0, 26.0, 10.0), "Mat_PrecastFacade")
    # Main residential slab body
    t.box((0, 0, 57.0), (30.0, 18.0, 94.0), "Mat_HydResidentialFacade")
    # Side shear walls in warm plaster + signature vertical coral accent fins
    for sx in (-1, 1):
        t.box((sx * 15.3, 0, 57.0), (1.4, 19.2, 96.0), "Mat_WarmPlaster")
        t.box((sx * 16.05, -2.5, 57.0), (0.45, 2.2, 86.0), "Mat_WoxsenCoral")
        t.box((sx * 16.05,  2.5, 57.0), (0.45, 2.2, 86.0), "Mat_BrushedMetal")
    # Projecting sky-balcony slab bands every ~4 floors
    for z in range(18, 102, 14):
        t.box((0, 0, z), (31.6, 20.4, 0.85), "Mat_WarmPlaster")
    # Rooftop pergola frame + solar canopy
    t.box((0, 0, 105.0), (31.6, 19.6, 2.0), "Mat_PrecastFacade")
    for px in (-10.0, 0.0, 10.0):
        t.box((px, 0, 108.5), (1.2, 16.0, 5.0), "Mat_SteelCharcoal")
    t.box((0, 0, 111.2), (24.0, 14.0, 0.35), "Mat_SolarDark")
    return t


# ---------------------------------------------------------------------------
# 4. Iconic Curved Cyber Towers Drum Hub (~75m, 18F)
# ---------------------------------------------------------------------------
def build_cyber_gateway(mats):
    t = TowerBuilder("Hyd_Tower_CyberGateway", mats)
    # Podium circular drum base
    t.cyl((0, 0, 0), 21.0, 21.0, 10.0, 24, "Mat_PrecastFacade")
    # Main curved 24-segment glass cylinder
    t.cyl((0, 0, 10.0), 17.5, 17.5, 56.0, 24, "Mat_HydGlassBlue", smooth=True)
    # Horizontal brushed-metal sun-shading louver rings
    for z in (18.0, 28.0, 38.0, 48.0, 58.0, 66.0):
        t.cyl((0, 0, z), 18.6, 18.6, 1.15, 24, "Mat_BrushedMetal", smooth=True)
    # 4 vertical concrete structural elevator/stair core piers
    for ang_deg in (0, 90, 180, 270):
        a = math.radians(ang_deg)
        t.box((math.cos(a) * 17.8, math.sin(a) * 17.8, 36.0), (4.6, 3.6, 72.0), "Mat_RawConcrete", rot=(0, 0, ang_deg))
    # Crown skylight drum + warm ring LED
    t.cyl((0, 0, 67.0), 16.2, 14.5, 5.5, 24, "Mat_SteelCharcoal")
    t.cyl((0, 0, 72.5), 14.8, 14.8, 0.65, 24, "Mat_EmissiveWarm")
    t.box((0, -19.5, 5.5), (14.0, 6.0, 0.65), "Mat_SteelCharcoal")
    return t


# ---------------------------------------------------------------------------
# 5. Gachibowli / Jubilee Hills Mid-Rise Office (~52m, 13F)
# ---------------------------------------------------------------------------
def build_midrise_office(mats):
    t = TowerBuilder("Hyd_Tower_MidRiseOffice", mats)
    # Framed precast structural grid hugging glass box
    t.box((0, 0, 24.0), (34.0, 22.0, 48.0), "Mat_HydGlassBlue")
    # Heavy corner precast piers
    for sx in (-1, 1):
        for sy in (-1, 1):
            t.box((sx * 16.5, sy * 10.5, 25.0), (3.6, 3.6, 50.0), "Mat_PrecastFacade")
    # Horizontal cantilevered concrete floor bands
    for z in (0.8, 10.0, 21.0, 32.0, 43.0, 49.0):
        t.box((0, 0, z), (36.8, 24.8, 1.4), "Mat_PrecastFacade")
    # Brise-soleil vertical steel louvers on front/rear
    for lx in range(-12, 13, 4):
        t.box((lx, -11.6, 29.0), (0.35, 1.1, 38.0), "Mat_SteelCharcoal")
        t.box((lx,  11.6, 29.0), (0.35, 1.1, 38.0), "Mat_SteelCharcoal")
    # Rooftop HVAC & solar bank
    t.box((-7.0, 0, 51.0), (12.0, 8.0, 2.8), "Mat_BrushedMetal")
    t.box(( 7.0, 0, 50.6), (11.0, 9.0, 0.28), "Mat_SolarDark", rot=(12.0, 0, 0))
    return t


# ---------------------------------------------------------------------------
# 6. Financial District Supertall Iconic Spire (~155m, 40F)
# ---------------------------------------------------------------------------
def build_iconic_spire(mats):
    t = TowerBuilder("Hyd_Tower_IconicSpire", mats)
    # Grand chamfered podium
    t.chamfer_prism((0, 0, 0), 46.0, 38.0, 14.0, 5.0, "Mat_PrecastFacade")
    # Tier 1: Wide blue glass body (14..68m)
    t.chamfer_prism((0, 0, 14.0), 38.0, 30.0, 54.0, 4.5, "Mat_HydGlassBlue")
    t.chamfer_prism((0, 0, 68.0), 39.2, 31.2, 2.4, 4.5, "Mat_BrushedMetal")
    # Tier 2: Setback gold-bronze glass mid-shaft (70..114m)
    t.chamfer_prism((0, 0, 70.4), 30.0, 24.0, 44.0, 3.6, "Mat_HydGlassGold")
    t.chamfer_prism((0, 0, 114.4), 31.2, 25.2, 2.2, 3.6, "Mat_SteelCharcoal")
    # Tier 3: Slender crystalline upper crown (116..142m)
    t.chamfer_prism((0, 0, 116.6), 21.0, 17.5, 25.4, 2.6, "Mat_HydGlassBlue")
    t.chamfer_prism((0, 0, 142.0), 22.0, 18.5, 2.6, 2.6, "Mat_SteelCharcoal")
    # Illuminated crown accent rings at setbacks
    for z, w, d in ((69.2, 34.0, 31.4), (115.5, 26.0, 25.4), (143.3, 18.0, 18.7)):
        t.box((0, -d * 0.5, z), (w, 0.45, 0.65), "Mat_EmissiveWarm")
        t.box((0,  d * 0.5, z), (w, 0.45, 0.65), "Mat_EmissiveWarm")
    # Twin tapering rooftop architectural spires
    t.cyl((-4.5, 0, 144.6), 0.72, 0.14, 18.0, 8, "Mat_BrushedMetal")
    t.cyl(( 4.5, 0, 144.6), 0.58, 0.12, 13.5, 8, "Mat_BrushedMetal")
    return t


# ---------------------------------------------------------------------------
# 7. Mindspace / Raheja L-Shaped Tech Park Tower (~68m, 17F)
# ---------------------------------------------------------------------------
def build_techpark_lshape(mats):
    t = TowerBuilder("Hyd_Tower_TechParkLShape", mats)
    t.box((0, 0, 4.5), (38.0, 32.0, 9.0), "Mat_PrecastFacade")
    # L-shaped main glazed wings
    t.box((-6.0, -5.0, 36.0), (24.0, 18.0, 54.0), "Mat_HydGlassBlue")
    t.box(( 8.0,  6.0, 31.0), (18.0, 20.0, 44.0), "Mat_HydGlassBlue")
    # Cantilevered glass sky-lounge bridge overhang
    t.box(( 6.0, -6.0, 54.0), (18.0, 14.0, 10.0), "Mat_HydGlassGold")
    t.box(( 6.0, -6.0, 48.6), (18.8, 14.8, 1.0), "Mat_SteelCharcoal")
    # Horizontal brushed aluminum floor fins & colonnade piers
    for z in (9.2, 26.0, 44.0, 63.2):
        t.box((-6.0, -5.0, z), (25.0, 19.0, 1.1), "Mat_BrushedMetal")
    for px in (-16.0, -8.0, 0.0, 8.0, 16.0):
        t.box((px, -15.4, 4.5), (1.4, 1.4, 9.0), "Mat_RawConcrete")
    t.box((-6.0, -5.0, 65.2), (16.0, 10.0, 0.3), "Mat_SolarDark", rot=(10.0, 0, 0))
    return t


# ---------------------------------------------------------------------------
# 8. Financial District Cantilevered Bronze-Gold Cube Tower (~88m, 22F)
# ---------------------------------------------------------------------------
def build_cantilever_cube(mats):
    t = TowerBuilder("Hyd_Tower_CantileverCube", mats)
    t.box((0, 0, 5.0), (30.0, 26.0, 10.0), "Mat_PrecastFacade")
    # Lower recessed bronze shaft
    t.box((-3.0, 0, 30.0), (22.0, 20.0, 40.0), "Mat_HydGlassGold")
    # Dramatic overhanging staggered upper volume
    t.box(( 4.5, 1.5, 67.0), (26.0, 23.0, 34.0), "Mat_HydGlassGold")
    t.box(( 4.5, 1.5, 49.5), (26.6, 23.6, 1.4), "Mat_SteelCharcoal")
    t.box((11.5, 1.5, 49.2), (10.0, 18.0, 0.45), "Mat_EmissiveWarm")  # warm soffit glow
    # Exoskeleton vertical charcoal fins
    for fx in (-6.0, 4.5, 15.0):
        t.box((fx, -10.3, 67.0), (0.8, 1.0, 34.5), "Mat_SteelCharcoal")
        t.box((fx,  13.3, 67.0), (0.8, 1.0, 34.5), "Mat_SteelCharcoal")
    t.box((4.5, 1.5, 85.2), (27.0, 24.0, 2.2), "Mat_SteelCharcoal")
    t.box((4.5, -10.4, 85.8), (24.0, 0.35, 0.55), "Mat_EmissiveWarm")
    return t


# ---------------------------------------------------------------------------
# 9. Supertall Faceted Diamond Blade Skyscraper (~138m, 35F)
# ---------------------------------------------------------------------------
def build_diamond_blade(mats):
    t = TowerBuilder("Hyd_Tower_DiamondBlade", mats)
    t.chamfer_prism((0, 0, 0), 36.0, 26.0, 12.0, 5.5, "Mat_PrecastFacade")
    t.chamfer_prism((0, 0, 12.0), 30.0, 21.0, 74.0, 6.2, "Mat_HydGlassBlue")
    t.chamfer_prism((0, 0, 86.0), 23.0, 16.5, 40.0, 5.0, "Mat_HydGlassBlue")
    # Vertical brushed-metal structural spine ribs
    for sx in (-1, 1):
        t.box((sx * 14.8, 0, 49.0), (1.4, 3.2, 74.5), "Mat_BrushedMetal")
        t.box((sx * 11.2, 0, 106.0), (1.2, 2.6, 40.5), "Mat_BrushedMetal")
    # Crown accent rings + twin tapering spires
    t.chamfer_prism((0, 0, 85.4), 31.2, 22.2, 1.6, 6.4, "Mat_SteelCharcoal")
    t.chamfer_prism((0, 0, 126.0), 24.0, 17.4, 2.4, 5.2, "Mat_SteelCharcoal")
    t.box((0, -8.8, 127.0), (15.0, 0.4, 0.7), "Mat_EmissiveWarm")
    t.box((0,  8.8, 127.0), (15.0, 0.4, 0.7), "Mat_EmissiveWarm")
    t.cyl((-3.5, 0, 128.4), 0.55, 0.10, 16.0, 6, "Mat_BrushedMetal")
    t.cyl(( 3.5, 0, 128.4), 0.45, 0.10, 11.5, 6, "Mat_BrushedMetal")
    return t


# ---------------------------------------------------------------------------
# 10. Twin-Block Stepped Hyderabad Luxury Apartment Complex (~82m, 22F)
# ---------------------------------------------------------------------------
def build_emerald_residences(mats):
    t = TowerBuilder("Hyd_Tower_EmeraldResidences", mats)
    t.box((0, 0, 4.0), (38.0, 26.0, 8.0), "Mat_PrecastFacade")
    # Twin staggered residential blocks linked by dark lobby core
    t.box((-9.5, -2.0, 44.0), (18.0, 18.0, 72.0), "Mat_HydResidentialFacade")
    t.box(( 9.5,  2.0, 38.0), (18.0, 18.0, 60.0), "Mat_HydResidentialFacade")
    t.box((0, 0, 32.0), (5.5, 10.0, 52.0), "Mat_SteelCharcoal")
    for wx, wy, h in ((-9.5, -2.0, 80.0), (9.5, 2.0, 68.0)):
        t.box((wx, wy, h + 1.0), (19.0, 19.0, 2.0), "Mat_WarmPlaster")
        t.box((wx, wy, h + 3.6), (14.0, 12.0, 3.2), "Mat_SteelCharcoal")
        t.box((wx - 9.2, wy, h * 0.5 + 4.0), (0.9, 18.6, h - 8.0), "Mat_WarmPlaster")
        t.box((wx - 9.75, wy, h * 0.5 + 4.0), (0.35, 2.4, h - 14.0), "Mat_WoxsenCoral")
    return t


# ---------------------------------------------------------------------------
# 11. Inorbit / Sarath City–Style Shopping Mall Podium (~26m, 5F)
# ---------------------------------------------------------------------------
def build_mall_plaza(mats):
    t = TowerBuilder("Hyd_Bldg_MallPlaza", mats)
    t.box((0, 0, 11.0), (40.0, 30.0, 22.0), "Mat_PrecastFacade")
    # Sweeping curved front glass atrium
    t.cyl((0, -13.0, 0.0), 12.0, 12.0, 23.0, 16, "Mat_HydGlassBlue", smooth=True)
    # Iconic horizontal mall fascia ribbons + warm glow
    t.box((0, -15.2, 6.2),  (38.0, 0.6, 1.4), "Mat_WoxsenCoral")
    t.box((0, -15.2, 13.5), (38.0, 0.6, 1.0), "Mat_EmissiveWarm")
    t.box((0,  15.2, 13.5), (38.0, 0.6, 1.0), "Mat_EmissiveWarm")
    t.box((0, 0, 22.8), (41.0, 31.0, 1.8), "Mat_SteelCharcoal")
    # Rooftop HVAC chillers & skylight
    t.box((-10.0, 4.0, 25.0), (10.0, 8.0, 2.6), "Mat_BrushedMetal")
    t.box(( 8.0,  2.0, 24.5), (12.0, 10.0, 1.8), "Mat_HydGlassBlue")
    return t


# ---------------------------------------------------------------------------
# 12. Madhapur / Gachibowli Mid-Rise IT Campus Block (~34m, 8F)
# ---------------------------------------------------------------------------
def build_tech_campus_block(mats):
    t = TowerBuilder("Hyd_Bldg_TechCampusBlock", mats)
    t.box((0, 0, 16.0), (36.0, 24.0, 32.0), "Mat_HydGlassBlue")
    # Precast structural perimeter framing
    for sx in (-1, 1):
        for sy in (-1, 1):
            t.box((sx * 17.5, sy * 11.5, 16.5), (3.4, 3.4, 33.0), "Mat_PrecastFacade")
    for z in (1.0, 11.0, 21.0, 32.5):
        t.box((0, 0, z), (38.4, 26.4, 1.5), "Mat_PrecastFacade")
    # Vertical steel sunshades
    for lx in (-12.0, -6.0, 0.0, 6.0, 12.0):
        t.box((lx, -12.6, 17.0), (0.4, 1.0, 29.0), "Mat_SteelCharcoal")
        t.box((lx,  12.6, 17.0), (0.4, 1.0, 29.0), "Mat_SteelCharcoal")
    t.box((0, 0, 33.9), (26.0, 14.0, 0.3), "Mat_SolarDark", rot=(10.0, 0, 0))
    return t


# ---------------------------------------------------------------------------
# 13. Dense Indian Urban Commercial Complex (~22m, 5F)
# ---------------------------------------------------------------------------
def build_commercial_complex(mats):
    t = TowerBuilder("Hyd_Bldg_CommercialComplex", mats)
    # Dark glazed ground showroom podium
    t.box((0, 0, 3.0), (28.0, 22.0, 6.0), "Mat_HydGlassBlue")
    t.box((0, -11.4, 5.8), (28.8, 1.4, 0.9), "Mat_WoxsenCoral")  # showroom signboard fascia
    # Upper plaster & residential/office floors
    t.box((0, 0, 13.5), (27.2, 21.2, 15.0), "Mat_HydResidentialFacade")
    for sx in (-1, 1):
        t.box((sx * 13.8, 0, 11.0), (1.0, 21.8, 22.0), "Mat_WarmPlaster")
    t.box((0, 0, 21.6), (28.6, 22.6, 1.4), "Mat_PrecastFacade")
    # Rooftop stair headroom & water tank
    t.box((-6.0, 3.0, 23.8), (6.0, 5.0, 3.2), "Mat_WarmPlaster")
    t.cyl((7.0, 4.0, 22.3), 1.4, 1.4, 2.8, 8, "Mat_SteelCharcoal")
    return t


# ---------------------------------------------------------------------------
# 14. Banjara Hills / Kondapur Mid-Rise Urban Apartments (~28m, 7F)
# ---------------------------------------------------------------------------
def build_urban_apartments(mats):
    t = TowerBuilder("Hyd_Bldg_UrbanApartments", mats)
    t.box((0, 0, 2.2), (26.0, 20.0, 4.4), "Mat_PrecastFacade")
    t.box((0, 0, 15.8), (25.0, 19.0, 22.8), "Mat_HydResidentialFacade")
    for z in (11.0, 18.0, 27.6):
        t.box((0, 0, z), (26.4, 20.4, 0.9), "Mat_WarmPlaster")
    for sx in (-1, 1):
        t.box((sx * 12.8, 0, 15.8), (1.0, 19.6, 23.4), "Mat_WarmPlaster")
        t.box((sx * 13.4, 0, 15.8), (0.35, 2.2, 20.0), "Mat_WoxsenCoral")
    t.box((0, 2.0, 29.5), (7.0, 5.0, 3.0), "Mat_SteelCharcoal")
    return t


def main():
    reset_scene()
    mats = build_materials()
    col = bpy.data.collections.new("HyderabadTowers")
    bpy.context.scene.collection.children.link(col)

    builders = [
        build_cyber_glass(mats),
        build_financial_twin(mats),
        build_luxury_highrise(mats),
        build_cyber_gateway(mats),
        build_midrise_office(mats),
        build_iconic_spire(mats),
        build_techpark_lshape(mats),
        build_cantilever_cube(mats),
        build_diamond_blade(mats),
        build_emerald_residences(mats),
        build_mall_plaza(mats),
        build_tech_campus_block(mats),
        build_commercial_complex(mats),
        build_urban_apartments(mats),
    ]
    for i, b in enumerate(builders):
        obj = b.export(col)
        obj.location = ((i % 5) * 58.0, (i // 5) * 58.0, 0.0)

    bpy.ops.wm.save_as_mainfile(filepath=BLEND_OUT)
    print(f"[SAVED] {BLEND_OUT}")


if __name__ == "__main__":
    main()
