"""
Generates the stylized low-poly architectural asset kit for Woxsen University
(Kamkole, NH-65, Hyderabad) using headless Blender 5.1.0.

Outputs:
  - /Users/imadmac/projects/f1_game/blender/campus/woxsen_campus_kit.blend
  - /Users/imadmac/projects/f1_game/F1IndiaUnity/Assets/_Project/Art/Models/Campus/*.fbx

Conventions:
  - Metric units, 1 Blender unit = 1 meter = 1 Unity unit
  - Flat-shaded / faceted architectural geometry (poly.use_smooth = False)
  - Front facade faces -Y in Blender (maps to +Z forward in Unity with axis_forward='-Z', axis_up='Y')
  - Bottom-center pivot at world (0, 0, 0)
"""

import math
import os
import random
import bpy
import bmesh
from mathutils import Matrix, Vector

BLEND_OUT = "/Users/imadmac/projects/f1_game/blender/campus/woxsen_campus_kit.blend"
FBX_DIR = "/Users/imadmac/projects/f1_game/F1IndiaUnity/Assets/_Project/Art/Models/Campus"

os.makedirs(os.path.dirname(BLEND_OUT), exist_ok=True)
os.makedirs(FBX_DIR, exist_ok=True)

# ---------------------------------------------------------------------------
# Palette (mirrors WoxsenPalette.cs for Blender preview & material assignment)
# ---------------------------------------------------------------------------
MAT_DEFS = {
    "Mat_RawConcrete":     ("#C9C4BA", 0.85, 0.0, None),
    "Mat_DarkConcrete":    ("#8D8980", 0.88, 0.0, None),
    "Mat_WarmPlaster":     ("#DDD5C7", 0.82, 0.0, None),
    "Mat_SteelCharcoal":   ("#2F353B", 0.45, 0.7, None),
    "Mat_GlazingTeal":     ("#5B8090", 0.18, 0.25, None),
    "Mat_WoxsenCoral":     ("#D94B57", 0.60, 0.0, None),
    "Mat_WaterTurquoise":  ("#4C96A8", 0.12, 0.1, None),
    "Mat_TrackTerracotta": ("#B55842", 0.82, 0.0, None),
    "Mat_SolarDark":       ("#233447", 0.22, 0.55, None),
    "Mat_FoliageDark":     ("#3E5C38", 0.88, 0.0, None),
    "Mat_FoliageMid":      ("#567545", 0.86, 0.0, None),
    "Mat_BarkBrown":       ("#5E4A3A", 0.92, 0.0, None),
    "Mat_AsphaltRoad":     ("#3D4147", 0.90, 0.0, None),
    "Mat_RoadLine":        ("#E6E1D3", 0.80, 0.0, None),
    "Mat_DeccanEarth":     ("#9E7B56", 0.92, 0.0, None),
    "Mat_GraniteRock":     ("#7D7971", 0.90, 0.0, None),
    "Mat_EmissiveWarm":    ("#FFE3A3", 0.30, 0.0, "#FFE3A3"),
    "Mat_SignGreen":       ("#1F6B46", 0.55, 0.0, None),
    "Mat_GoalWhite":       ("#ECEAE2", 0.50, 0.0, None),
    "Mat_EssarBlue":       ("#1F4E8C", 0.50, 0.0, None),
}


def hex_to_rgba(h):
    h = h.lstrip("#")
    r, g, b = (int(h[i:i + 2], 16) / 255.0 for i in (0, 2, 4))
    # Approximate sRGB -> Linear for Blender BSDF
    def lin(c):
        return c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4
    return (lin(r), lin(g), lin(b), 1.0)


def reset_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.unit_settings.system = 'METRIC'
    scene.unit_settings.scale_length = 1.0


def build_materials():
    mats = {}
    for name, (hx, rough, metal, em_hex) in MAT_DEFS.items():
        mat = bpy.data.materials.new(name=name)
        mat.use_nodes = True
        bsdf = mat.node_tree.nodes.get("Principled BSDF")
        if bsdf:
            bsdf.inputs["Base Color"].default_value = hex_to_rgba(hx)
            bsdf.inputs["Roughness"].default_value = rough
            bsdf.inputs["Metallic"].default_value = metal
            if "Specular IOR Level" in bsdf.inputs:
                bsdf.inputs["Specular IOR Level"].default_value = 0.35
            if em_hex and "Emission Color" in bsdf.inputs:
                bsdf.inputs["Emission Color"].default_value = hex_to_rgba(em_hex)
                bsdf.inputs["Emission Strength"].default_value = 2.5
        mats[name] = mat
    return mats


# ---------------------------------------------------------------------------
# Lightweight bmesh Builder (supports multi-material single-mesh assets)
# ---------------------------------------------------------------------------
class AssetBuilder:
    def __init__(self, name, mats):
        self.name = name
        self.mats = mats
        self.bm = bmesh.new()
        self.mat_list = []
        self.mat_idx = {}

    def _get_mat_index(self, mat_name):
        if mat_name not in self.mat_idx:
            self.mat_idx[mat_name] = len(self.mat_list)
            self.mat_list.append(self.mats[mat_name])
        return self.mat_idx[mat_name]

    def _assign_new_faces(self, faces, mat_name):
        idx = self._get_mat_index(mat_name)
        for f in faces:
            f.material_index = idx
            f.smooth = False

    def box(self, center, size, mat_name, rot=(0.0, 0.0, 0.0)):
        """Add an axis-aligned or Euler-rotated box centered at center=(x,y,z) with size=(sx,sy,sz)."""
        mat_xform = (
            Matrix.Translation(Vector(center))
            @ Matrix.Rotation(math.radians(rot[2]), 4, 'Z')
            @ Matrix.Rotation(math.radians(rot[1]), 4, 'Y')
            @ Matrix.Rotation(math.radians(rot[0]), 4, 'X')
            @ Matrix.Diagonal((size[0], size[1], size[2], 1.0))
        )
        res = bmesh.ops.create_cube(self.bm, size=1.0, matrix=mat_xform)
        verts = set(res["verts"])
        faces = [f for f in self.bm.faces if all(v in verts for v in f.verts)]
        self._assign_new_faces(faces, mat_name)
        return faces

    def cylinder(self, base_center, radius_bottom, radius_top, height, segments, mat_name, rot=(0.0, 0.0, 0.0)):
        cx, cy, cz = base_center
        mat_xform = (
            Matrix.Translation(Vector((cx, cy, cz + height * 0.5)))
            @ Matrix.Rotation(math.radians(rot[2]), 4, 'Z')
            @ Matrix.Rotation(math.radians(rot[1]), 4, 'Y')
            @ Matrix.Rotation(math.radians(rot[0]), 4, 'X')
        )
        res = bmesh.ops.create_cone(
            self.bm,
            cap_ends=True,
            cap_tris=False,
            segments=segments,
            radius1=radius_bottom,
            radius2=radius_top,
            depth=height,
            matrix=mat_xform,
        )
        verts = set(res["verts"])
        faces = [f for f in self.bm.faces if all(v in verts for v in f.verts)]
        self._assign_new_faces(faces, mat_name)
        return faces

    def ellipse_prism(self, base_center, rx, ry, height, segments, mat_name, rx_top=None, ry_top=None):
        if rx_top is None:
            rx_top = rx
        if ry_top is None:
            ry_top = ry
        cx, cy, cz = base_center
        bot_verts = []
        top_verts = []
        for i in range(segments):
            ang = 2.0 * math.pi * i / segments
            ca, sa = math.cos(ang), math.sin(ang)
            bot_verts.append(self.bm.verts.new((cx + rx * ca, cy + ry * sa, cz)))
            top_verts.append(self.bm.verts.new((cx + rx_top * ca, cy + ry_top * sa, cz + height)))
        new_faces = []
        for i in range(segments):
            j = (i + 1) % segments
            new_faces.append(self.bm.faces.new((bot_verts[i], bot_verts[j], top_verts[j], top_verts[i])))
        new_faces.append(self.bm.faces.new(list(reversed(bot_verts))))
        new_faces.append(self.bm.faces.new(top_verts))
        self._assign_new_faces(new_faces, mat_name)
        return new_faces

    def ellipse_ring(self, base_center, rx_out, ry_out, rx_in, ry_in, height, segments, mat_name):
        cx, cy, cz = base_center
        bo, bi, to, ti = [], [], [], []
        for i in range(segments):
            ang = 2.0 * math.pi * i / segments
            ca, sa = math.cos(ang), math.sin(ang)
            bo.append(self.bm.verts.new((cx + rx_out * ca, cy + ry_out * sa, cz)))
            bi.append(self.bm.verts.new((cx + rx_in * ca, cy + ry_in * sa, cz)))
            to.append(self.bm.verts.new((cx + rx_out * ca, cy + ry_out * sa, cz + height)))
            ti.append(self.bm.verts.new((cx + rx_in * ca, cy + ry_in * sa, cz + height)))
        new_faces = []
        for i in range(segments):
            j = (i + 1) % segments
            new_faces.append(self.bm.faces.new((bo[i], bo[j], to[j], to[i])))
            new_faces.append(self.bm.faces.new((bi[j], bi[i], ti[i], ti[j])))
            new_faces.append(self.bm.faces.new((to[i], to[j], ti[j], ti[i])))
            new_faces.append(self.bm.faces.new((bo[j], bo[i], bi[i], bi[j])))
        self._assign_new_faces(new_faces, mat_name)
        return new_faces

    def icosphere(self, center, scale, subdivisions, mat_name, jitter=0.0, seed=0):
        res = bmesh.ops.create_icosphere(
            self.bm, subdivisions=subdivisions, radius=1.0
        )
        verts = res["verts"]
        rng = random.Random(seed)
        sx, sy, sz = scale
        cx, cy, cz = center
        for v in verts:
            j = 1.0 + (rng.uniform(-jitter, jitter) if jitter > 0 else 0.0)
            v.co = Vector((cx + v.co.x * sx * j, cy + v.co.y * sy * j, cz + v.co.z * sz * j))
        vset = set(verts)
        faces = [f for f in self.bm.faces if all(v in vset for v in f.verts)]
        self._assign_new_faces(faces, mat_name)
        return faces

    def finalize_and_export(self, collection, export_fbx=True):
        bmesh.ops.recalc_face_normals(self.bm, faces=self.bm.faces)
        mesh = bpy.data.meshes.new(self.name)
        self.bm.to_mesh(mesh)
        self.bm.free()

        for mat in self.mat_list:
            mesh.materials.append(mat)
        for poly in mesh.polygons:
            poly.use_smooth = False
        mesh.update()

        obj = bpy.data.objects.new(self.name, mesh)
        collection.objects.link(obj)

        if export_fbx:
            bpy.ops.object.select_all(action='DESELECT')
            obj.select_set(True)
            bpy.context.view_layer.objects.active = obj
            fbx_path = os.path.join(FBX_DIR, f"{self.name}.fbx")
            bpy.ops.export_scene.fbx(
                filepath=fbx_path,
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
            size_kb = os.path.getsize(fbx_path) / 1024.0
            print(f"[EXPORTED] {self.name}.fbx ({size_kb:.1f} KB, {len(mesh.polygons)} faces)")
        return obj


# ---------------------------------------------------------------------------
# Hero Campus Assets
# ---------------------------------------------------------------------------
def make_main_gate(mats):
    b = AssetBuilder("Woxsen_MainGate", mats)
    # Two massive brutalist portal piers (24m clear span)
    for sx in (-1, 1):
        b.box((sx * 12.6, 0, 5.5), (3.4, 6.0, 11.0), "Mat_RawConcrete")
        b.box((sx * 12.6, -3.05, 5.5), (0.6, 0.25, 11.0), "Mat_WoxsenCoral")
        b.box((sx * 12.6, 3.05, 5.5), (0.6, 0.25, 11.0), "Mat_WoxsenCoral")
    # Sweeping cantilevered horizontal roof canopy
    b.box((0, 0, 10.6), (34.0, 9.2, 1.8), "Mat_RawConcrete")
    b.box((0, 0, 11.6), (34.4, 9.5, 0.45), "Mat_DarkConcrete")
    b.box((0, -4.65, 10.4), (32.0, 0.25, 0.55), "Mat_WoxsenCoral")
    b.box((0, 4.65, 10.4), (32.0, 0.25, 0.55), "Mat_WoxsenCoral")
    # Steel underside soffit ribs
    for x in (-10, -5, 0, 5, 10):
        b.box((x, 0, 9.55), (0.45, 8.6, 0.4), "Mat_SteelCharcoal")
    # Central security kiosk on median
    b.box((0, 0, 1.8), (2.4, 4.2, 3.6), "Mat_DarkConcrete")
    b.box((0, 0, 2.3), (2.55, 2.8, 1.3), "Mat_GlazingTeal")
    b.box((0, 0, 3.7), (3.0, 5.0, 0.3), "Mat_SteelCharcoal")
    # Side monolith branding walls ("WOXSEN" arrival wing walls)
    b.box((-20.5, 0.5, 2.6), (11.5, 1.2, 5.2), "Mat_RawConcrete")
    b.box((-20.5, -0.15, 3.5), (8.0, 0.2, 0.9), "Mat_WoxsenCoral")
    b.box((20.5, 0.5, 2.6), (11.5, 1.2, 5.2), "Mat_RawConcrete")
    b.box((20.5, -0.15, 3.5), (8.0, 0.2, 0.9), "Mat_SteelCharcoal")
    # Side boundary guard wall stubs
    for sx in (-1, 1):
        b.box((sx * 31.0, 1.0, 1.4), (10.0, 0.8, 2.8), "Mat_DarkConcrete")
    # Subtle warm portal downlights
    for x in (-7.5, -2.5, 2.5, 7.5):
        b.box((x, 0, 9.65), (1.0, 0.6, 0.15), "Mat_EmissiveWarm")
    return b


def make_fountain(mats):
    b = AssetBuilder("Woxsen_Fountain", mats)
    # Outer stepped plinth
    b.ellipse_prism((0, 0, 0), 4.6, 4.6, 0.45, 16, "Mat_DarkConcrete")
    # Concrete basin wall
    b.ellipse_ring((0, 0, 0.45), 4.2, 4.2, 3.65, 3.65, 0.75, 16, "Mat_RawConcrete")
    # Turquoise water disc
    b.ellipse_prism((0, 0, 0.45), 3.68, 3.68, 0.55, 16, "Mat_WaterTurquoise")
    # Center tiered architectural sculpture plinth
    b.ellipse_prism((0, 0, 0.45), 1.65, 1.65, 1.15, 12, "Mat_RawConcrete")
    b.ellipse_ring((0, 0, 1.60), 1.85, 1.85, 1.35, 1.35, 0.35, 12, "Mat_DarkConcrete")
    b.ellipse_prism((0, 0, 1.60), 1.38, 1.38, 0.22, 12, "Mat_WaterTurquoise")
    # Upper pedestal & coral accent collar
    b.cylinder((0, 0, 1.60), 0.55, 0.42, 1.25, 10, "Mat_SteelCharcoal")
    b.cylinder((0, 0, 2.40), 0.62, 0.62, 0.22, 10, "Mat_WoxsenCoral")
    # Low-poly faceted water plume (stylish geometric spray)
    b.cylinder((0, 0, 2.85), 0.18, 0.55, 1.45, 8, "Mat_WaterTurquoise")
    b.cylinder((0, 0, 3.90), 0.55, 0.12, 0.85, 8, "Mat_GoalWhite")
    return b


def make_admin_block(mats):
    b = AssetBuilder("Woxsen_AdminBlock", mats)
    # Podium base
    b.box((0, 0, 0.6), (92.0, 24.0, 1.2), "Mat_DarkConcrete")
    # Main recessed glazing core (3 stories)
    b.box((0, 0, 6.8), (85.0, 19.2, 11.2), "Mat_GlazingTeal")
    # Concrete floor slabs projecting slightly forward
    for z in (4.8, 8.6, 12.6):
        b.box((0, -0.4, z), (89.0, 22.8, 0.9), "Mat_RawConcrete")
    # Bold cantilevered roof cornice overhang
    b.box((0, -0.8, 13.7), (94.0, 26.2, 1.4), "Mat_RawConcrete")
    b.box((0, -0.8, 14.55), (94.4, 26.6, 0.35), "Mat_DarkConcrete")
    # End concrete shear walls (solid brutalist massing)
    for sx in (-1, 1):
        b.box((sx * 43.2, 0, 7.2), (5.2, 22.8, 12.4), "Mat_RawConcrete")
        b.box((sx * 43.2, -11.55, 7.2), (1.4, 0.3, 10.6), "Mat_WoxsenCoral")
    # Vertical concrete louver fins along front (-Y) and rear (+Y)
    for x in range(-36, 37, 6):
        if abs(x) < 10:
            continue
        b.box((x, -10.4, 7.0), (0.65, 2.2, 11.6), "Mat_RawConcrete")
        b.box((x, 10.2, 7.0), (0.65, 1.8, 11.6), "Mat_DarkConcrete")
    # Central triple-height arrival portico
    for sx in (-1, 1):
        b.box((sx * 9.5, -11.2, 7.2), (2.2, 4.2, 12.8), "Mat_RawConcrete")
    b.box((0, -11.8, 13.2), (23.0, 5.2, 1.3), "Mat_RawConcrete")
    b.box((0, -14.45, 13.1), (22.0, 0.25, 0.55), "Mat_WoxsenCoral")
    # Arrival entrance steps
    b.box((0, -12.8, 0.35), (18.0, 3.0, 0.7), "Mat_DarkConcrete")
    b.box((0, -14.0, 0.18), (18.0, 1.5, 0.36), "Mat_RawConcrete")
    # Steel roof mechanical screen
    b.box((-22, 2, 15.6), (14, 7, 1.8), "Mat_SteelCharcoal")
    b.box((22, 2, 15.6), (14, 7, 1.8), "Mat_SteelCharcoal")
    return b


def make_library_vgc(mats):
    """Vithal Gandhi Centre: 80% double-glazed facade, composite steel & coffered cantilevered slabs."""
    b = AssetBuilder("Woxsen_Library_VGC", mats)
    # Stepped concrete plinth
    b.box((0, 0, 0.5), (66.0, 36.0, 1.0), "Mat_DarkConcrete")
    b.box((0, 0, 1.15), (63.5, 33.5, 0.35), "Mat_RawConcrete")
    # 80% double-glazed core
    b.box((0, 0, 8.2), (57.0, 27.5, 13.8), "Mat_GlazingTeal")
    # Corner solid exposed-concrete structural blades
    for sx in (-1, 1):
        for sy in (-1, 1):
            b.box((sx * 29.0, sy * 14.0, 8.4), (3.8, 3.8, 14.4), "Mat_RawConcrete")
    # Bold cantilevered coffered concrete floor & roof slabs
    b.box((0, 0, 5.8), (62.5, 32.5, 1.05), "Mat_RawConcrete")
    b.box((0, 0, 10.6), (63.5, 33.5, 1.05), "Mat_RawConcrete")
    b.box((0, 0, 15.6), (67.0, 37.0, 1.6), "Mat_RawConcrete")
    b.box((0, 0, 16.5), (65.4, 35.4, 0.28), "Mat_DarkConcrete")
    # Fine charcoal steel vertical mullions (signature library transparency grid)
    for x in range(-24, 25, 4):
        b.box((x, -13.9, 8.2), (0.28, 0.45, 13.8), "Mat_SteelCharcoal")
        b.box((x, 13.9, 8.2), (0.28, 0.45, 13.8), "Mat_SteelCharcoal")
    for y in range(-10, 11, 4):
        b.box((-28.6, y, 8.2), (0.45, 0.28, 13.8), "Mat_SteelCharcoal")
        b.box((28.6, y, 8.2), (0.45, 0.28, 13.8), "Mat_SteelCharcoal")
    # Rooftop skylight atrium monitor
    b.box((0, 0, 17.5), (26.0, 12.0, 1.8), "Mat_SteelCharcoal")
    b.box((0, 0, 18.45), (24.5, 10.5, 0.25), "Mat_GlazingTeal")
    # Subtle coral entrance blade
    b.box((0, -16.8, 4.2), (12.0, 0.4, 0.6), "Mat_WoxsenCoral")
    return b


def make_kiran_bedi_hall(mats):
    b = AssetBuilder("Woxsen_KiranBediHall", mats)
    # Plinth
    b.box((0, 0, 0.5), (42.0, 30.0, 1.0), "Mat_DarkConcrete")
    # Main auditorium mass
    b.box((0, 1.5, 6.4), (38.0, 23.0, 10.8), "Mat_RawConcrete")
    # Sloping faceted roof canopy
    b.box((0, 0.2, 12.6), (44.0, 31.0, 1.4), "Mat_DarkConcrete", rot=(5.5, 0, 0))
    b.box((0, -14.8, 10.9), (43.6, 0.4, 0.55), "Mat_WoxsenCoral")
    # Glass front foyer lobby
    b.box((0, -10.4, 4.8), (28.0, 4.5, 7.6), "Mat_GlazingTeal")
    # Bold angled concrete buttress fins along sides
    for sx in (-1, 1):
        for y in (-6, 0, 6, 11):
            b.box((sx * 19.6, y, 6.5), (1.4, 1.2, 11.4), "Mat_DarkConcrete", rot=(0, sx * 7.0, 0))
    # Front lobby columns
    for x in (-11, -5.5, 0, 5.5, 11):
        b.box((x, -12.6, 5.5), (0.65, 0.65, 9.6), "Mat_SteelCharcoal")
    # Entry stairs
    b.box((0, -14.2, 0.3), (20.0, 3.0, 0.6), "Mat_RawConcrete")
    return b


def make_ink_and_water(mats):
    b = AssetBuilder("Woxsen_InkAndWater", mats)
    # Stepped concrete terrace base
    b.box((0, 0, 0.4), (30.0, 18.0, 0.8), "Mat_DarkConcrete")
    # Integrated recessed turquoise reflecting pool (south/front half)
    b.box((0, -4.6, 0.85), (24.0, 7.2, 0.12), "Mat_WaterTurquoise")
    b.box((0, -8.35, 0.95), (25.0, 0.5, 0.35), "Mat_RawConcrete")
    # Cantilevered terrace pavilion (north/back half)
    b.box((0, 3.8, 2.9), (24.0, 8.6, 4.2), "Mat_GlazingTeal")
    b.box((0, 2.6, 5.35), (29.0, 13.0, 0.75), "Mat_RawConcrete")
    b.box((0, -3.95, 5.25), (29.0, 0.25, 0.35), "Mat_WoxsenCoral")
    # Steel support columns over pool edge
    for x in (-10.5, -3.5, 3.5, 10.5):
        b.box((x, -1.2, 3.0), (0.4, 0.4, 4.4), "Mat_SteelCharcoal")
    # Solid side accent wall
    b.box((-12.5, 3.8, 3.0), (1.8, 9.2, 4.6), "Mat_RawConcrete")
    return b


def make_hostel_block(mats):
    b = AssetBuilder("Woxsen_HostelBlock", mats)
    # 5-story Woxsen residential block (58m x 16m x 18m)
    # Ground plinth
    b.box((0, 0, 0.4), (58.0, 16.0, 0.8), "Mat_DarkConcrete")
    # Inner recessed core with dark-framed window/balcony bands
    b.box((0, 0, 8.8), (52.0, 12.6, 16.0), "Mat_GlazingTeal")
    # Crisp horizontal warm-concrete floor slabs
    for fl in range(6):
        z = 0.9 + fl * 3.15
        b.box((0, 0, z), (54.4, 14.8, 0.55), "Mat_WarmPlaster")
        if fl < 5:
            # Balcony parapet rails on front and back
            b.box((0, -7.25, z + 0.75), (50.0, 0.22, 0.95), "Mat_RawConcrete")
            b.box((0, 7.25, z + 0.75), (50.0, 0.22, 0.95), "Mat_RawConcrete")
    # End concrete stair-core towers (iconic solid framing)
    for sx in (-1, 1):
        b.box((sx * 27.6, 0, 9.4), (4.6, 15.8, 17.6), "Mat_RawConcrete")
        b.box((sx * 27.6, -7.95, 9.4), (1.0, 0.2, 16.0), "Mat_DarkConcrete")
        # Thin coral vertical identifier strip
        b.box((sx * 29.95, 0, 10.5), (0.2, 1.4, 10.0), "Mat_WoxsenCoral")
    # Vertical room-bay dividers along facade
    for x in range(-22, 23, 5):
        b.box((x, -6.7, 8.8), (0.35, 1.6, 15.8), "Mat_WarmPlaster")
        b.box((x, 6.7, 8.8), (0.35, 1.6, 15.8), "Mat_WarmPlaster")
    # Rooftop parapet & AC/service boxes
    b.box((0, 0, 17.25), (55.0, 15.2, 0.7), "Mat_DarkConcrete")
    for x in (-14, 0, 14):
        b.box((x, 1.0, 18.2), (4.8, 3.2, 1.3), "Mat_SteelCharcoal")
    return b


def make_blue_embers(mats):
    b = AssetBuilder("Woxsen_BlueEmbers", mats)
    # Pool deck slab
    b.box((0, 0, 0.35), (34.0, 24.0, 0.7), "Mat_WarmPlaster")
    # Recessed turquoise swimming pool (18m x 9m)
    b.box((0, -5.2, 0.72), (18.0, 9.0, 0.14), "Mat_WaterTurquoise")
    b.box((0, -5.2, 0.76), (18.8, 9.8, 0.08), "Mat_RawConcrete")
    # Dining pavilion behind pool (+Y)
    b.box((0, 6.2, 2.7), (26.0, 8.2, 4.0), "Mat_GlazingTeal")
    b.box((0, 5.4, 5.15), (31.0, 12.2, 0.8), "Mat_RawConcrete")
    b.box((0, -0.75, 5.05), (31.0, 0.25, 0.35), "Mat_EssarBlue")
    # Verandah columns
    for x in (-12, -6, 0, 6, 12):
        b.box((x, 0.8, 2.75), (0.4, 0.4, 4.1), "Mat_SteelCharcoal")
    # Side terrace pergola fins
    for x in (-11, -9, -7, 7, 9, 11):
        b.box((x, -1.0, 4.8), (0.25, 3.2, 0.3), "Mat_BarkBrown")
    return b


def make_oval_cafe(mats):
    """The Oval: Golden Ratio 1:1.6 elliptical pavilion (46m x 29m x 9m) with skylight oculus."""
    b = AssetBuilder("Woxsen_OvalCafe", mats)
    segs = 24
    # Stepped elliptical plinth
    b.ellipse_prism((0, 0, 0), 24.5, 15.6, 0.65, segs, "Mat_DarkConcrete")
    b.ellipse_prism((0, 0, 0.65), 23.0, 14.5, 0.35, segs, "Mat_RawConcrete")
    # Wrap-around teal glass curtain wall
    b.ellipse_prism((0, 0, 1.0), 20.6, 12.9, 6.2, segs, "Mat_GlazingTeal")
    # Angled perimeter steel mullions around ellipse
    for i in range(0, segs, 2):
        ang = 2.0 * math.pi * i / segs
        x = 20.9 * math.cos(ang)
        y = 13.15 * math.sin(ang)
        b.box((x, y, 4.1), (0.45, 0.45, 6.4), "Mat_SteelCharcoal", rot=(0, 0, math.degrees(ang)))
    # Bold overhanging exposed-concrete elliptical roof ring
    b.ellipse_ring((0, 0, 7.2), 23.6, 14.9, 10.2, 6.4, 1.4, segs, "Mat_RawConcrete")
    b.ellipse_ring((0, 0, 8.6), 23.8, 15.05, 10.0, 6.25, 0.25, segs, "Mat_DarkConcrete")
    # Signature Woxsen coral fascia ring
    b.ellipse_ring((0, 0, 7.05), 23.7, 14.98, 22.9, 14.4, 0.28, segs, "Mat_WoxsenCoral")
    # Central raised skylight oculus
    b.ellipse_ring((0, 0, 8.6), 10.4, 6.5, 9.2, 5.7, 0.9, segs, "Mat_SteelCharcoal")
    b.ellipse_prism((0, 0, 8.9), 9.3, 5.8, 0.3, segs, "Mat_GlazingTeal")
    return b


def make_sportx(mats):
    b = AssetBuilder("Woxsen_SportX", mats)
    # Plinth
    b.box((0, 0, 0.5), (54.0, 30.0, 1.0), "Mat_DarkConcrete")
    # Main indoor arena volume
    b.box((0, 0, 6.8), (50.0, 26.0, 11.6), "Mat_RawConcrete")
    # Large ribbon glazing windows on both long sides
    b.box((0, -13.1, 7.6), (42.0, 0.35, 5.4), "Mat_GlazingTeal")
    b.box((0, 13.1, 7.6), (42.0, 0.35, 5.4), "Mat_GlazingTeal")
    # Vertical steel louver fins across glazing
    for x in range(-18, 19, 6):
        b.box((x, -13.3, 7.6), (0.5, 0.9, 6.2), "Mat_SteelCharcoal")
        b.box((x, 13.3, 7.6), (0.5, 0.9, 6.2), "Mat_SteelCharcoal")
    # Bold roof cornice + coral brand stripe
    b.box((0, 0, 13.1), (53.2, 29.0, 1.2), "Mat_DarkConcrete")
    b.box((0, -14.6, 13.0), (52.0, 0.25, 0.5), "Mat_WoxsenCoral")
    # Signature angled dark-blue solar panel array rows (300 kW roof)
    for row_y in (-8.5, -3.0, 2.5, 8.0):
        for col_x in (-16, -5.5, 5.5, 16):
            b.box((col_x, row_y, 14.35), (8.8, 3.8, 0.22), "Mat_SolarDark", rot=(16.0, 0, 0))
            b.box((col_x, row_y + 1.1, 13.9), (7.6, 0.3, 0.8), "Mat_SteelCharcoal")
    return b


def make_cricket_pavilion(mats):
    b = AssetBuilder("Woxsen_CricketPavilion", mats)
    b.box((0, 0, 0.4), (36.0, 14.0, 0.8), "Mat_DarkConcrete")
    # Tiered seating steps facing -Y (toward field)
    for i in range(4):
        b.box((0, -5.0 + i * 2.1, 1.0 + i * 0.95), (34.0, 2.1, 0.95), "Mat_RawConcrete")
    # Rear commentary/clubhouse wall
    b.box((0, 4.6, 4.8), (34.0, 4.2, 7.6), "Mat_RawConcrete")
    b.box((0, 2.4, 5.6), (26.0, 0.3, 2.6), "Mat_GlazingTeal")
    # Cantilevered sloped grandstand roof
    b.box((0, -0.5, 8.8), (38.0, 15.2, 0.75), "Mat_RawConcrete", rot=(-6.0, 0, 0))
    b.box((0, -8.0, 8.0), (37.6, 0.28, 0.35), "Mat_WoxsenCoral")
    # Slender steel columns
    for x in (-15, -5, 5, 15):
        b.box((x, 2.0, 5.2), (0.45, 0.45, 7.8), "Mat_SteelCharcoal")
    return b


def make_floodlight(mats):
    b = AssetBuilder("Woxsen_Floodlight", mats)
    b.box((0, 0, 0.6), (2.2, 2.2, 1.2), "Mat_DarkConcrete")
    b.cylinder((0, 0, 1.2), 0.52, 0.26, 23.0, 8, "Mat_SteelCharcoal")
    # Angled light head frame
    b.box((0, -0.8, 24.4), (4.6, 0.8, 2.6), "Mat_SteelCharcoal", rot=(24.0, 0, 0))
    b.box((0, -1.25, 24.3), (4.1, 0.2, 2.0), "Mat_EmissiveWarm", rot=(24.0, 0, 0))
    return b


def make_goalpost(mats):
    b = AssetBuilder("Woxsen_Goalpost", mats)
    for sx in (-1, 1):
        b.cylinder((sx * 3.66, 0, 0), 0.08, 0.08, 2.44, 8, "Mat_GoalWhite")
        b.box((sx * 3.66, 1.0, 0.08), (0.1, 2.0, 0.1), "Mat_GoalWhite")
        b.box((sx * 3.66, 1.0, 1.22), (0.08, 2.3, 0.08), "Mat_GoalWhite", rot=(-45.0, 0, 0))
    b.box((0, 0, 2.44), (7.48, 0.14, 0.14), "Mat_GoalWhite")
    b.box((0, 2.0, 0.08), (7.48, 0.1, 0.1), "Mat_GoalWhite")
    return b


# ---------------------------------------------------------------------------
# NH-65 Highway & Hyderabad Gateway
# ---------------------------------------------------------------------------
def make_highway_dhaba(mats):
    b = AssetBuilder("Highway_Dhaba", mats)
    # Raised platform
    b.box((0, 0, 0.35), (22.0, 12.0, 0.7), "Mat_DarkConcrete")
    # Main plastered building
    b.box((0, 1.8, 2.6), (20.0, 7.2, 3.8), "Mat_WarmPlaster")
    b.box((0, -1.85, 2.3), (12.0, 0.25, 2.0), "Mat_GlazingTeal")
    # Slanted verandah canopy overhang
    b.box((0, -1.4, 4.75), (22.8, 10.6, 0.5), "Mat_TrackTerracotta", rot=(6.0, 0, 0))
    # Signage fascia board
    b.box((0, -6.4, 4.55), (18.0, 0.45, 1.4), "Mat_WoxsenCoral")
    b.box((0, -6.68, 4.55), (16.4, 0.12, 0.8), "Mat_GoalWhite")
    # Front verandah pillars
    for x in (-9, -3, 3, 9):
        b.box((x, -5.0, 2.3), (0.4, 0.4, 3.8), "Mat_RawConcrete")
    return b


def make_highway_petrol_bunk(mats):
    b = AssetBuilder("Highway_PetrolBunk", mats)
    # Forecourt concrete pad
    b.box((0, 0, 0.15), (24.0, 16.0, 0.3), "Mat_RawConcrete")
    # Wide cantilevered canopy
    b.box((0, -1.2, 5.8), (20.0, 12.0, 0.85), "Mat_GoalWhite")
    b.box((0, -7.25, 5.8), (20.2, 0.25, 0.75), "Mat_EssarBlue")
    b.box((0, -7.32, 6.08), (20.2, 0.2, 0.28), "Mat_WoxsenCoral")
    b.box((0, 4.85, 5.8), (20.2, 0.25, 0.75), "Mat_EssarBlue")
    # Canopy columns & pump islands
    for sx in (-1, 1):
        for sy in (-3.2, 1.2):
            b.cylinder((sx * 6.0, sy, 0.3), 0.32, 0.32, 5.3, 8, "Mat_SteelCharcoal")
        b.box((sx * 3.0, -1.2, 0.55), (1.3, 4.8, 0.5), "Mat_DarkConcrete")
        b.box((sx * 3.0, -1.2, 1.5), (0.75, 1.2, 1.5), "Mat_EssarBlue")
        b.box((sx * 3.0, -1.2, 2.0), (0.8, 0.9, 0.35), "Mat_WoxsenCoral")
    # Back office kiosk
    b.box((0, 6.2, 2.1), (11.0, 3.6, 3.6), "Mat_WarmPlaster")
    b.box((0, 4.35, 2.3), (7.0, 0.2, 1.6), "Mat_GlazingTeal")
    # Roadside price totem
    b.box((11.2, -5.8, 4.2), (1.6, 0.6, 8.4), "Mat_EssarBlue")
    b.box((11.2, -6.12, 6.8), (1.4, 0.12, 1.2), "Mat_WoxsenCoral")
    return b


def make_highway_gantry(mats):
    b = AssetBuilder("Highway_Gantry", mats)
    # Straddles 22m divided highway
    for sx in (-1, 1):
        b.box((sx * 13.0, 0, 4.6), (0.9, 0.9, 9.2), "Mat_SteelCharcoal")
        b.box((sx * 13.0, 0, 0.4), (1.8, 1.8, 0.8), "Mat_DarkConcrete")
    # Overhead truss beam
    b.box((0, 0, 8.8), (27.6, 0.8, 0.9), "Mat_SteelCharcoal")
    b.box((0, 0, 7.6), (26.6, 0.55, 0.45), "Mat_SteelCharcoal")
    # Green NH-65 directional signboards
    b.box((-5.2, -0.55, 8.2), (8.6, 0.2, 2.8), "Mat_SignGreen")
    b.box((5.2, -0.55, 8.2), (8.6, 0.2, 2.8), "Mat_SignGreen")
    b.box((-5.2, -0.68, 8.2), (7.8, 0.08, 0.25), "Mat_GoalWhite")
    b.box((5.2, -0.68, 8.2), (7.8, 0.08, 0.25), "Mat_GoalWhite")
    return b


def make_hyderabad_gateway(mats):
    """Highway entrance toll arch + iconic low-poly Charminar & Cyber Towers vista skyline."""
    b = AssetBuilder("Hyderabad_Gateway", mats)
    # Highway toll/welcome arch spanning NH-65 (28m clear span)
    for sx in (-1, 1):
        b.box((sx * 15.0, 0, 6.2), (2.4, 3.2, 12.4), "Mat_RawConcrete")
        b.box((sx * 15.0, -1.65, 6.2), (0.8, 0.25, 11.4), "Mat_WoxsenCoral")
    b.box((0, 0, 12.2), (35.0, 4.4, 2.2), "Mat_RawConcrete")
    b.box((0, -2.25, 12.2), (30.0, 0.3, 1.1), "Mat_SignGreen")
    b.box((0, -2.42, 12.2), (24.0, 0.1, 0.35), "Mat_GoalWhite")
    # Stylized distant Charminar monument offset north-east behind the gate
    cx, cy = 48.0, 32.0
    b.box((cx, cy, 8.0), (16.0, 16.0, 16.0), "Mat_WarmPlaster")
    b.box((cx, cy, 16.8), (17.2, 17.2, 1.6), "Mat_RawConcrete")
    b.box((cx, cy, 18.6), (13.6, 13.6, 2.4), "Mat_WarmPlaster")
    for sx in (-1, 1):
        for sy in (-1, 1):
            b.cylinder((cx + sx * 8.2, cy + sy * 8.2, 0), 2.2, 1.5, 34.0, 8, "Mat_WarmPlaster")
            b.cylinder((cx + sx * 8.2, cy + sy * 8.2, 34.0), 2.2, 1.8, 1.5, 8, "Mat_RawConcrete")
            b.cylinder((cx + sx * 8.2, cy + sy * 8.2, 35.5), 1.8, 0.15, 5.5, 8, "Mat_WarmPlaster")
    # Stylized Cyber Towers & HITEC City skyline cluster south-east behind gate
    towers = [
        (58.0, -26.0, 22.0, 16.0, 48.0, "Mat_GlazingTeal"),
        (76.0, -34.0, 18.0, 18.0, 62.0, "Mat_RawConcrete"),
        (68.0, 4.0, 20.0, 18.0, 44.0, "Mat_GlazingTeal"),
        (86.0, -8.0, 24.0, 20.0, 74.0, "Mat_DarkConcrete"),
        (92.0, 28.0, 19.0, 16.0, 56.0, "Mat_GlazingTeal"),
        (102.0, -28.0, 22.0, 20.0, 52.0, "Mat_RawConcrete"),
    ]
    for tx, ty, sx, sy, h, mat in towers:
        b.box((tx, ty, h * 0.5), (sx, sy, h), mat)
        b.box((tx, ty, h + 1.0), (sx * 0.72, sy * 0.72, 2.0), "Mat_SteelCharcoal")
    # Cyber Towers cylindrical silhouette crown
    b.cylinder((68.0, -48.0, 0), 11.0, 11.0, 38.0, 12, "Mat_GlazingTeal")
    b.cylinder((68.0, -48.0, 38.0), 12.2, 12.2, 2.4, 12, "Mat_RawConcrete")
    return b


# ---------------------------------------------------------------------------
# Foliage, Granite Boulders & Campus Streetlamps
# ---------------------------------------------------------------------------
def make_tree_neem(mats):
    b = AssetBuilder("Woxsen_Tree_Neem", mats)
    b.cylinder((0, 0, 0), 0.42, 0.24, 3.6, 6, "Mat_BarkBrown")
    b.icosphere((0.0, 0.0, 5.2), (2.7, 2.5, 1.75), 1, "Mat_FoliageDark", jitter=0.14, seed=1)
    b.icosphere((1.2, 0.7, 6.2), (1.75, 1.65, 1.25), 1, "Mat_FoliageMid", jitter=0.14, seed=2)
    b.icosphere((-1.1, -0.5, 5.9), (1.6, 1.5, 1.15), 1, "Mat_FoliageMid", jitter=0.14, seed=3)
    return b


def make_tree_palm(mats):
    b = AssetBuilder("Woxsen_Tree_Palm", mats)
    b.cylinder((0, 0, 0), 0.34, 0.16, 7.6, 6, "Mat_BarkBrown")
    # 7 radiating faceted fronds
    for i in range(7):
        ang = i * (360.0 / 7.0)
        rad = math.radians(ang)
        cx = math.cos(rad) * 1.45
        cy = math.sin(rad) * 1.45
        mat_name = "Mat_FoliageMid" if i % 2 == 0 else "Mat_FoliageDark"
        b.box((cx, cy, 7.35), (2.9, 0.75, 0.18), mat_name, rot=(0, 22.0, ang))
    return b


def make_boulder(mats):
    b = AssetBuilder("Woxsen_Boulder", mats)
    b.icosphere((0, 0, 0.65), (2.1, 1.5, 1.1), 1, "Mat_GraniteRock", jitter=0.28, seed=7)
    b.icosphere((1.4, 0.6, 0.38), (1.1, 0.9, 0.65), 1, "Mat_DarkConcrete", jitter=0.22, seed=11)
    return b


def make_street_lamp(mats):
    b = AssetBuilder("Woxsen_StreetLamp", mats)
    b.box((0, 0, 0.35), (0.55, 0.55, 0.7), "Mat_DarkConcrete")
    b.cylinder((0, 0, 0.7), 0.14, 0.09, 6.2, 6, "Mat_SteelCharcoal")
    b.box((0, -0.75, 6.85), (0.28, 1.8, 0.2), "Mat_SteelCharcoal")
    b.box((0, -1.35, 6.72), (0.24, 0.55, 0.1), "Mat_EmissiveWarm")
    return b


# ---------------------------------------------------------------------------
# Main Execution
# ---------------------------------------------------------------------------
def main():
    reset_scene()
    mats = build_materials()
    col = bpy.data.collections.new("Woxsen_Campus_Kit")
    bpy.context.scene.collection.children.link(col)

    builders = [
        make_main_gate(mats),
        make_fountain(mats),
        make_admin_block(mats),
        make_library_vgc(mats),
        make_kiran_bedi_hall(mats),
        make_ink_and_water(mats),
        make_hostel_block(mats),
        make_blue_embers(mats),
        make_oval_cafe(mats),
        make_sportx(mats),
        make_cricket_pavilion(mats),
        make_floodlight(mats),
        make_goalpost(mats),
        make_highway_dhaba(mats),
        make_highway_petrol_bunk(mats),
        make_highway_gantry(mats),
        make_hyderabad_gateway(mats),
        make_tree_neem(mats),
        make_tree_palm(mats),
        make_boulder(mats),
        make_street_lamp(mats),
    ]

    # Lay out neatly inside the .blend file so opening it shows a clean kit gallery
    x_cursor = 0.0
    for idx, bld in enumerate(builders):
        obj = bld.finalize_and_export(col, export_fbx=True)
        # Arrange gallery grid only after FBX export (so FBXs stay centered at origin!)
        row = idx // 5
        col_i = idx % 5
        obj.location = (col_i * 75.0, -row * 75.0, 0.0)

    bpy.ops.wm.save_as_mainfile(filepath=BLEND_OUT)
    print(f"[SAVED] {BLEND_OUT} with {len(builders)} assets.")


if __name__ == "__main__":
    main()
