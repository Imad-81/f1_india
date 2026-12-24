"""
Generates the upgraded v2 stylized low-poly architectural asset kit for Woxsen University
(Kamkole, NH-65, Hyderabad) using headless Blender 5.1.0.

Key v2 upgrades:
  - Woxsen_AdminBlock: Airport-hangar curved barrel-vault roof, steel portal ribs & arched glass curtain walls (~110m x 44m x 22m)
  - Woxsen_HostelTower15F: Authentic 15-story staggered twin-wing residential tower (~78m x 24m x 51m)
  - Woxsen_HostelMidRise: 6-story stepped residential block (~56m x 20m x 21m) for West hostel wings
  - Woxsen_OvalCafe: Full 3-floor Golden-Ratio elliptical hub (~66m x 44m x 16.5m) with timber/steel fins, rooftop solar ring & skylight oculus
  - Larger MainGate (44m span), VGC Library (86m x 46m x 20m), Kiran Bedi Hall (with rotunda), SportX, Fountain, Gateway
  - New world-density assets: Amphitheater, BushHedge, FloweringBush, Tree_Banyan, Tree_Cypress, CompoundWall, Gazebo, VillageHouse, PowerPylon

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
# Palette (mirrors WoxsenPalette.cs)
# ---------------------------------------------------------------------------
MAT_DEFS = {
    "Mat_RawConcrete":     ("#C9C4BA", 0.85, 0.0, None),
    "Mat_DarkConcrete":    ("#8D8980", 0.88, 0.0, None),
    "Mat_WarmPlaster":     ("#DDD5C7", 0.82, 0.0, None),
    "Mat_SteelCharcoal":   ("#2F353B", 0.45, 0.72, None),
    "Mat_BrushedMetal":    ("#A6B0B8", 0.34, 0.62, None),
    "Mat_GlazingTeal":     ("#5B8090", 0.16, 0.25, None),
    "Mat_WoxsenCoral":     ("#D94B57", 0.58, 0.0, None),
    "Mat_WaterTurquoise":  ("#4C96A8", 0.12, 0.10, None),
    "Mat_TrackTerracotta": ("#B55842", 0.82, 0.0, None),
    "Mat_SolarDark":       ("#233447", 0.22, 0.55, None),
    "Mat_FoliageDark":     ("#3E5C38", 0.88, 0.0, None),
    "Mat_FoliageMid":      ("#567545", 0.86, 0.0, None),
    "Mat_HedgeLush":       ("#3B6235", 0.90, 0.0, None),
    "Mat_Bougainvillea":   ("#C94A6A", 0.78, 0.0, None),
    "Mat_BarkBrown":       ("#5E4A3A", 0.92, 0.0, None),
    "Mat_AsphaltRoad":     ("#3D4147", 0.90, 0.0, None),
    "Mat_RoadLine":        ("#E6E1D3", 0.80, 0.0, None),
    "Mat_DeccanEarth":     ("#9E7B56", 0.92, 0.0, None),
    "Mat_GraniteRock":     ("#7D7971", 0.90, 0.0, None),
    "Mat_EmissiveWarm":    ("#FFE3A3", 0.30, 0.0, "#FFE3A3"),
    "Mat_SignGreen":       ("#1F6B46", 0.55, 0.0, None),
    "Mat_GoalWhite":       ("#ECEAE2", 0.50, 0.0, None),
    "Mat_EssarBlue":       ("#1F4E8C", 0.50, 0.0, None),
    "Mat_VillageOchre":    ("#CFA978", 0.86, 0.0, None),
    "Mat_VillageBlue":     ("#7A9EB0", 0.82, 0.0, None),
    "Mat_CampusLawn":      ("#5A7D49", 0.90, 0.0, None),
}


def hex_to_rgba(h):
    h = h.lstrip("#")
    r, g, b = (int(h[i:i + 2], 16) / 255.0 for i in (0, 2, 4))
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
# Lightweight bmesh Builder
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

    def _assign(self, faces, mat_name):
        idx = self._get_mat_index(mat_name)
        for f in faces:
            f.material_index = idx
            f.smooth = False

    def box(self, center, size, mat_name, rot=(0.0, 0.0, 0.0)):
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
        self._assign(faces, mat_name)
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
            self.bm, cap_ends=True, cap_tris=False, segments=segments,
            radius1=radius_bottom, radius2=radius_top, depth=height, matrix=mat_xform,
        )
        verts = set(res["verts"])
        faces = [f for f in self.bm.faces if all(v in verts for v in f.verts)]
        self._assign(faces, mat_name)
        return faces

    def ellipse_prism(self, base_center, rx, ry, height, segments, mat_name, rx_top=None, ry_top=None):
        rx_top = rx if rx_top is None else rx_top
        ry_top = ry if ry_top is None else ry_top
        cx, cy, cz = base_center
        bot = [self.bm.verts.new((cx + rx * math.cos(2 * math.pi * i / segments),
                                  cy + ry * math.sin(2 * math.pi * i / segments), cz))
               for i in range(segments)]
        top = [self.bm.verts.new((cx + rx_top * math.cos(2 * math.pi * i / segments),
                                  cy + ry_top * math.sin(2 * math.pi * i / segments), cz + height))
               for i in range(segments)]
        faces = []
        for i in range(segments):
            j = (i + 1) % segments
            faces.append(self.bm.faces.new((bot[i], bot[j], top[j], top[i])))
        faces.append(self.bm.faces.new(list(reversed(bot))))
        faces.append(self.bm.faces.new(top))
        self._assign(faces, mat_name)
        return faces

    def ellipse_ring(self, base_center, rx_out, ry_out, rx_in, ry_in, height, segments, mat_name):
        cx, cy, cz = base_center
        bo, bi, to, ti = [], [], [], []
        for i in range(segments):
            a = 2.0 * math.pi * i / segments
            ca, sa = math.cos(a), math.sin(a)
            bo.append(self.bm.verts.new((cx + rx_out * ca, cy + ry_out * sa, cz)))
            bi.append(self.bm.verts.new((cx + rx_in * ca, cy + ry_in * sa, cz)))
            to.append(self.bm.verts.new((cx + rx_out * ca, cy + ry_out * sa, cz + height)))
            ti.append(self.bm.verts.new((cx + rx_in * ca, cy + ry_in * sa, cz + height)))
        faces = []
        for i in range(segments):
            j = (i + 1) % segments
            faces.append(self.bm.faces.new((bo[i], bo[j], to[j], to[i])))
            faces.append(self.bm.faces.new((bi[j], bi[i], ti[i], ti[j])))
            faces.append(self.bm.faces.new((to[i], to[j], ti[j], ti[i])))
            faces.append(self.bm.faces.new((bo[j], bo[i], bi[i], bi[j])))
        self._assign(faces, mat_name)
        return faces

    def barrel_vault_shell(self, x_min, x_max, half_span_y, z_spring, arch_rise, thickness, segs, mat_outer, mat_rim):
        """Extruded thick barrel-vault arch spanning along Y, running along X from x_min to x_max."""
        outer_0, inner_0, outer_1, inner_1 = [], [], [], []
        for i in range(segs + 1):
            t = math.pi * i / segs  # 0 (right/+Y) to pi (left/-Y)
            cy = math.cos(t)
            sz = math.sin(t)
            yo = cy * half_span_y
            zo = z_spring + sz * arch_rise
            yi = cy * max(0.5, half_span_y - thickness)
            zi = z_spring + sz * max(0.5, arch_rise - thickness)
            outer_0.append(self.bm.verts.new((x_min, yo, zo)))
            inner_0.append(self.bm.verts.new((x_min, yi, zi)))
            outer_1.append(self.bm.verts.new((x_max, yo, zo)))
            inner_1.append(self.bm.verts.new((x_max, yi, zi)))
        shell_faces, rim_faces = [], []
        for i in range(segs):
            shell_faces.append(self.bm.faces.new((outer_0[i], outer_1[i], outer_1[i + 1], outer_0[i + 1])))
            shell_faces.append(self.bm.faces.new((inner_1[i], inner_0[i], inner_0[i + 1], inner_1[i + 1])))
            rim_faces.append(self.bm.faces.new((outer_0[i], outer_0[i + 1], inner_0[i + 1], inner_0[i])))
            rim_faces.append(self.bm.faces.new((outer_1[i + 1], outer_1[i], inner_1[i], inner_1[i + 1])))
        # End base caps at spring line
        rim_faces.append(self.bm.faces.new((outer_0[0], inner_0[0], inner_1[0], outer_1[0])))
        rim_faces.append(self.bm.faces.new((inner_0[segs], outer_0[segs], outer_1[segs], inner_1[segs])))
        self._assign(shell_faces, mat_outer)
        self._assign(rim_faces, mat_rim)

    def arch_curtain_wall(self, x_pos, half_span_y, z_base, z_spring, arch_rise, depth, segs, mat_glass):
        """Solid flat-faced arched glass wall closing one hangar end."""
        pts_y = []
        pts_z = []
        for i in range(segs + 1):
            t = math.pi * i / segs
            pts_y.append(math.cos(t) * half_span_y)
            pts_z.append(z_spring + math.sin(t) * arch_rise)
        # Base corners
        hw = depth * 0.5
        front = [self.bm.verts.new((x_pos - hw, half_span_y, z_base))]
        back = [self.bm.verts.new((x_pos + hw, half_span_y, z_base))]
        for i in range(segs + 1):
            front.append(self.bm.verts.new((x_pos - hw, pts_y[i], pts_z[i])))
            back.append(self.bm.verts.new((x_pos + hw, pts_y[i], pts_z[i])))
        front.append(self.bm.verts.new((x_pos - hw, -half_span_y, z_base)))
        back.append(self.bm.verts.new((x_pos + hw, -half_span_y, z_base)))
        faces = [
            self.bm.faces.new(front),
            self.bm.faces.new(list(reversed(back))),
        ]
        n = len(front)
        for i in range(n):
            j = (i + 1) % n
            faces.append(self.bm.faces.new((front[i], back[i], back[j], front[j])))
        self._assign(faces, mat_glass)

    def icosphere(self, center, scale, subdivisions, mat_name, jitter=0.0, seed=0):
        res = bmesh.ops.create_icosphere(self.bm, subdivisions=subdivisions, radius=1.0)
        verts = res["verts"]
        rng = random.Random(seed)
        sx, sy, sz = scale
        cx, cy, cz = center
        for v in verts:
            j = 1.0 + (rng.uniform(-jitter, jitter) if jitter > 0 else 0.0)
            v.co = Vector((cx + v.co.x * sx * j, cy + v.co.y * sy * j, cz + v.co.z * sz * j))
        vset = set(verts)
        faces = [f for f in self.bm.faces if all(v in vset for v in f.verts)]
        self._assign(faces, mat_name)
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
# Hero Campus Assets (v2 Real-Life Proportions)
# ---------------------------------------------------------------------------
def make_main_gate(mats):
    """Grand Woxsen Main Gate spanning 44m across the 2-lane landscaped Entrance Parkway."""
    b = AssetBuilder("Woxsen_MainGate", mats)
    for sx in (-1, 1):
        b.box((sx * 21.8, 0, 7.2), (4.6, 8.2, 14.4), "Mat_RawConcrete")
        b.box((sx * 21.8, -4.15, 7.2), (0.85, 0.3, 14.4), "Mat_WoxsenCoral")
        b.box((sx * 21.8, 4.15, 7.2), (0.85, 0.3, 14.4), "Mat_WoxsenCoral")
    # Inner median portal pillar pair framing the central guard kiosk
    b.box((0, 0, 2.2), (5.8, 6.2, 4.4), "Mat_DarkConcrete")
    b.box((0, 0, 2.75), (6.0, 4.0, 1.55), "Mat_GlazingTeal")
    b.box((0, 0, 4.55), (7.2, 7.6, 0.4), "Mat_SteelCharcoal")
    # Sweeping cantilevered concrete canopy (58m wide)
    b.box((0, 0, 13.8), (58.0, 12.2, 2.2), "Mat_RawConcrete")
    b.box((0, 0, 15.05), (58.6, 12.6, 0.5), "Mat_DarkConcrete")
    b.box((0, -6.15, 13.6), (56.0, 0.3, 0.72), "Mat_WoxsenCoral")
    b.box((0, 6.15, 13.6), (56.0, 0.3, 0.72), "Mat_WoxsenCoral")
    # Steel underside ribs
    for x in range(-18, 19, 6):
        b.box((x, 0, 12.55), (0.55, 11.4, 0.5), "Mat_SteelCharcoal")
    # Dramatic monolith branding wing walls
    for sx in (-1, 1):
        b.box((sx * 33.5, 0.8, 3.2), (16.0, 1.6, 6.4), "Mat_RawConcrete")
        b.box((sx * 33.5, -0.05, 4.2), (12.0, 0.24, 1.2), "Mat_WoxsenCoral" if sx < 0 else "Mat_SteelCharcoal")
        b.box((sx * 48.0, 1.4, 1.8), (13.0, 1.0, 3.6), "Mat_DarkConcrete")
    # Warm soffit downlights
    for x in (-15, -9, -3, 3, 9, 15):
        b.box((x, 0, 12.65), (1.3, 0.7, 0.16), "Mat_EmissiveWarm")
    return b


def make_fountain(mats):
    b = AssetBuilder("Woxsen_Fountain", mats)
    b.ellipse_prism((0, 0, 0), 6.8, 6.8, 0.55, 18, "Mat_DarkConcrete")
    b.ellipse_ring((0, 0, 0.55), 6.2, 6.2, 5.4, 5.4, 1.0, 18, "Mat_RawConcrete")
    b.ellipse_prism((0, 0, 0.55), 5.45, 5.45, 0.72, 18, "Mat_WaterTurquoise")
    b.ellipse_prism((0, 0, 0.55), 2.4, 2.4, 1.65, 14, "Mat_RawConcrete")
    b.ellipse_ring((0, 0, 2.2), 2.7, 2.7, 2.0, 2.0, 0.45, 14, "Mat_DarkConcrete")
    b.ellipse_prism((0, 0, 2.2), 2.05, 2.05, 0.30, 14, "Mat_WaterTurquoise")
    b.cylinder((0, 0, 2.2), 0.78, 0.58, 1.9, 10, "Mat_SteelCharcoal")
    b.cylinder((0, 0, 3.4), 0.90, 0.90, 0.32, 10, "Mat_WoxsenCoral")
    b.cylinder((0, 0, 4.1), 0.25, 0.85, 2.1, 8, "Mat_WaterTurquoise")
    b.cylinder((0, 0, 5.65), 0.82, 0.18, 1.35, 8, "Mat_GoalWhite")
    return b


def make_admin_block(mats):
    """
    Airport-Hangar style Woxsen Admin Block (~110m x 44m x 22m):
    Sweeping faceted barrel-vault metallic roof, external charcoal-steel arch portal ribs,
    full-height arched glass curtain walls with steel mullions, cantilevered arrival canopy
    with angled V-struts, and grounded brutalist concrete side wings.
    """
    b = AssetBuilder("Woxsen_AdminBlock", mats)
    # Wide stepped arrival podium
    b.box((0, 0, 0.55), (112.0, 48.0, 1.1), "Mat_DarkConcrete")
    b.box((0, -1.5, 1.2), (104.0, 44.0, 0.3), "Mat_RawConcrete")

    # Side brutalist concrete plinth walls under vault springline (Y = +/-19.5m, Z up to 9.5m)
    for sy in (-1, 1):
        b.box((0, sy * 18.8, 5.4), (96.0, 2.6, 8.2), "Mat_GlazingTeal")
        b.box((0, sy * 19.6, 9.5), (100.0, 3.2, 1.2), "Mat_RawConcrete")
        b.box((0, sy * 20.1, 1.6), (100.0, 2.4, 1.2), "Mat_RawConcrete")
        # Vertical concrete/steel curtain mullions along sides
        for x in range(-44, 45, 8):
            b.box((x, sy * 20.15, 5.6), (0.65, 0.85, 7.6), "Mat_SteelCharcoal")

    # Concrete horizontal intermediate floor deck visible behind glass
    b.box((0, 0, 5.4), (94.0, 36.0, 0.65), "Mat_RawConcrete")

    # Sweeping faceted airport-hangar barrel vault roof (overhangs ends by 6m -> x=-55..+55!)
    segs = 12
    b.barrel_vault_shell(
        x_min=-55.0, x_max=55.0,
        half_span_y=21.8,
        z_spring=9.6,
        arch_rise=12.4,   # Peak height = 22.0m!
        thickness=1.35,
        segs=segs,
        mat_outer="Mat_BrushedMetal",
        mat_rim="Mat_RawConcrete",
    )

    # Exposed external structural steel arch portal ribs marching along the vault
    for x in range(-48, 49, 12):
        b.barrel_vault_shell(
            x_min=x - 0.55, x_max=x + 0.55,
            half_span_y=22.45,
            z_spring=9.5,
            arch_rise=12.85,
            thickness=0.85,
            segs=segs,
            mat_outer="Mat_SteelCharcoal",
            mat_rim="Mat_SteelCharcoal",
        )
        # Heavy angled steel anchor piers on ground supporting each arch rib
        for sy in (-1, 1):
            b.box((x, sy * 21.8, 4.9), (1.3, 1.8, 9.8), "Mat_SteelCharcoal", rot=(sy * -7.0, 0, 0))

    # Full-height arched glass hangar end curtain walls (iconic airport-terminal glazing!)
    for sx in (-1, 1):
        gx = sx * 48.0
        b.arch_curtain_wall(gx, half_span_y=19.8, z_base=1.1, z_spring=9.6, arch_rise=11.0, depth=0.7, segs=segs, mat_glass="Mat_GlazingTeal")
        # Vertical charcoal-steel curtain wall mullions
        for y in (-16, -12, -8, -4, 0, 4, 8, 12, 16):
            t = max(-0.99, min(0.99, y / 19.8))
            h_top = 9.6 + math.sqrt(max(0.0, 1.0 - t * t)) * 11.0
            b.box((gx + sx * 0.4, y, (1.1 + h_top) * 0.5), (0.45, 0.45, h_top - 1.1), "Mat_SteelCharcoal")
        # Horizontal transoms across arched glazing
        for z in (5.4, 9.8, 14.0, 17.5):
            if z > 9.8:
                ratio = (z - 9.6) / 11.0
                if ratio >= 1.0:
                    continue
                span = 19.8 * math.sqrt(max(0.0, 1.0 - ratio * ratio)) * 2.0
            else:
                span = 39.6
            b.box((gx + sx * 0.45, 0, z), (0.45, span, 0.42), "Mat_SteelCharcoal")

    # Sweeping glass-and-concrete arrival canopy facing -Y (front) with angled V-struts
    b.box((0, -24.2, 6.2), (38.0, 8.6, 0.9), "Mat_RawConcrete")
    b.box((0, -28.5, 6.1), (36.8, 0.3, 0.48), "Mat_WoxsenCoral")
    b.box((0, -24.0, 6.72), (32.0, 6.0, 0.16), "Mat_GlazingTeal")
    for x in (-15, -5, 5, 15):
        b.box((x - 1.2, -26.2, 3.3), (0.45, 0.45, 6.2), "Mat_SteelCharcoal", rot=(0, 16, 0))
        b.box((x + 1.2, -26.2, 3.3), (0.45, 0.45, 6.2), "Mat_SteelCharcoal", rot=(0, -16, 0))
    # Arrival entrance stairs
    b.box((0, -26.5, 0.4), (28.0, 4.2, 0.8), "Mat_RawConcrete")

    # Subtle glowing linear skylight crest ridge along top of hangar vault
    b.box((0, 0, 22.35), (84.0, 4.4, 0.85), "Mat_SteelCharcoal")
    b.box((0, 0, 22.85), (82.0, 3.6, 0.25), "Mat_GlazingTeal")

    # Twin low concrete admin flank wings framing the hangar symmetrically
    for sx in (-1, 1):
        b.box((sx * 54.5, 4.0, 3.8), (11.0, 20.0, 7.6), "Mat_RawConcrete")
        b.box((sx * 54.5, -6.1, 3.8), (8.2, 0.28, 3.8), "Mat_GlazingTeal")
        b.box((sx * 54.5, 4.0, 7.8), (11.8, 20.8, 0.45), "Mat_DarkConcrete")
    return b


def make_hostel_tower_15f(mats):
    """
    Authentic Woxsen 15-Floor Residential Tower (~78m x 24m x 51m):
    Staggered twin-wing massing joined by a recessed glass elevator/bridge core,
    15 crisp articulated floor slabs, staggered balconies, double-height sky-lounge notches,
    vertical shading fins, coral vertical blades, and detailed rooftop mechanical/solar crown.
    """
    b = AssetBuilder("Woxsen_HostelTower15F", mats)
    floors = 15
    fh = 3.2   # 15 * 3.2 = 48.0m + 3.0m rooftop crown = 51.0m total!
    total_h = floors * fh

    # Ground podium base & colonnade lobby
    b.box((0, 0, 0.6), (80.0, 24.0, 1.2), "Mat_DarkConcrete")

    # Twin staggered residential wings: Left (X=-21.5, Y=+2.6), Right (X=+21.5, Y=-2.6)
    wings = [(-21.5, 2.6), (21.5, -2.6)]
    for wx, wy in wings:
        # Inner recessed window core
        b.box((wx, wy, 1.2 + (total_h - 1.2) * 0.5), (33.5, 13.8, total_h - 1.2), "Mat_GlazingTeal")
        # Solid end-wall shear slabs with signature vertical Woxsen coral blade
        outer_sign = -1 if wx < 0 else 1
        end_x = wx + outer_sign * 17.5
        b.box((end_x, wy, total_h * 0.5 + 0.5), (3.4, 16.4, total_h + 1.0), "Mat_RawConcrete")
        b.box((end_x + outer_sign * 1.78, wy, 26.0), (0.28, 1.6, 36.0), "Mat_WoxsenCoral")
        # Thin dark concrete relief strips on end wall
        for ry in (-5.2, 5.2):
            b.box((end_x + outer_sign * 1.72, wy + ry, total_h * 0.5 + 0.5), (0.2, 0.7, total_h - 1.5), "Mat_DarkConcrete")

        # 15 individual crisp floor slabs + alternating balcony parapets!
        for fl in range(floors + 1):
            z = 1.2 + fl * fh
            is_skylounge = fl in (5, 10)  # subtle double-height social terrace band
            slab_d = 17.2 if is_skylounge else 16.0
            b.box((wx, wy, z), (34.8, slab_d, 0.48), "Mat_WarmPlaster")
            if fl < floors:
                # Staggered recessed balcony rails alternating left/right bays per floor
                for bay_idx, bx in enumerate((-12.0, -4.0, 4.0, 12.0)):
                    # Front (-Y) and Back (+Y)
                    for sy in (-1, 1):
                        if is_skylounge and (bay_idx in (1, 2)):
                            continue  # dramatic sky-lounge open recess
                        bal_y = wy + sy * 7.85
                        mat_rail = "Mat_RawConcrete" if (fl + bay_idx) % 2 == 0 else "Mat_DarkConcrete"
                        b.box((wx + bx, bal_y, z + 0.85), (6.6, 0.28, 1.15), mat_rail)
                        # Vertical dividing privacy fin between units
                        b.box((wx + bx + 3.6, wy + sy * 7.25, z + 1.6), (0.35, 1.6, fh - 0.1), "Mat_WarmPlaster")

        # Deep parapet cornice framing top of wing
        b.box((wx, wy, total_h + 1.9), (35.8, 16.8, 1.4), "Mat_DarkConcrete")
        b.box((wx, wy - 8.45, total_h + 1.85), (34.0, 0.24, 0.5), "Mat_WoxsenCoral")
        # Rooftop solar panel arrays & service boxes
        for rx in (-9.0, 2.0, 11.0):
            b.box((wx + rx, wy, total_h + 3.1), (6.6, 5.2, 0.25), "Mat_SolarDark", rot=(14.0, 0, 0))
        b.box((wx + outer_sign * 10.5, wy, total_h + 3.6), (6.8, 6.2, 2.6), "Mat_RawConcrete")

    # Recessed central glass elevator/skybridge core linking both staggered wings
    b.box((0, 0, total_h * 0.5 + 1.0), (11.5, 11.2, total_h + 2.0), "Mat_RawConcrete")
    b.box((0, -5.7, total_h * 0.5 + 1.0), (6.2, 0.4, total_h - 1.5), "Mat_GlazingTeal")
    b.box((0, 5.7, total_h * 0.5 + 1.0), (6.2, 0.4, total_h - 1.5), "Mat_GlazingTeal")
    # Horizontal skybridge steel fins every 3 floors
    for fl in range(3, floors, 3):
        z = 1.2 + fl * fh
        b.box((0, -5.9, z), (8.2, 0.85, 0.65), "Mat_SteelCharcoal")
        b.box((0, 5.9, z), (8.2, 0.85, 0.65), "Mat_SteelCharcoal")
    # Central elevator penthouse crown (reaches ~52m)
    b.box((0, 0, total_h + 3.2), (10.4, 9.6, 2.8), "Mat_SteelCharcoal")
    return b


def make_hostel_midrise(mats):
    """6-floor stepped residential block (~56m x 20m x 21m) for West hostel wings flanking Blue Embers."""
    b = AssetBuilder("Woxsen_HostelMidRise", mats)
    floors = 6
    fh = 3.25
    total_h = floors * fh
    b.box((0, 0, 0.5), (58.0, 19.0, 1.0), "Mat_DarkConcrete")
    b.box((0, 0, 1.0 + total_h * 0.5), (52.0, 14.5, total_h), "Mat_GlazingTeal")
    for fl in range(floors + 1):
        z = 1.0 + fl * fh
        b.box((0, 0, z), (54.4, 16.8, 0.52), "Mat_WarmPlaster")
        if fl < floors:
            for bx in range(-22, 23, 8):
                b.box((bx, -8.25, z + 0.85), (6.4, 0.25, 1.05), "Mat_RawConcrete")
                b.box((bx, 8.25, z + 0.85), (6.4, 0.25, 1.05), "Mat_RawConcrete")
                b.box((bx + 3.8, -7.6, z + 1.6), (0.35, 1.5, fh), "Mat_WarmPlaster")
                b.box((bx + 3.8, 7.6, z + 1.6), (0.35, 1.5, fh), "Mat_WarmPlaster")
    for sx in (-1, 1):
        b.box((sx * 27.2, 0, 1.0 + total_h * 0.5), (4.6, 18.2, total_h + 1.2), "Mat_RawConcrete")
        b.box((sx * 29.55, 0, total_h * 0.55), (0.24, 1.5, 12.0), "Mat_WoxsenCoral")
    b.box((0, 0, total_h + 1.6), (55.4, 17.6, 1.1), "Mat_DarkConcrete")
    for rx in (-14, 0, 14):
        b.box((rx, 0, total_h + 2.7), (5.5, 4.0, 1.4), "Mat_SteelCharcoal")
    return b


def make_oval_cafe(mats):
    """
    3-Floor The Oval (~66m x 44m x 16.5m, Golden Ratio 1:1.6):
    3 fully articulated cantilevered concrete slab rings, floor-to-ceiling teal glass curtain walls
    on every floor, rhythmic vertical steel & timber shading fins, rooftop solar panel ring,
    and raised elliptical skylight oculus.
    """
    b = AssetBuilder("Woxsen_OvalCafe", mats)
    segs = 28
    # Grand stepped elliptical plinth
    b.ellipse_prism((0, 0, 0), 34.5, 22.8, 0.75, segs, "Mat_DarkConcrete")
    b.ellipse_prism((0, 0, 0.75), 32.8, 21.6, 0.45, segs, "Mat_RawConcrete")

    # 3 distinct full stories (4.6m floor-to-floor -> roof slab at Z=15.0m!)
    fh = 4.6
    for fl in range(3):
        z0 = 1.2 + fl * fh
        # Glass core slightly shrinks subtly each level for architectural elegance
        rx_g = 29.0 - fl * 0.5
        ry_g = 18.8 - fl * 0.35
        b.ellipse_prism((0, 0, z0), rx_g, ry_g, fh - 0.55, segs, "Mat_GlazingTeal")
        # Perimeter vertical steel + warm timber shading fins around all 3 floors
        for i in range(0, segs, 1):
            a = 2.0 * math.pi * i / segs
            fx = (rx_g + 0.55) * math.cos(a)
            fy = (ry_g + 0.55) * math.sin(a)
            mat_fin = "Mat_SteelCharcoal" if i % 2 == 0 else "Mat_BarkBrown"
            b.box((fx, fy, z0 + (fh - 0.5) * 0.5), (0.38, 0.72, fh - 0.35), mat_fin, rot=(0, 0, math.degrees(a)))
        # Cantilevered exposed-concrete slab ring + balcony parapet edge
        slab_rx = 32.2 - fl * 0.35
        slab_ry = 21.0 - fl * 0.25
        z_slab = z0 + fh - 0.65
        b.ellipse_ring((0, 0, z_slab), slab_rx, slab_ry, 12.6, 8.2, 0.85, segs, "Mat_RawConcrete")
        if fl < 2:
            # Balcony edge railing
            b.ellipse_ring((0, 0, z_slab + 0.85), slab_rx - 0.15, slab_ry - 0.15, slab_rx - 0.45, slab_ry - 0.45, 0.75, segs, "Mat_SteelCharcoal")
        # Coral accent fascia strip on ground & top floor rings
        if fl in (0, 2):
            b.ellipse_ring((0, 0, z_slab - 0.08), slab_rx + 0.12, slab_ry + 0.12, slab_rx - 0.5, slab_ry - 0.5, 0.35, segs, "Mat_WoxsenCoral")

    # Roof dark concrete coping ring
    b.ellipse_ring((0, 0, 15.2), 31.8, 20.7, 12.2, 7.9, 0.5, segs, "Mat_DarkConcrete")

    # Rooftop dark-blue solar panel ring (matching satellite image!)
    for i in range(0, segs, 2):
        a = 2.0 * math.pi * i / segs
        px = 22.0 * math.cos(a)
        py = 14.3 * math.sin(a)
        b.box((px, py, 16.0), (4.6, 3.0, 0.2), "Mat_SolarDark", rot=(12.0, 0, math.degrees(a) + 90.0))

    # Central raised elliptical skylight oculus (peak ~17.6m)
    b.ellipse_ring((0, 0, 15.2), 13.0, 8.5, 11.4, 7.4, 1.5, segs, "Mat_SteelCharcoal")
    b.ellipse_prism((0, 0, 16.2), 11.6, 7.5, 0.55, segs, "Mat_GlazingTeal")
    b.ellipse_prism((0, 0, 16.75), 8.2, 5.2, 0.45, segs, "Mat_GoalWhite")
    return b


def make_library_vgc(mats):
    """Vithal Gandhi Centre (~86m x 46m x 20m): 80% glazing, deep coffered concrete slabs & solar roof."""
    b = AssetBuilder("Woxsen_Library_VGC", mats)
    b.box((0, 0, 0.6), (88.0, 48.0, 1.2), "Mat_DarkConcrete")
    b.box((0, 0, 1.35), (84.0, 44.0, 0.35), "Mat_RawConcrete")
    b.box((0, 0, 10.2), (76.0, 36.0, 17.6), "Mat_GlazingTeal")
    for sx in (-1, 1):
        for sy in (-1, 1):
            b.box((sx * 38.5, sy * 18.5, 10.4), (5.0, 5.0, 18.4), "Mat_RawConcrete")
    for z in (6.0, 10.6, 15.2):
        b.box((0, 0, z), (83.0, 43.0, 1.15), "Mat_RawConcrete")
    b.box((0, 0, 19.4), (88.0, 48.0, 1.8), "Mat_RawConcrete")
    b.box((0, 0, 20.45), (86.0, 46.0, 0.35), "Mat_DarkConcrete")
    for x in range(-32, 33, 4):
        b.box((x, -18.2, 10.2), (0.34, 0.6, 17.6), "Mat_SteelCharcoal")
        b.box((x, 18.2, 10.2), (0.34, 0.6, 17.6), "Mat_SteelCharcoal")
    for y in range(-14, 15, 4):
        b.box((-38.2, y, 10.2), (0.6, 0.34, 17.6), "Mat_SteelCharcoal")
        b.box((38.2, y, 10.2), (0.6, 0.34, 17.6), "Mat_SteelCharcoal")
    # Rooftop skylight atrium monitor + solar panel flanks
    b.box((0, 0, 21.6), (34.0, 14.0, 2.0), "Mat_SteelCharcoal")
    b.box((0, 0, 22.7), (32.0, 12.0, 0.3), "Mat_GlazingTeal")
    for sx in (-1, 1):
        for ry in (-11.0, 0.0, 11.0):
            b.box((sx * 28.0, ry, 21.2), (16.0, 6.2, 0.22), "Mat_SolarDark", rot=(14.0, 0, 0))
    b.box((0, -22.0, 4.8), (18.0, 0.45, 0.72), "Mat_WoxsenCoral")
    return b


def make_kiran_bedi_hall(mats):
    b = AssetBuilder("Woxsen_KiranBediHall", mats)
    b.box((0, 0, 0.6), (56.0, 42.0, 1.2), "Mat_DarkConcrete")
    b.box((0, 2.0, 8.2), (48.0, 30.0, 14.0), "Mat_RawConcrete")
    b.box((0, 0.2, 16.0), (56.0, 40.0, 1.6), "Mat_DarkConcrete", rot=(5.5, 0, 0))
    b.box((0, -19.2, 13.8), (55.0, 0.45, 0.72), "Mat_WoxsenCoral")
    b.box((0, -13.8, 6.2), (36.0, 6.0, 9.8), "Mat_GlazingTeal")
    # Attached cylindrical auditorium rotunda wing (visible in satellite zoom!)
    b.cylinder((24.0, -6.0, 0.6), 11.5, 11.5, 13.5, 18, "Mat_RawConcrete")
    b.cylinder((24.0, -6.0, 14.1), 12.4, 12.4, 1.2, 18, "Mat_DarkConcrete")
    b.cylinder((24.0, -6.0, 15.3), 8.2, 6.8, 1.6, 18, "Mat_GlazingTeal")
    for sx in (-1, 1):
        for y in (-8, 0, 8, 14):
            b.box((sx * 24.8, y, 8.2), (1.8, 1.4, 14.4), "Mat_DarkConcrete", rot=(0, sx * 7.0, 0))
    for x in (-14, -7, 0, 7, 14):
        b.box((x, -16.8, 7.0), (0.8, 0.8, 12.4), "Mat_SteelCharcoal")
    b.box((0, -19.0, 0.35), (26.0, 3.8, 0.7), "Mat_RawConcrete")
    return b


def make_ink_and_water(mats):
    b = AssetBuilder("Woxsen_InkAndWater", mats)
    b.box((0, 0, 0.5), (42.0, 26.0, 1.0), "Mat_DarkConcrete")
    b.box((0, -6.5, 1.08), (34.0, 10.5, 0.14), "Mat_WaterTurquoise")
    b.box((0, -11.9, 1.15), (35.5, 0.7, 0.42), "Mat_RawConcrete")
    b.box((0, 5.2, 4.0), (34.0, 12.0, 6.0), "Mat_GlazingTeal")
    b.box((0, 3.4, 7.4), (41.0, 18.0, 1.0), "Mat_RawConcrete")
    b.box((0, -5.6, 7.3), (41.0, 0.3, 0.45), "Mat_WoxsenCoral")
    for x in (-15, -5, 5, 15):
        b.box((x, -1.6, 4.1), (0.55, 0.55, 6.2), "Mat_SteelCharcoal")
    b.box((-17.5, 5.2, 4.2), (2.4, 12.8, 6.4), "Mat_RawConcrete")
    return b


def make_blue_embers(mats):
    b = AssetBuilder("Woxsen_BlueEmbers", mats)
    b.box((0, 0, 0.45), (46.0, 32.0, 0.9), "Mat_WarmPlaster")
    b.box((0, -6.8, 0.94), (24.0, 12.0, 0.16), "Mat_WaterTurquoise")
    # 4 separate perimeter coping strips framing the 24.0 x 12.0 water basin (no z-fighting!)
    b.box((0, -0.45, 1.00), (25.4, 0.70, 0.22), "Mat_RawConcrete")
    b.box((0, -13.15, 1.00), (25.4, 0.70, 0.22), "Mat_RawConcrete")
    b.box((-12.35, -6.8, 1.00), (0.70, 12.0, 0.22), "Mat_RawConcrete")
    b.box((12.35, -6.8, 1.00), (0.70, 12.0, 0.22), "Mat_RawConcrete")
    b.box((0, 8.2, 3.6), (36.0, 11.2, 5.4), "Mat_GlazingTeal")
    b.box((0, 7.2, 6.8), (42.0, 16.4, 1.0), "Mat_RawConcrete")
    b.box((0, -1.05, 6.7), (42.0, 0.3, 0.45), "Mat_EssarBlue")
    for x in (-16, -8, 0, 8, 16):
        b.box((x, 1.0, 3.7), (0.5, 0.5, 5.5), "Mat_SteelCharcoal")
    for x in (-15, -12, -9, 9, 12, 15):
        b.box((x, -1.2, 6.4), (0.35, 4.0, 0.35), "Mat_BarkBrown")
    return b


def make_sportx(mats):
    b = AssetBuilder("Woxsen_SportX", mats)
    b.box((0, 0, 0.6), (70.0, 40.0, 1.2), "Mat_DarkConcrete")
    b.box((0, 0, 8.8), (64.0, 34.0, 15.2), "Mat_RawConcrete")
    b.box((0, -17.15, 9.6), (54.0, 0.45, 7.2), "Mat_GlazingTeal")
    b.box((0, 17.15, 9.6), (54.0, 0.45, 7.2), "Mat_GlazingTeal")
    for x in range(-24, 25, 8):
        b.box((x, -17.4, 9.6), (0.65, 1.1, 8.2), "Mat_SteelCharcoal")
        b.box((x, 17.4, 9.6), (0.65, 1.1, 8.2), "Mat_SteelCharcoal")
    b.box((0, 0, 16.9), (68.0, 38.0, 1.4), "Mat_DarkConcrete")
    b.box((0, -19.05, 16.8), (66.5, 0.3, 0.65), "Mat_WoxsenCoral")
    for row_y in (-11.0, -3.8, 3.4, 10.6):
        for col_x in (-21, -7, 7, 21):
            b.box((col_x, row_y, 18.4), (11.5, 4.8, 0.28), "Mat_SolarDark", rot=(16.0, 0, 0))
            b.box((col_x, row_y + 1.4, 17.85), (10.0, 0.38, 1.0), "Mat_SteelCharcoal")
    return b


def make_cricket_pavilion(mats):
    b = AssetBuilder("Woxsen_CricketPavilion", mats)
    b.box((0, 0, 0.5), (50.0, 19.0, 1.0), "Mat_DarkConcrete")
    for i in range(4):
        b.box((0, -6.8 + i * 2.8, 1.2 + i * 1.2), (46.0, 2.8, 1.2), "Mat_RawConcrete")
    b.box((0, 6.2, 6.2), (46.0, 5.6, 10.0), "Mat_RawConcrete")
    b.box((0, 3.3, 7.2), (36.0, 0.35, 3.4), "Mat_GlazingTeal")
    b.box((0, -0.6, 11.4), (52.0, 20.4, 0.95), "Mat_RawConcrete", rot=(-6.0, 0, 0))
    b.box((0, -10.8, 10.35), (51.5, 0.35, 0.45), "Mat_WoxsenCoral")
    for x in (-20, -7, 7, 20):
        b.box((x, 2.8, 6.8), (0.6, 0.6, 10.0), "Mat_SteelCharcoal")
    return b


def make_amphitheater(mats):
    """Concentric curved stepped concrete amphitheater wrapping an oval lawn stage."""
    b = AssetBuilder("Woxsen_Amphitheater", mats)
    segs = 20
    # Lower oval stage lawn & paved inner court
    b.ellipse_prism((0, 0, 0), 17.0, 12.0, 0.35, segs, "Mat_GoalWhite")
    b.ellipse_prism((0, 0, 0.35), 14.5, 9.8, 0.2, segs, "Mat_CampusLawn")
    # 6 rising concentric concrete seating tiers
    for t in range(6):
        rx_in = 17.0 + t * 3.0
        ry_in = 12.0 + t * 2.6
        b.ellipse_ring((0, 0, 0.35 + t * 0.95), rx_in + 3.0, ry_in + 2.6, rx_in, ry_in, 0.95, segs,
                       "Mat_RawConcrete" if t % 2 == 0 else "Mat_DarkConcrete")
    # Top retaining wall rim
    b.ellipse_ring((0, 0, 6.05), 35.8, 28.4, 34.4, 27.2, 0.9, segs, "Mat_RawConcrete")
    return b


def make_floodlight(mats):
    b = AssetBuilder("Woxsen_Floodlight", mats)
    b.box((0, 0, 0.7), (2.6, 2.6, 1.4), "Mat_DarkConcrete")
    b.cylinder((0, 0, 1.4), 0.62, 0.32, 29.0, 8, "Mat_SteelCharcoal")
    b.box((0, -1.0, 30.8), (5.8, 1.0, 3.2), "Mat_SteelCharcoal", rot=(24.0, 0, 0))
    b.box((0, -1.55, 30.7), (5.2, 0.24, 2.5), "Mat_EmissiveWarm", rot=(24.0, 0, 0))
    return b


def make_goalpost(mats):
    b = AssetBuilder("Woxsen_Goalpost", mats)
    for sx in (-1, 1):
        b.cylinder((sx * 4.5, 0, 0), 0.1, 0.1, 3.0, 8, "Mat_GoalWhite")
        b.box((sx * 4.5, 1.2, 0.1), (0.12, 2.4, 0.12), "Mat_GoalWhite")
        b.box((sx * 4.5, 1.2, 1.5), (0.1, 2.8, 0.1), "Mat_GoalWhite", rot=(-45.0, 0, 0))
    b.box((0, 0, 3.0), (9.2, 0.18, 0.18), "Mat_GoalWhite")
    b.box((0, 2.4, 0.1), (9.2, 0.12, 0.12), "Mat_GoalWhite")
    return b


# ---------------------------------------------------------------------------
# NH-65 Highway & Hyderabad Gateway
# ---------------------------------------------------------------------------
def make_highway_dhaba(mats):
    b = AssetBuilder("Highway_Dhaba", mats)
    b.box((0, 0, 0.45), (30.0, 16.0, 0.9), "Mat_DarkConcrete")
    b.box((0, 2.4, 3.4), (27.0, 9.6, 5.0), "Mat_WarmPlaster")
    b.box((0, -2.45, 3.0), (16.0, 0.3, 2.6), "Mat_GlazingTeal")
    b.box((0, -1.8, 6.2), (31.0, 14.0, 0.65), "Mat_TrackTerracotta", rot=(6.0, 0, 0))
    b.box((0, -8.5, 5.9), (24.0, 0.55, 1.8), "Mat_WoxsenCoral")
    b.box((0, -8.85, 5.9), (22.0, 0.15, 1.05), "Mat_GoalWhite")
    for x in (-12, -4, 4, 12):
        b.box((x, -6.6, 3.0), (0.55, 0.55, 5.0), "Mat_RawConcrete")
    return b


def make_highway_petrol_bunk(mats):
    b = AssetBuilder("Highway_PetrolBunk", mats)
    b.box((0, 0, 0.2), (32.0, 22.0, 0.4), "Mat_RawConcrete")
    b.box((0, -1.6, 7.2), (27.0, 16.0, 1.0), "Mat_GoalWhite")
    b.box((0, -9.65, 7.2), (27.2, 0.32, 0.95), "Mat_EssarBlue")
    b.box((0, -9.75, 7.55), (27.2, 0.25, 0.36), "Mat_WoxsenCoral")
    b.box((0, 6.45, 7.2), (27.2, 0.32, 0.95), "Mat_EssarBlue")
    for sx in (-1, 1):
        for sy in (-4.4, 1.6):
            b.cylinder((sx * 8.0, sy, 0.4), 0.42, 0.42, 6.6, 8, "Mat_SteelCharcoal")
        b.box((sx * 4.0, -1.6, 0.7), (1.7, 6.4, 0.6), "Mat_DarkConcrete")
        b.box((sx * 4.0, -1.6, 1.9), (1.0, 1.6, 1.9), "Mat_EssarBlue")
        b.box((sx * 4.0, -1.6, 2.55), (1.05, 1.2, 0.45), "Mat_WoxsenCoral")
    b.box((0, 8.2, 2.7), (14.5, 4.8, 4.6), "Mat_WarmPlaster")
    b.box((0, 5.75, 2.9), (9.5, 0.25, 2.1), "Mat_GlazingTeal")
    b.box((14.8, -7.8, 5.4), (2.2, 0.8, 10.8), "Mat_EssarBlue")
    b.box((14.8, -8.25, 8.8), (1.9, 0.16, 1.6), "Mat_WoxsenCoral")
    return b


def make_highway_gantry(mats):
    b = AssetBuilder("Highway_Gantry", mats)
    for sx in (-1, 1):
        b.box((sx * 17.2, 0, 5.6), (1.1, 1.1, 11.2), "Mat_SteelCharcoal")
        b.box((sx * 17.2, 0, 0.5), (2.2, 2.2, 1.0), "Mat_DarkConcrete")
    b.box((0, 0, 10.8), (36.2, 1.0, 1.1), "Mat_SteelCharcoal")
    b.box((0, 0, 9.2), (35.2, 0.65, 0.55), "Mat_SteelCharcoal")
    b.box((-6.8, -0.68, 10.0), (11.2, 0.25, 3.6), "Mat_SignGreen")
    b.box((6.8, -0.68, 10.0), (11.2, 0.25, 3.6), "Mat_SignGreen")
    b.box((-6.8, -0.84, 10.0), (10.0, 0.1, 0.3), "Mat_GoalWhite")
    b.box((6.8, -0.84, 10.0), (10.0, 0.1, 0.3), "Mat_GoalWhite")
    return b


def make_hyderabad_gateway(mats):
    b = AssetBuilder("Hyderabad_Gateway", mats)
    for sx in (-1, 1):
        b.box((sx * 19.5, 0, 7.6), (3.2, 4.2, 15.2), "Mat_RawConcrete")
        b.box((sx * 19.5, -2.15, 7.6), (1.0, 0.3, 14.0), "Mat_WoxsenCoral")
    b.box((0, 0, 15.0), (45.0, 5.4, 2.8), "Mat_RawConcrete")
    b.box((0, -2.75, 15.0), (39.0, 0.35, 1.4), "Mat_SignGreen")
    b.box((0, -2.95, 15.0), (31.0, 0.12, 0.45), "Mat_GoalWhite")
    # Stylized distant Charminar monument
    cx, cy = 68.0, 44.0
    b.box((cx, cy, 11.0), (22.0, 22.0, 22.0), "Mat_WarmPlaster")
    b.box((cx, cy, 23.0), (24.0, 24.0, 2.2), "Mat_RawConcrete")
    b.box((cx, cy, 25.5), (18.8, 18.8, 3.2), "Mat_WarmPlaster")
    for sx in (-1, 1):
        for sy in (-1, 1):
            b.cylinder((cx + sx * 11.2, cy + sy * 11.2, 0), 3.0, 2.0, 48.0, 8, "Mat_WarmPlaster")
            b.cylinder((cx + sx * 11.2, cy + sy * 11.2, 48.0), 3.0, 2.5, 2.2, 8, "Mat_RawConcrete")
            b.cylinder((cx + sx * 11.2, cy + sy * 11.2, 50.2), 2.5, 0.2, 7.5, 8, "Mat_WarmPlaster")
    # HITEC City skyline cluster
    towers = [
        (82.0, -34.0, 30.0, 22.0, 72.0, "Mat_GlazingTeal"),
        (108.0, -48.0, 24.0, 24.0, 92.0, "Mat_RawConcrete"),
        (96.0, 6.0, 26.0, 24.0, 66.0, "Mat_GlazingTeal"),
        (124.0, -10.0, 34.0, 28.0, 112.0, "Mat_DarkConcrete"),
        (132.0, 38.0, 26.0, 22.0, 84.0, "Mat_GlazingTeal"),
        (144.0, -38.0, 30.0, 26.0, 76.0, "Mat_RawConcrete"),
    ]
    for tx, ty, sx, sy, h, mat in towers:
        b.box((tx, ty, h * 0.5), (sx, sy, h), mat)
        b.box((tx, ty, h + 1.5), (sx * 0.72, sy * 0.72, 3.0), "Mat_SteelCharcoal")
    b.cylinder((98.0, -68.0, 0), 15.0, 15.0, 56.0, 12, "Mat_GlazingTeal")
    b.cylinder((98.0, -68.0, 56.0), 16.8, 16.8, 3.4, 12, "Mat_RawConcrete")
    return b


# ---------------------------------------------------------------------------
# Foliage, Bushes, Density Props & Rural Telangana Context
# ---------------------------------------------------------------------------
def make_bush_hedge(mats):
    b = AssetBuilder("Woxsen_BushHedge", mats)
    b.box((0, 0, 0.55), (5.6, 1.6, 1.1), "Mat_HedgeLush")
    b.icosphere((-1.8, 0.05, 0.95), (1.35, 1.05, 0.72), 1, "Mat_FoliageDark", jitter=0.18, seed=21)
    b.icosphere((0.0, -0.05, 1.08), (1.55, 1.12, 0.80), 1, "Mat_HedgeLush", jitter=0.18, seed=22)
    b.icosphere((1.8, 0.04, 0.92), (1.35, 1.02, 0.68), 1, "Mat_FoliageMid", jitter=0.18, seed=23)
    return b


def make_flowering_bush(mats):
    b = AssetBuilder("Woxsen_FloweringBush", mats)
    b.icosphere((0, 0, 0.72), (1.65, 1.25, 0.82), 1, "Mat_HedgeLush", jitter=0.2, seed=31)
    b.icosphere((-0.65, -0.35, 1.18), (0.62, 0.58, 0.45), 1, "Mat_Bougainvillea", jitter=0.2, seed=32)
    b.icosphere((0.72, 0.30, 1.12), (0.58, 0.54, 0.42), 1, "Mat_Bougainvillea", jitter=0.2, seed=33)
    b.icosphere((0.05, 0.1, 1.32), (0.48, 0.48, 0.36), 1, "Mat_WoxsenCoral", jitter=0.2, seed=34)
    return b


def make_tree_neem(mats):
    b = AssetBuilder("Woxsen_Tree_Neem", mats)
    b.cylinder((0, 0, 0), 0.55, 0.30, 4.6, 6, "Mat_BarkBrown")
    b.icosphere((0.0, 0.0, 6.8), (3.6, 3.3, 2.3), 1, "Mat_FoliageDark", jitter=0.16, seed=1)
    b.icosphere((1.6, 0.9, 8.1), (2.3, 2.1, 1.6), 1, "Mat_FoliageMid", jitter=0.16, seed=2)
    b.icosphere((-1.5, -0.7, 7.6), (2.1, 2.0, 1.5), 1, "Mat_FoliageMid", jitter=0.16, seed=3)
    return b


def make_tree_banyan(mats):
    b = AssetBuilder("Woxsen_Tree_Banyan", mats)
    b.cylinder((0, 0, 0), 1.05, 0.58, 4.8, 7, "Mat_BarkBrown")
    b.cylinder((-1.2, 0.4, 0), 0.25, 0.18, 4.5, 5, "Mat_BarkBrown")
    b.cylinder((1.3, -0.5, 0), 0.25, 0.18, 4.5, 5, "Mat_BarkBrown")
    b.icosphere((0.0, 0.0, 7.5), (6.2, 5.6, 3.0), 1, "Mat_FoliageDark", jitter=0.18, seed=41)
    b.icosphere((2.8, 1.4, 8.6), (3.6, 3.2, 2.1), 1, "Mat_FoliageMid", jitter=0.18, seed=42)
    b.icosphere((-2.6, -1.2, 8.2), (3.8, 3.4, 2.0), 1, "Mat_HedgeLush", jitter=0.18, seed=43)
    return b


def make_tree_cypress(mats):
    b = AssetBuilder("Woxsen_Tree_Cypress", mats)
    b.cylinder((0, 0, 0), 0.28, 0.18, 2.4, 6, "Mat_BarkBrown")
    b.cylinder((0, 0, 2.2), 1.65, 0.72, 4.4, 7, "Mat_HedgeLush")
    b.cylinder((0, 0, 5.8), 1.25, 0.22, 4.8, 7, "Mat_FoliageDark")
    return b


def make_tree_palm(mats):
    b = AssetBuilder("Woxsen_Tree_Palm", mats)
    b.cylinder((0, 0, 0), 0.42, 0.20, 9.6, 6, "Mat_BarkBrown")
    for i in range(7):
        ang = i * (360.0 / 7.0)
        rad = math.radians(ang)
        cx = math.cos(rad) * 1.9
        cy = math.sin(rad) * 1.9
        mat_name = "Mat_FoliageMid" if i % 2 == 0 else "Mat_FoliageDark"
        b.box((cx, cy, 9.3), (3.8, 0.95, 0.22), mat_name, rot=(0, 22.0, ang))
    return b


def make_boulder(mats):
    b = AssetBuilder("Woxsen_Boulder", mats)
    b.icosphere((0, 0, 0.85), (2.7, 1.9, 1.4), 1, "Mat_GraniteRock", jitter=0.28, seed=7)
    b.icosphere((1.8, 0.8, 0.5), (1.4, 1.1, 0.85), 1, "Mat_DarkConcrete", jitter=0.22, seed=11)
    return b


def make_street_lamp(mats):
    b = AssetBuilder("Woxsen_StreetLamp", mats)
    b.box((0, 0, 0.4), (0.65, 0.65, 0.8), "Mat_DarkConcrete")
    b.cylinder((0, 0, 0.8), 0.16, 0.10, 7.6, 6, "Mat_SteelCharcoal")
    # Double-arm lamp for road medians!
    b.box((0, 0, 8.35), (0.3, 3.6, 0.22), "Mat_SteelCharcoal")
    b.box((0, -1.5, 8.20), (0.28, 0.65, 0.12), "Mat_EmissiveWarm")
    b.box((0, 1.5, 8.20), (0.28, 0.65, 0.12), "Mat_EmissiveWarm")
    return b


def make_compound_wall(mats):
    b = AssetBuilder("Woxsen_CompoundWall", mats)
    b.box((0, 0, 0.6), (24.0, 0.85, 1.2), "Mat_DarkConcrete")
    b.box((0, 0, 1.95), (22.0, 0.22, 1.5), "Mat_SteelCharcoal")
    for x in (-12, -6, 0, 6, 12):
        b.box((x, 0, 1.55), (0.95, 1.1, 3.1), "Mat_RawConcrete")
        b.box((x, 0, 3.15), (1.1, 1.25, 0.2), "Mat_WoxsenCoral")
    return b


def make_gazebo(mats):
    b = AssetBuilder("Woxsen_Gazebo", mats)
    b.box((0, 0, 0.25), (10.5, 10.5, 0.5), "Mat_DarkConcrete")
    for sx in (-1, 1):
        for sy in (-1, 1):
            b.box((sx * 4.2, sy * 4.2, 2.2), (0.45, 0.45, 3.6), "Mat_SteelCharcoal")
    b.box((0, 0, 4.15), (11.6, 11.6, 0.55), "Mat_RawConcrete")
    b.box((0, 0, 4.5), (8.2, 8.2, 0.22), "Mat_BarkBrown")
    # Inner bench block
    b.box((0, 0, 0.72), (4.0, 2.2, 0.45), "Mat_WarmPlaster")
    return b


def make_village_house(mats):
    b = AssetBuilder("Woxsen_VillageHouse", mats)
    b.box((0, 0, 0.25), (14.0, 10.0, 0.5), "Mat_DarkConcrete")
    b.box((0, 0, 3.1), (12.8, 8.8, 5.2), "Mat_VillageOchre")
    b.box((0, 0, 5.9), (13.6, 9.6, 0.55), "Mat_RawConcrete")
    b.box((0, -4.45, 3.2), (3.4, 0.2, 2.2), "Mat_GlazingTeal")
    b.box((0, -4.48, 5.15), (12.8, 0.22, 0.65), "Mat_VillageBlue")
    # Rooftop parapet & water tank
    b.box((0, 0, 6.55), (13.2, 9.2, 0.75), "Mat_WarmPlaster")
    b.cylinder((3.6, 1.5, 6.2), 0.9, 0.9, 1.7, 8, "Mat_SteelCharcoal")
    return b


def make_power_pylon(mats):
    b = AssetBuilder("Woxsen_PowerPylon", mats)
    for sx in (-1, 1):
        for sy in (-1, 1):
            b.box((sx * 2.2, sy * 2.2, 10.0), (0.45, 0.45, 20.5), "Mat_SteelCharcoal", rot=(sy * -5.5, sx * 5.5, 0))
    b.box((0, 0, 26.5), (1.8, 1.8, 14.0), "Mat_SteelCharcoal")
    b.box((0, 0, 22.0), (14.0, 0.85, 0.85), "Mat_SteelCharcoal")
    b.box((0, 0, 29.0), (11.0, 0.75, 0.75), "Mat_SteelCharcoal")
    return b


# ---------------------------------------------------------------------------
# Main Execution
# ---------------------------------------------------------------------------
def main():
    reset_scene()
    mats = build_materials()
    col = bpy.data.collections.new("Woxsen_Campus_Kit_v2")
    bpy.context.scene.collection.children.link(col)

    builders = [
        make_main_gate(mats),
        make_fountain(mats),
        make_admin_block(mats),
        make_hostel_tower_15f(mats),
        make_hostel_midrise(mats),
        make_oval_cafe(mats),
        make_library_vgc(mats),
        make_kiran_bedi_hall(mats),
        make_ink_and_water(mats),
        make_blue_embers(mats),
        make_sportx(mats),
        make_cricket_pavilion(mats),
        make_amphitheater(mats),
        make_floodlight(mats),
        make_goalpost(mats),
        make_highway_dhaba(mats),
        make_highway_petrol_bunk(mats),
        make_highway_gantry(mats),
        make_hyderabad_gateway(mats),
        make_bush_hedge(mats),
        make_flowering_bush(mats),
        make_tree_neem(mats),
        make_tree_banyan(mats),
        make_tree_cypress(mats),
        make_tree_palm(mats),
        make_boulder(mats),
        make_street_lamp(mats),
        make_compound_wall(mats),
        make_gazebo(mats),
        make_village_house(mats),
        make_power_pylon(mats),
    ]

    for idx, bld in enumerate(builders):
        obj = bld.finalize_and_export(col, export_fbx=True)
        row = idx // 6
        col_i = idx % 6
        obj.location = (col_i * 115.0, -row * 95.0, 0.0)

    bpy.ops.wm.save_as_mainfile(filepath=BLEND_OUT)
    print(f"[SAVED] {BLEND_OUT} with {len(builders)} v2 assets.")


if __name__ == "__main__":
    main()
