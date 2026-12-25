"""
Generates 3 new Indian AI traffic vehicles and 11 authentic Indian street-level props
for Hyderabad City using headless Blender 5.1.0.

Outputs into /Users/imadmac/projects/f1_game/F1IndiaUnity/Assets/_Project/Art/Models/Hyderabad/:
  Vehicles (face -Y in Blender -> +Z forward in Unity):
    - Hyd_Traffic_Bus.fbx          (TSRTC Hyderabad City Bus, 9.4m)
    - Hyd_Traffic_Truck.fbx        (Indian "HORN OK PLEASE" cargo lorry, 7.4m)
    - Hyd_Traffic_Scooter.fbx      (Indian scooter + helmeted rider)
  Billboards (double-sided full-UV 0..1 hoardings on 11m monopole + 3 floodlights):
    - Hyd_Prop_Billboard_0.fbx .. Hyd_Prop_Billboard_3.fbx (Mat_HydBillboard_0..3)
  Neon Signs (double-sided full-UV 0..1 signs on steel brackets):
    - Hyd_Prop_NeonSign_0.fbx  (horizontal 5.2x2.6m, Mat_HydNeon_0)
    - Hyd_Prop_NeonSign_1.fbx  (horizontal 5.2x2.6m, Mat_HydNeon_1)
    - Hyd_Prop_NeonSign_2.fbx  (vertical blade 2.2x4.4m, Mat_HydNeon_2)
    - Hyd_Prop_NeonSign_3.fbx  (vertical blade 2.2x4.4m, Mat_HydNeon_3)
  Street Infrastructure:
    - Hyd_Prop_PowerPole.fbx       (9.2m utility pole, twin cross-arms, insulators, transformer)
    - Hyd_Prop_TrafficSignal.fbx   (6.8m cantilevered gantry pole, red/amber/green glowing lenses)
    - Hyd_Prop_ShopStall.fbx       (5.6x3.2x3.4m Indian Irani chai/tiffin stall, awning, glowing fascia)
"""

import math
import os
import bpy
import bmesh
from mathutils import Matrix, Vector

OUT_DIR = "/Users/imadmac/projects/f1_game/F1IndiaUnity/Assets/_Project/Art/Models/Hyderabad"
TEX_DIR = "/Users/imadmac/projects/f1_game/F1IndiaUnity/Assets/_Project/Art/Textures/Realistic"
os.makedirs(OUT_DIR, exist_ok=True)

MAT_DEFS = {
    "Mat_SteelCharcoal": ("#2A2F36", 0.38, 0.72, None),
    "Mat_BrushedMetal":  ("#B2B8BE", 0.28, 0.80, None),
    "Mat_PrecastFacade": ("#7A766F", 0.72, 0.0,  None),
    "Mat_RawConcrete":   ("#C2BDB4", 0.78, 0.0,  None),
    "Mat_WoxsenCoral":   ("#D93B48", 0.30, 0.20, None),
    "Mat_EssarBlue":     ("#1D4E9C", 0.32, 0.18, None),
    "Mat_GoalWhite":     ("#ECEAE2", 0.28, 0.12, None),
    "Mat_FlagSaffron":   ("#EAB320", 0.32, 0.10, None),
    "Mat_SculptureLime": ("#22CC55", 0.25, 0.0,  "#22FF66"),
    "Mat_BarkBrown":     ("#6E4B2F", 0.78, 0.0,  None),
    "Mat_WarmPlaster":   ("#E2DAC8", 0.65, 0.0,  None),
    "Mat_GlazingTeal":   ("#386578", 0.10, 0.45, None),
    "Mat_TireRubber":    ("#1B1E22", 0.88, 0.0,  None),
    "Mat_AlloyRim":      ("#C2C8CE", 0.22, 0.85, None),
    "Mat_EmissiveWarm":  ("#FFCF78", 0.22, 0.0,  "#FFCF78"),
    "Mat_BrakeGlow":     ("#FF3A1E", 0.25, 0.0,  "#FF3A1E"),
    "Mat_HydBillboard_0": ("#FFFFFF", 0.55, 0.0, "#FFFFFF"),
    "Mat_HydBillboard_1": ("#FFFFFF", 0.55, 0.0, "#FFFFFF"),
    "Mat_HydBillboard_2": ("#FFFFFF", 0.55, 0.0, "#FFFFFF"),
    "Mat_HydBillboard_3": ("#FFFFFF", 0.55, 0.0, "#FFFFFF"),
    "Mat_HydNeon_0":      ("#FFFFFF", 0.30, 0.0, "#FFFFFF"),
    "Mat_HydNeon_1":      ("#FFFFFF", 0.30, 0.0, "#FFFFFF"),
    "Mat_HydNeon_2":      ("#FFFFFF", 0.30, 0.0, "#FFFFFF"),
    "Mat_HydNeon_3":      ("#FFFFFF", 0.30, 0.0, "#FFFFFF"),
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
                bsdf.inputs["Emission Strength"].default_value = 2.0
        mats[name] = mat
    return mats


class PropBuilder:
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

    def _assign(self, faces, mat_name, smooth=False, scale=0.4):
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
                    loop[self.uv_layer].uv = (co.x * scale, co.y * scale)
                elif ax >= ay:
                    loop[self.uv_layer].uv = (co.y * scale, co.z * scale)
                else:
                    loop[self.uv_layer].uv = (co.x * scale, co.z * scale)

    def box(self, center, size, mat_name, rot=(0, 0, 0), smooth=False, bevel=0.0):
        prev = set(self.bm.faces)
        xf = (
            Matrix.Translation(Vector(center))
            @ Matrix.Rotation(math.radians(rot[2]), 4, 'Z')
            @ Matrix.Rotation(math.radians(rot[1]), 4, 'Y')
            @ Matrix.Rotation(math.radians(rot[0]), 4, 'X')
            @ Matrix.Diagonal((size[0], size[1], size[2], 1.0))
        )
        res = bmesh.ops.create_cube(self.bm, size=1.0, matrix=xf)
        if bevel > 0.0:
            vset = set(res["verts"])
            edges = [e for e in self.bm.edges if all(v in vset for v in e.verts)]
            bmesh.ops.bevel(self.bm, geom=edges, offset=bevel, segments=1, affect='EDGES', clamp_overlap=True)
        self._assign([f for f in self.bm.faces if f.is_valid and f not in prev], mat_name, smooth=smooth)

    def uv_quad_y(self, center, width, height, face_dir_y, mat_name):
        """Creates a full 0..1 UV-mapped vertical quad facing +Y or -Y so signs/billboards read cleanly both ways."""
        cx, cy, cz = center
        hw, hh = width * 0.5, height * 0.5
        if face_dir_y < 0:
            # Looking from -Y toward +Y: left is -X, right is +X
            pts = [
                (cx - hw, cy, cz - hh),
                (cx + hw, cy, cz - hh),
                (cx + hw, cy, cz + hh),
                (cx - hw, cy, cz + hh),
            ]
        else:
            # Looking from +Y toward -Y: left is +X, right is -X
            pts = [
                (cx + hw, cy, cz - hh),
                (cx - hw, cy, cz - hh),
                (cx - hw, cy, cz + hh),
                (cx + hw, cy, cz + hh),
            ]
        verts = [self.bm.verts.new(p) for p in pts]
        f = self.bm.faces.new(verts)
        f.material_index = self._midx(mat_name)
        f.smooth = False
        uvs = [(0.0, 0.0), (1.0, 0.0), (1.0, 1.0), (0.0, 1.0)]
        for loop, uv in zip(f.loops, uvs):
            loop[self.uv_layer].uv = uv
        return f

    def cyl(self, center, r1, r2, height, segs, mat_name, axis='Z', smooth=True):
        prev = set(self.bm.faces)
        xf = Matrix.Translation(Vector(center))
        if axis == 'X':
            xf = xf @ Matrix.Rotation(math.radians(90.0), 4, 'Y')
        elif axis == 'Y':
            xf = xf @ Matrix.Rotation(math.radians(90.0), 4, 'X')
        bmesh.ops.create_cone(
            self.bm, cap_ends=True, cap_tris=False, segments=segs,
            radius1=r1, radius2=r2, depth=height, matrix=xf
        )
        self._assign([f for f in self.bm.faces if f.is_valid and f not in prev], mat_name, smooth=smooth)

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
            filepath=path, use_selection=True, object_types={'MESH'},
            axis_forward='-Z', axis_up='Y', apply_unit_scale=True,
            apply_scale_options='FBX_SCALE_ALL', mesh_smooth_type='FACE',
            use_mesh_modifiers=True, add_leaf_bones=False, bake_space_transform=True,
        )
        tris = sum(max(0, len(p.vertices) - 2) for p in mesh.polygons)
        print(f"[EXPORTED] {self.name}.fbx | {tris} tris | {os.path.getsize(path)/1024:.1f} KB")
        return obj


# -----------------------------------------------------------------------
# 3 New Indian AI Traffic Vehicles (faces -Y in Blender -> +Z in Unity)
# -----------------------------------------------------------------------
def build_tsrtc_bus(mats):
    p = PropBuilder("Hyd_Traffic_Bus", mats)
    # Lower red skirt, cream-white waist band, blue top accent stripe (TSRTC Metro Express vibe)
    p.box((0, 0.0, 0.92), (2.48, 9.35, 0.88), "Mat_WoxsenCoral", bevel=0.06)
    p.box((0, 0.0, 1.98), (2.50, 9.38, 1.24), "Mat_GoalWhite", bevel=0.05)
    p.box((0, 0.0, 2.86), (2.46, 9.28, 0.56), "Mat_EssarBlue", bevel=0.06)
    p.box((0, 0.0, 3.22), (2.28, 8.70, 0.20), "Mat_GoalWhite")  # AC roof pod
    # Front windshield + side continuous passenger glazing
    p.box((0, -4.69, 2.18), (2.26, 0.08, 1.12), "Mat_GlazingTeal")
    p.box((0,  4.69, 2.22), (2.10, 0.08, 0.90), "Mat_GlazingTeal")
    for sx in (-1, 1):
        p.box((sx * 1.255, 0.15, 2.14), (0.06, 7.80, 0.92), "Mat_GlazingTeal")
        # Bumpers & mirrors
        p.box((sx * 1.36, -4.35, 2.12), (0.22, 0.14, 0.36), "Mat_SteelCharcoal")
    # Amber glowing LED destination board
    p.box((0, -4.68, 2.88), (1.56, 0.08, 0.28), "Mat_EmissiveWarm")
    # Headlights & rear taillights
    for sx in (-1, 1):
        p.box((sx * 0.88, -4.69, 0.84), (0.44, 0.08, 0.22), "Mat_EmissiveWarm")
        p.box((sx * 0.88,  4.69, 0.92), (0.46, 0.08, 0.26), "Mat_BrakeGlow")
    # Front & rear dark bumpers
    p.box((0, -4.72, 0.52), (2.52, 0.18, 0.26), "Mat_SteelCharcoal")
    p.box((0,  4.72, 0.52), (2.52, 0.18, 0.26), "Mat_SteelCharcoal")
    # 4 heavy wheels
    for sx in (-1, 1):
        for wy in (-2.95, 2.75):
            p.cyl((sx * 1.18, wy, 0.48), 0.48, 0.48, 0.34, 12, "Mat_TireRubber", axis='X')
            p.cyl((sx * 1.36, wy, 0.48), 0.26, 0.26, 0.08, 8,  "Mat_AlloyRim",   axis='X')
    return p


def build_indian_truck(mats):
    p = PropBuilder("Hyd_Traffic_Truck", mats)
    # Iconic Indian cargo lorry ("HORN OK PLEASE")
    # Steel chassis frame
    p.box((0, 0.25, 0.58), (2.10, 7.10, 0.28), "Mat_SteelCharcoal")
    # Painted saffron-orange cab with coral crown & windshield
    p.box((0, -2.55, 1.48), (2.28, 2.15, 1.56), "Mat_FlagSaffron", bevel=0.08)
    p.box((0, -2.52, 2.38), (2.16, 2.02, 0.40), "Mat_WoxsenCoral", bevel=0.06)
    p.box((0, -2.42, 2.86), (1.96, 1.45, 0.56), "Mat_FlagSaffron", bevel=0.05)  # ornate crown
    p.box((0, -3.62, 1.92), (1.98, 0.08, 0.72), "Mat_GlazingTeal")
    for sx in (-1, 1):
        p.box((sx * 1.15, -2.55, 1.92), (0.06, 1.25, 0.62), "Mat_GlazingTeal")
    # Heavy front bumper
    p.box((0, -3.68, 0.66), (2.38, 0.22, 0.34), "Mat_SteelCharcoal")
    # Wooden/steel slatted cargo bed
    p.box((0, 1.22, 1.62), (2.36, 4.92, 1.76), "Mat_BarkBrown", bevel=0.04)
    for sz in (1.02, 1.58, 2.14):
        p.box((0, 1.22, sz), (2.42, 4.96, 0.14), "Mat_SteelCharcoal")
    # Rear colorful tailgate bar + tarp peak
    p.box((0, 3.68, 1.55), (2.28, 0.10, 1.25), "Mat_FlagSaffron")
    p.box((0, 3.74, 1.55), (1.88, 0.06, 0.32), "Mat_EssarBlue")
    p.box((0, 1.22, 2.74), (2.18, 4.80, 0.52), "Mat_EssarBlue", bevel=0.14)
    # Headlights & taillights
    for sx in (-1, 1):
        p.box((sx * 0.84, -3.64, 1.06), (0.34, 0.08, 0.20), "Mat_EmissiveWarm")
        p.box((sx * 0.88,  3.72, 0.74), (0.36, 0.08, 0.20), "Mat_BrakeGlow")
    # 6 wheels (1 front axle, 2 rear tandem axles)
    for sx in (-1, 1):
        for wy in (-2.48, 1.38, 2.66):
            p.cyl((sx * 1.10, wy, 0.48), 0.48, 0.48, 0.30, 12, "Mat_TireRubber", axis='X')
            p.cyl((sx * 1.26, wy, 0.48), 0.24, 0.24, 0.08, 8,  "Mat_AlloyRim",   axis='X')
    return p


def build_scooter(mats):
    p = PropBuilder("Hyd_Traffic_Scooter", mats)
    # Indian scooter (Activa style) + helmeted rider (faces -Y -> +Z Unity)
    p.box((0, 0.0, 0.44), (0.56, 1.52, 0.26), "Mat_EssarBlue", bevel=0.05)
    p.box((0, -0.56, 0.78), (0.52, 0.34, 0.62), "Mat_EssarBlue", rot=(14, 0, 0), bevel=0.05)
    p.box((0, 0.38, 0.74), (0.44, 0.86, 0.28), "Mat_SteelCharcoal", bevel=0.05)  # seat
    # Handlebar
    p.box((0, -0.54, 1.14), (0.68, 0.14, 0.12), "Mat_SteelCharcoal")
    # Single warm headlight + rear brake light
    p.cyl((0, -0.64, 1.12), 0.10, 0.10, 0.10, 8, "Mat_EmissiveWarm", axis='Y')
    p.box((0, 0.82, 0.74), (0.18, 0.06, 0.10), "Mat_BrakeGlow")
    # Rider torso, legs & helmet
    p.box((0, 0.16, 1.24), (0.46, 0.34, 0.64), "Mat_WoxsenCoral", rot=(10, 0, 0), bevel=0.06)
    p.box((0, 0.10, 1.72), (0.28, 0.30, 0.30), "Mat_GoalWhite", bevel=0.09)
    p.box((0, -0.05, 1.72), (0.24, 0.08, 0.14), "Mat_GlazingTeal")
    for sx in (-1, 1):
        p.box((sx * 0.22, -0.18, 0.78), (0.14, 0.36, 0.42), "Mat_SteelCharcoal", rot=(-22, 0, 0))
    # 2 wheels
    for wy in (-0.68, 0.64):
        p.cyl((0, wy, 0.24), 0.24, 0.24, 0.14, 10, "Mat_TireRubber", axis='X')
        p.cyl((0, wy, 0.24), 0.11, 0.11, 0.17, 8,  "Mat_AlloyRim",   axis='X')
    return p


# -----------------------------------------------------------------------
# 4 Roadside Indian Billboards (12m x 5.8m hoarding on 11m monopole)
# -----------------------------------------------------------------------
def build_billboard(mats, idx):
    p = PropBuilder(f"Hyd_Prop_Billboard_{idx}", mats)
    # Concrete base plinth + tall steel monopole rising to 11.2m
    p.cyl((0, 0, 0.45), 0.95, 0.80, 0.90, 10, "Mat_RawConcrete")
    p.cyl((0, 0, 5.20), 0.48, 0.38, 9.20, 10, "Mat_SteelCharcoal")
    # Horizontal support truss & backing frame centered at Z=11.0m
    p.box((0, 0, 11.0), (12.4, 0.44, 6.2), "Mat_SteelCharcoal", bevel=0.04)
    p.box((0, 0, 7.72), (12.6, 0.80, 0.34), "Mat_SteelCharcoal")  # maintenance catwalk
    # Double-sided full 0..1 UV graphic hoarding faces!
    mat_name = f"Mat_HydBillboard_{idx}"
    p.uv_quad_y((0, -0.25, 11.0), 12.0, 5.8, -1, mat_name)
    p.uv_quad_y((0,  0.25, 11.0), 12.0, 5.8,  1, mat_name)
    # 3 warm floodlight arms on both sides
    for fx in (-4.0, 0.0, 4.0):
        for sy in (-1, 1):
            p.box((fx, sy * 1.10, 7.95), (0.12, 1.45, 0.10), "Mat_BrushedMetal")
            p.box((fx, sy * 1.72, 8.10), (0.48, 0.28, 0.16), "Mat_EmissiveWarm")
    return p


# -----------------------------------------------------------------------
# 4 Glowing Neon Signs (2 horizontal shopfront + 2 vertical blades)
# -----------------------------------------------------------------------
def build_neon_sign(mats, idx, vertical=False):
    p = PropBuilder(f"Hyd_Prop_NeonSign_{idx}", mats)
    mat_name = f"Mat_HydNeon_{idx}"
    if not vertical:
        w, h = 5.4, 2.7
        p.box((0, 0, 0), (w + 0.32, 0.24, h + 0.32), "Mat_SteelCharcoal", bevel=0.03)
        p.uv_quad_y((0, -0.15, 0), w, h, -1, mat_name)
        p.uv_quad_y((0,  0.15, 0), w, h,  1, mat_name)
        # Mounting brackets on bottom
        for bx in (-1.9, 1.9):
            p.box((bx, 0, -(h * 0.5 + 0.55)), (0.18, 0.18, 0.90), "Mat_SteelCharcoal")
    else:
        w, h = 2.4, 4.8
        p.box((0, 0, 0), (w + 0.28, 0.24, h + 0.28), "Mat_SteelCharcoal", bevel=0.03)
        p.uv_quad_y((0, -0.15, 0), w, h, -1, mat_name)
        p.uv_quad_y((0,  0.15, 0), w, h,  1, mat_name)
        # Side mounting arms extending from building edge (-X)
        for bz in (-1.6, 1.6):
            p.box((-(w * 0.5 + 0.55), 0, bz), (1.10, 0.16, 0.16), "Mat_SteelCharcoal")
    return p


# -----------------------------------------------------------------------
# Indian Utility Power Pole with Twin Cross-Arms & Distribution Transformer
# -----------------------------------------------------------------------
def build_power_pole(mats):
    p = PropBuilder("Hyd_Prop_PowerPole", mats)
    # Concrete utility pole (9.2m tall)
    p.box((0, 0, 4.6), (0.34, 0.34, 9.2), "Mat_RawConcrete", bevel=0.03)
    p.box((0, 0, 0.25), (0.58, 0.58, 0.50), "Mat_PrecastFacade")
    # Twin galvanized cross-arms at 7.8m and 8.8m (wires attach here!)
    for cz in (7.8, 8.8):
        p.box((0, 0, cz), (2.40, 0.16, 0.16), "Mat_SteelCharcoal")
        for sx in (-1.05, 0.0, 1.05):
            # Ceramic pin insulators
            p.cyl((sx, 0, cz + 0.18), 0.09, 0.07, 0.24, 6, "Mat_GoalWhite")
    # Mounted distribution transformer box at 4.6m (classic Indian street look!)
    p.box((0, -0.58, 4.85), (1.15, 0.78, 1.18), "Mat_BrushedMetal", bevel=0.04)
    p.box((0, -0.58, 4.22), (1.35, 0.92, 0.14), "Mat_SteelCharcoal")
    # Coiled cable junction bundle near 5.9m
    p.cyl((0.26, 0.18, 6.05), 0.26, 0.26, 0.16, 8, "Mat_SteelCharcoal", axis='Y')
    return p


# -----------------------------------------------------------------------
# Cantilevered Indian Traffic Signal Gantry
# -----------------------------------------------------------------------
def build_traffic_signal(mats):
    p = PropBuilder("Hyd_Prop_TrafficSignal", mats)
    # Main vertical pole (6.8m) + horizontal cantilever arm (5.6m over road)
    p.cyl((0, 0, 0.35), 0.42, 0.36, 0.70, 8, "Mat_PrecastFacade")
    p.cyl((0, 0, 3.45), 0.18, 0.14, 6.80, 8, "Mat_SteelCharcoal")
    p.box((2.80, 0, 6.45), (5.60, 0.18, 0.18), "Mat_SteelCharcoal")
    # Signal housing hanging from arm tip at x=4.8m
    for sy in (-1, 1):
        p.box((4.80, sy * 0.14, 5.75), (0.58, 0.28, 1.56), "Mat_SteelCharcoal", bevel=0.03)
        p.cyl((4.80, sy * 0.29, 6.20), 0.18, 0.18, 0.08, 8, "Mat_BrakeGlow", axis='Y')
        p.cyl((4.80, sy * 0.29, 5.75), 0.18, 0.18, 0.08, 8, "Mat_EmissiveWarm", axis='Y')
        p.cyl((4.80, sy * 0.29, 5.30), 0.18, 0.18, 0.08, 8, "Mat_SculptureLime", axis='Y')
    # Secondary pole-side signal head at z=3.4m
    p.box((0.28, 0, 3.45), (0.34, 0.44, 1.28), "Mat_SteelCharcoal")
    p.cyl((0.28, -0.24, 3.82), 0.13, 0.13, 0.06, 8, "Mat_BrakeGlow", axis='Y')
    p.cyl((0.28, -0.24, 3.45), 0.13, 0.13, 0.06, 8, "Mat_EmissiveWarm", axis='Y')
    p.cyl((0.28, -0.24, 3.08), 0.13, 0.13, 0.06, 8, "Mat_SculptureLime", axis='Y')
    return p


# -----------------------------------------------------------------------
# Indian Irani Chai / Tiffin / Kirana Roadside Shop Stall
# -----------------------------------------------------------------------
def build_shop_stall(mats):
    p = PropBuilder("Hyd_Prop_ShopStall", mats)
    # Concrete plinth & masonry walls (5.6m wide x 3.2m deep x 3.4m tall)
    p.box((0, 0, 0.14), (5.80, 3.40, 0.28), "Mat_RawConcrete")
    p.box((0, 0.12, 1.82), (5.40, 2.95, 3.10), "Mat_WarmPlaster", bevel=0.03)
    # Open glowing shopfront counter interior facing -Y (toward road)
    p.box((0, -1.16, 1.12), (4.80, 0.56, 0.96), "Mat_BarkBrown")
    p.box((0, -1.36, 2.02), (4.65, 0.18, 1.30), "Mat_EmissiveWarm")  # warm lit interior!
    # Sloped striped awning overhang
    p.box((0, -1.96, 2.74), (5.65, 1.65, 0.14), "Mat_WoxsenCoral", rot=(-16, 0, 0))
    for ax in (-2.0, -0.65, 0.65, 2.0):
        p.box((ax, -1.96, 2.77), (0.58, 1.66, 0.12), "Mat_GoalWhite", rot=(-16, 0, 0))
    # Support awning posts
    for sx in (-2.65, 2.65):
        p.cyl((sx, -2.55, 1.28), 0.06, 0.06, 2.56, 6, "Mat_SteelCharcoal")
    # Glowing neon fascia signboard above awning
    p.box((0, -1.42, 3.48), (5.35, 0.24, 1.38), "Mat_SteelCharcoal")
    p.uv_quad_y((0, -1.56, 3.48), 5.10, 1.20, -1, "Mat_HydNeon_0")
    return p


def main():
    reset_scene()
    mats = build_materials()
    col = bpy.data.collections.new("HyderabadIndianCity")
    bpy.context.scene.collection.children.link(col)

    builders = [
        build_tsrtc_bus(mats),
        build_indian_truck(mats),
        build_scooter(mats),
        build_billboard(mats, 0),
        build_billboard(mats, 1),
        build_billboard(mats, 2),
        build_billboard(mats, 3),
        build_neon_sign(mats, 0, vertical=False),
        build_neon_sign(mats, 1, vertical=False),
        build_neon_sign(mats, 2, vertical=True),
        build_neon_sign(mats, 3, vertical=True),
        build_power_pole(mats),
        build_traffic_signal(mats),
        build_shop_stall(mats),
    ]
    for b in builders:
        b.export(col)


if __name__ == "__main__":
    main()
