"""
Generates the stylized low-poly articulated Woxsen F1 Race Car using headless Blender 5.1.0.

Outputs:
  - /Users/imadmac/projects/f1_game/blender/cars/woxsen_f1_car.blend
  - /Users/imadmac/projects/f1_game/F1IndiaUnity/Assets/_Project/Art/Models/Cars/F1Car_Chassis.fbx
  - /Users/imadmac/projects/f1_game/F1IndiaUnity/Assets/_Project/Art/Models/Cars/F1Car_Wheel.fbx
  - /Users/imadmac/projects/f1_game/F1IndiaUnity/Assets/_Project/Art/Models/Cars/F1Car_DRSFlap.fbx

Conventions:
  - Metric units, 1 Blender unit = 1m = 1 Unity unit
  - Flat-shaded crisp low-poly surfaces (poly.use_smooth = False)
  - Nose faces -Y in Blender -> +Z forward in Unity (axis_forward='-Z', axis_up='Y')
  - Wheel mount centers (Blender): Front (+/-0.88, -1.78, 0.36), Rear (+/-0.92, +1.55, 0.38)
  - DRS flap pivoted at hinge (0, 0, 0); placed at (0, +2.38, 0.96) in chassis coordinates
"""

import math
import os
import bpy
import bmesh
from mathutils import Matrix, Vector

BLEND_OUT = "/Users/imadmac/projects/f1_game/blender/cars/woxsen_f1_car.blend"
FBX_DIR = "/Users/imadmac/projects/f1_game/F1IndiaUnity/Assets/_Project/Art/Models/Cars"
os.makedirs(os.path.dirname(BLEND_OUT), exist_ok=True)
os.makedirs(FBX_DIR, exist_ok=True)

MAT_DEFS = {
    "Mat_WoxsenCoral":  ("#D94B57", 0.32, 0.15, None),
    "Mat_GoalWhite":    ("#ECEAE2", 0.30, 0.05, None),
    "Mat_CarbonFiber":  ("#24282E", 0.38, 0.25, None),
    "Mat_TireRubber":   ("#1D2024", 0.90, 0.0, None),
    "Mat_AlloyRim":     ("#B8BFC6", 0.28, 0.80, None),
    "Mat_SteelCharcoal":("#2F353B", 0.42, 0.72, None),
    "Mat_GlazingTeal":  ("#5B8090", 0.10, 0.30, None),
    "Mat_BrakeGlow":    ("#FF4E2A", 0.25, 0.0, "#FF4E2A"),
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
                bsdf.inputs["Emission Strength"].default_value = 3.5
        mats[name] = mat
    return mats


class MeshKit:
    def __init__(self, name, mats):
        self.name = name
        self.mats = mats
        self.bm = bmesh.new()
        self.mat_list = []
        self.mat_idx = {}

    def _midx(self, name):
        if name not in self.mat_idx:
            self.mat_idx[name] = len(self.mat_list)
            self.mat_list.append(self.mats[name])
        return self.mat_idx[name]

    def _assign(self, faces, name):
        idx = self._midx(name)
        for f in faces:
            f.material_index = idx
            f.smooth = False

    def box(self, center, size, mat_name, rot=(0.0, 0.0, 0.0)):
        xf = (
            Matrix.Translation(Vector(center))
            @ Matrix.Rotation(math.radians(rot[2]), 4, 'Z')
            @ Matrix.Rotation(math.radians(rot[1]), 4, 'Y')
            @ Matrix.Rotation(math.radians(rot[0]), 4, 'X')
            @ Matrix.Diagonal((size[0], size[1], size[2], 1.0))
        )
        res = bmesh.ops.create_cube(self.bm, size=1.0, matrix=xf)
        vset = set(res["verts"])
        self._assign([f for f in self.bm.faces if all(v in vset for v in f.verts)], mat_name)

    def tapered_box(self, y0, y1, w0, h0, z0, w1, h1, z1, mat_name):
        """Loft a rectangular section from y0 (front/rear) to y1 with independent widths, heights & center Z."""
        v0 = [
            self.bm.verts.new((-w0 * 0.5, y0, z0 - h0 * 0.5)),
            self.bm.verts.new((w0 * 0.5, y0, z0 - h0 * 0.5)),
            self.bm.verts.new((w0 * 0.5, y0, z0 + h0 * 0.5)),
            self.bm.verts.new((-w0 * 0.5, y0, z0 + h0 * 0.5)),
        ]
        v1 = [
            self.bm.verts.new((-w1 * 0.5, y1, z1 - h1 * 0.5)),
            self.bm.verts.new((w1 * 0.5, y1, z1 - h1 * 0.5)),
            self.bm.verts.new((w1 * 0.5, y1, z1 + h1 * 0.5)),
            self.bm.verts.new((-w1 * 0.5, y1, z1 + h1 * 0.5)),
        ]
        faces = [
            self.bm.faces.new((v0[0], v0[3], v0[2], v0[1])),
            self.bm.faces.new((v1[0], v1[1], v1[2], v1[3])),
        ]
        for i in range(4):
            j = (i + 1) % 4
            faces.append(self.bm.faces.new((v0[i], v0[j], v1[j], v1[i])))
        self._assign(faces, mat_name)

    def cyl_x(self, center, r1, r2, width, segs, mat_name):
        cx, cy, cz = center
        xf = Matrix.Translation(Vector((cx, cy, cz))) @ Matrix.Rotation(math.radians(90.0), 4, 'Y')
        res = bmesh.ops.create_cone(
            self.bm, cap_ends=True, cap_tris=False, segments=segs,
            radius1=r1, radius2=r2, depth=width, matrix=xf
        )
        vset = set(res["verts"])
        self._assign([f for f in self.bm.faces if all(v in vset for v in f.verts)], mat_name)

    def ring_x(self, x_pos, r_out, r_in, thick, segs, mat_name):
        x0, x1 = x_pos - thick * 0.5, x_pos + thick * 0.5
        o0, i0, o1, i1 = [], [], [], []
        for s in range(segs):
            a = 2.0 * math.pi * s / segs
            cy, cz = math.cos(a), math.sin(a)
            o0.append(self.bm.verts.new((x0, r_out * cy, r_out * cz)))
            i0.append(self.bm.verts.new((x0, r_in * cy, r_in * cz)))
            o1.append(self.bm.verts.new((x1, r_out * cy, r_out * cz)))
            i1.append(self.bm.verts.new((x1, r_in * cy, r_in * cz)))
        faces = []
        for s in range(segs):
            t = (s + 1) % segs
            faces.append(self.bm.faces.new((o0[s], o0[t], o1[t], o1[s])))
            faces.append(self.bm.faces.new((i1[s], i1[t], i0[t], i0[s])))
            faces.append(self.bm.faces.new((o0[s], i0[s], i0[t], o0[t])))
            faces.append(self.bm.faces.new((i1[s], o1[s], o1[t], i1[t])))
        self._assign(faces, mat_name)

    def strut(self, p0, p1, thick, mat_name):
        a, b = Vector(p0), Vector(p1)
        mid = (a + b) * 0.5
        vec = b - a
        length = vec.length
        if length < 1e-4:
            return
        quat = Vector((0, 0, 1)).rotation_difference(vec.normalized())
        xf = Matrix.Translation(mid) @ quat.to_matrix().to_4x4() @ Matrix.Diagonal((thick, thick, length, 1.0))
        res = bmesh.ops.create_cube(self.bm, size=1.0, matrix=xf)
        vset = set(res["verts"])
        self._assign([f for f in self.bm.faces if all(v in vset for v in f.verts)], mat_name)

    def icosphere(self, center, scale, subdivisions, mat_name):
        res = bmesh.ops.create_icosphere(self.bm, subdivisions=subdivisions, radius=1.0)
        sx, sy, sz = scale
        cx, cy, cz = center
        for v in res["verts"]:
            v.co = Vector((cx + v.co.x * sx, cy + v.co.y * sy, cz + v.co.z * sz))
        vset = set(res["verts"])
        self._assign([f for f in self.bm.faces if all(v in vset for v in f.verts)], mat_name)

    def export(self, col):
        bmesh.ops.recalc_face_normals(self.bm, faces=self.bm.faces)
        mesh = bpy.data.meshes.new(self.name)
        self.bm.to_mesh(mesh)
        self.bm.free()
        for m in self.mat_list:
            mesh.materials.append(m)
        for p in mesh.polygons:
            p.use_smooth = False
        mesh.update()
        obj = bpy.data.objects.new(self.name, mesh)
        col.objects.link(obj)

        bpy.ops.object.select_all(action='DESELECT')
        obj.select_set(True)
        bpy.context.view_layer.objects.active = obj
        path = os.path.join(FBX_DIR, f"{self.name}.fbx")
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
        print(f"[EXPORTED] {self.name}.fbx ({os.path.getsize(path)/1024:.1f} KB, {len(mesh.polygons)} faces)")
        return obj


def build_chassis(mats):
    k = MeshKit("F1Car_Chassis", mats)

    # Undertray carbon floor plank (Z = 0.08..0.14)
    k.box((0, 0.05, 0.11), (1.36, 3.30, 0.06), "Mat_CarbonFiber")
    k.box((0, 1.55, 0.14), (1.16, 0.90, 0.08), "Mat_CarbonFiber")
    # Diffuser fins at rear (+Y)
    for x in (-0.42, -0.21, 0.0, 0.21, 0.42):
        k.box((x, 1.98, 0.18), (0.04, 0.56, 0.18), "Mat_CarbonFiber", rot=(-12, 0, 0))

    # Tapered sleek nose cone & monocoque (nose tip at -2.72 -> cockpit at -0.55)
    k.tapered_box(-2.72, -1.85, 0.24, 0.14, 0.24, 0.44, 0.28, 0.38, "Mat_WoxsenCoral")
    k.tapered_box(-1.85, -0.78, 0.44, 0.28, 0.38, 0.68, 0.46, 0.48, "Mat_WoxsenCoral")
    # Crisp white center racing stripe along nose
    k.tapered_box(-2.68, -0.78, 0.10, 0.03, 0.31, 0.22, 0.03, 0.72, "Mat_GoalWhite")
    # Small carbon nose camera pods
    for sx in (-1, 1):
        k.box((sx * 0.24, -2.05, 0.36), (0.14, 0.22, 0.06), "Mat_CarbonFiber")

    # Multi-plane swept Front Wing (-2.55, width 1.92m)
    k.box((0, -2.56, 0.14), (1.92, 0.44, 0.045), "Mat_CarbonFiber")
    k.box((0, -2.42, 0.22), (1.84, 0.24, 0.035), "Mat_WoxsenCoral", rot=(-12, 0, 0))
    k.box((0, -2.30, 0.28), (1.76, 0.16, 0.030), "Mat_GoalWhite", rot=(-16, 0, 0))
    for sx in (-1, 1):
        k.box((sx * 0.96, -2.48, 0.24), (0.04, 0.58, 0.26), "Mat_CarbonFiber")
        k.box((sx * 0.985, -2.48, 0.28), (0.02, 0.48, 0.08), "Mat_WoxsenCoral")
        # Front wing pylons
        k.box((sx * 0.12, -2.42, 0.24), (0.04, 0.28, 0.20), "Mat_CarbonFiber")

    # Cockpit tub & open seat surround (-0.78..+0.25)
    k.tapered_box(-0.78, 0.30, 0.72, 0.48, 0.44, 0.78, 0.54, 0.46, "Mat_WoxsenCoral")
    # Dark recessed cockpit opening
    k.box((0, -0.18, 0.62), (0.50, 0.72, 0.22), "Mat_CarbonFiber")
    # Stylized Driver Helmet & Visor
    k.icosphere((0, 0.02, 0.76), (0.17, 0.20, 0.17), 1, "Mat_GoalWhite")
    k.box((0, -0.14, 0.76), (0.24, 0.08, 0.08), "Mat_GlazingTeal")

    # Iconic HALO protective hoop
    k.strut((0, -0.70, 0.66), (0, -0.46, 0.88), 0.055, "Mat_CarbonFiber")
    k.strut((0, -0.46, 0.88), (-0.28, -0.18, 0.86), 0.05, "Mat_CarbonFiber")
    k.strut((0, -0.46, 0.88), (0.28, -0.18, 0.86), 0.05, "Mat_CarbonFiber")
    k.strut((-0.28, -0.18, 0.86), (-0.31, 0.24, 0.80), 0.05, "Mat_CarbonFiber")
    k.strut((0.28, -0.18, 0.86), (0.31, 0.24, 0.80), 0.05, "Mat_CarbonFiber")

    # Roll-hoop Airbox + T-Cam camera bar
    k.tapered_box(0.18, 0.78, 0.34, 0.38, 0.88, 0.28, 0.30, 0.82, "Mat_GoalWhite")
    k.box((0, 0.22, 0.88), (0.20, 0.10, 0.18), "Mat_CarbonFiber")
    k.box((0, 0.30, 1.12), (0.38, 0.10, 0.05), "Mat_SteelCharcoal")
    k.box((0, 0.30, 1.07), (0.08, 0.08, 0.12), "Mat_SteelCharcoal")
    k.box((0.20, 0.30, 1.12), (0.05, 0.10, 0.05), "Mat_WoxsenCoral")

    # Sculpted Engine Cover + Shark Fin (+0.25..+1.82)
    k.tapered_box(0.25, 1.72, 0.72, 0.56, 0.44, 0.26, 0.28, 0.38, "Mat_WoxsenCoral")
    k.box((0, 1.12, 0.74), (0.05, 1.12, 0.36), "Mat_GoalWhite")  # Shark fin!
    k.box((0, 1.56, 0.86), (0.05, 0.32, 0.16), "Mat_WoxsenCoral")

    # Sculpted Sidepods with dark radiator intakes
    for sx in (-1, 1):
        k.tapered_box(-0.78, 0.15, 0.48, 0.36, 0.36, 0.52, 0.42, 0.36, "Mat_WoxsenCoral")
        k.tapered_box(0.15, 1.48, 0.52, 0.42, 0.36, 0.22, 0.24, 0.32, "Mat_WoxsenCoral")
        # Move sidepods outward
    # Actually place left/right sidepods properly with offset X:
    k2 = k
    for b_vert_dummy in (0,):
        pass
    # Build sidepods explicitly using boxes + tapers offset in X!
    # (Remove the centered dummy ones by rebuilding cleanly below in separate clean function!)
    return None


def build_chassis_clean(mats):
    k = MeshKit("F1Car_Chassis", mats)

    # Undertray carbon floor plank
    k.box((0, -0.05, 0.11), (1.36, 3.25, 0.06), "Mat_CarbonFiber")
    k.box((0, 1.60, 0.14), (1.16, 0.90, 0.07), "Mat_CarbonFiber")
    # Diffuser strakes
    for x in (-0.42, -0.21, 0.0, 0.21, 0.42):
        k.box((x, 2.02, 0.18), (0.04, 0.54, 0.18), "Mat_CarbonFiber", rot=(-12, 0, 0))

    # Nose cone & monocoque
    k.tapered_box(-2.72, -1.85, 0.24, 0.14, 0.24, 0.44, 0.28, 0.38, "Mat_WoxsenCoral")
    k.tapered_box(-1.85, -0.78, 0.44, 0.28, 0.38, 0.68, 0.46, 0.48, "Mat_WoxsenCoral")
    k.tapered_box(-2.68, -0.78, 0.10, 0.03, 0.32, 0.22, 0.03, 0.72, "Mat_GoalWhite")
    for sx in (-1, 1):
        k.box((sx * 0.24, -2.05, 0.36), (0.14, 0.22, 0.06), "Mat_CarbonFiber")

    # Multi-plane swept Front Wing
    k.box((0, -2.56, 0.14), (1.92, 0.44, 0.045), "Mat_CarbonFiber")
    k.box((0, -2.42, 0.22), (1.84, 0.24, 0.035), "Mat_WoxsenCoral", rot=(-12, 0, 0))
    k.box((0, -2.30, 0.28), (1.76, 0.16, 0.030), "Mat_GoalWhite", rot=(-16, 0, 0))
    for sx in (-1, 1):
        k.box((sx * 0.96, -2.48, 0.24), (0.045, 0.58, 0.26), "Mat_CarbonFiber")
        k.box((sx * 0.985, -2.48, 0.28), (0.02, 0.48, 0.08), "Mat_WoxsenCoral")
        k.box((sx * 0.12, -2.42, 0.24), (0.04, 0.28, 0.20), "Mat_CarbonFiber")

    # Cockpit tub, seat opening, Helmet & Visor
    k.tapered_box(-0.78, 0.30, 0.72, 0.48, 0.44, 0.78, 0.54, 0.46, "Mat_WoxsenCoral")
    k.box((0, -0.18, 0.62), (0.50, 0.72, 0.22), "Mat_CarbonFiber")
    k.icosphere((0, 0.02, 0.76), (0.17, 0.20, 0.17), 1, "Mat_GoalWhite")
    k.box((0, -0.14, 0.76), (0.24, 0.08, 0.08), "Mat_GlazingTeal")

    # Iconic HALO
    k.strut((0, -0.70, 0.66), (0, -0.46, 0.88), 0.055, "Mat_CarbonFiber")
    k.strut((0, -0.46, 0.88), (-0.28, -0.18, 0.86), 0.05, "Mat_CarbonFiber")
    k.strut((0, -0.46, 0.88), (0.28, -0.18, 0.86), 0.05, "Mat_CarbonFiber")
    k.strut((-0.28, -0.18, 0.86), (-0.31, 0.24, 0.80), 0.05, "Mat_CarbonFiber")
    k.strut((0.28, -0.18, 0.86), (0.31, 0.24, 0.80), 0.05, "Mat_CarbonFiber")

    # Airbox + T-Cam
    k.tapered_box(0.18, 0.78, 0.34, 0.38, 0.88, 0.28, 0.30, 0.82, "Mat_GoalWhite")
    k.box((0, 0.20, 0.88), (0.22, 0.10, 0.18), "Mat_CarbonFiber")
    k.box((0, 0.30, 1.12), (0.38, 0.10, 0.05), "Mat_SteelCharcoal")
    k.box((0, 0.30, 1.07), (0.08, 0.08, 0.12), "Mat_SteelCharcoal")
    k.box((0.20, 0.30, 1.12), (0.05, 0.10, 0.05), "Mat_WoxsenCoral")

    # Engine Cover + Shark Fin
    k.tapered_box(0.25, 1.72, 0.72, 0.56, 0.44, 0.26, 0.28, 0.38, "Mat_WoxsenCoral")
    k.box((0, 1.12, 0.74), (0.05, 1.12, 0.36), "Mat_GoalWhite")
    k.box((0, 1.56, 0.86), (0.05, 0.32, 0.16), "Mat_WoxsenCoral")

    # Offset Sculpted Sidepods + Carbon Intakes + Wing Mirrors
    for sx in (-1, 1):
        k.box((sx * 0.56, -0.05, 0.36), (0.48, 1.50, 0.36), "Mat_WoxsenCoral")
        k.box((sx * 0.56, 0.90, 0.32), (0.36, 0.72, 0.28), "Mat_WoxsenCoral", rot=(0, 0, sx * -14))
        # White sponsor stripe along sidepod flank
        k.box((sx * 0.81, -0.05, 0.39), (0.025, 1.25, 0.11), "Mat_GoalWhite")
        # Dark carbon front air intake + floor bargeboard
        k.box((sx * 0.55, -0.81, 0.38), (0.40, 0.08, 0.24), "Mat_CarbonFiber")
        k.box((sx * 0.72, -0.92, 0.22), (0.06, 0.34, 0.20), "Mat_CarbonFiber")
        # Side mirrors
        k.box((sx * 0.58, -0.62, 0.62), (0.18, 0.10, 0.07), "Mat_GoalWhite")
        k.strut((sx * 0.34, -0.62, 0.54), (sx * 0.52, -0.62, 0.60), 0.03, "Mat_CarbonFiber")

    # Double-wishbone Carbon Suspension Struts reaching wheel mounts
    for sx in (-1, 1):
        # Front wheel center: (+/-0.88, -1.78, 0.36)
        k.strut((sx * 0.20, -1.96, 0.44), (sx * 0.82, -1.78, 0.42), 0.035, "Mat_CarbonFiber")
        k.strut((sx * 0.20, -1.58, 0.44), (sx * 0.82, -1.78, 0.42), 0.035, "Mat_CarbonFiber")
        k.strut((sx * 0.18, -1.86, 0.24), (sx * 0.82, -1.78, 0.28), 0.035, "Mat_CarbonFiber")
        k.strut((sx * 0.18, -1.52, 0.24), (sx * 0.82, -1.78, 0.28), 0.035, "Mat_CarbonFiber")
        # Rear wheel center: (+/-0.92, +1.55, 0.38)
        k.strut((sx * 0.24, 1.32, 0.46), (sx * 0.84, 1.55, 0.44), 0.04, "Mat_CarbonFiber")
        k.strut((sx * 0.24, 1.72, 0.44), (sx * 0.84, 1.55, 0.44), 0.04, "Mat_CarbonFiber")
        k.strut((sx * 0.24, 1.38, 0.24), (sx * 0.84, 1.55, 0.28), 0.04, "Mat_CarbonFiber")

    # Rear Crash Structure, Glowing Rain Light & Twin Exhaust Tip
    k.box((0, 2.18, 0.28), (0.20, 0.56, 0.18), "Mat_CarbonFiber")
    k.box((0, 2.47, 0.28), (0.09, 0.05, 0.14), "Mat_BrakeGlow")
    k.cyl_x((0, 2.12, 0.40), 0.055, 0.055, 0.18, 8, "Mat_AlloyRim")

    # Rear Wing lower mainplane, central pylon & sculpted endplates (upper DRS flap is separate FBX!)
    k.box((0, 2.26, 0.78), (1.06, 0.34, 0.05), "Mat_CarbonFiber", rot=(-8, 0, 0))
    k.box((0, 2.22, 0.56), (0.06, 0.30, 0.46), "Mat_CarbonFiber")
    for sx in (-1, 1):
        k.box((sx * 0.54, 2.28, 0.76), (0.04, 0.56, 0.52), "Mat_CarbonFiber")
        k.box((sx * 0.565, 2.28, 0.82), (0.015, 0.44, 0.14), "Mat_WoxsenCoral")
        k.box((sx * 0.565, 2.28, 0.65), (0.015, 0.44, 0.06), "Mat_GoalWhite")

    return k


def build_wheel(mats):
    k = MeshKit("F1Car_Wheel", mats)
    # 16-sided wide F1 slick tire (R = 0.36m, width = 0.36m, centered at origin)
    k.cyl_x((0, 0, 0), 0.36, 0.36, 0.36, 16, "Mat_TireRubber")
    # Faceted alloy rims & Pirelli red soft sidewall stripes on both outer faces!
    for sx in (-1, 1):
        k.ring_x(sx * 0.182, 0.31, 0.27, 0.016, 16, "Mat_WoxsenCoral")
        k.cyl_x((sx * 0.168, 0, 0), 0.21, 0.21, 0.04, 12, "Mat_CarbonFiber")
        k.cyl_x((sx * 0.184, 0, 0), 0.065, 0.055, 0.04, 8, "Mat_AlloyRim")
        for s in range(5):
            a = s * (360.0 / 5.0)
            rad = math.radians(a)
            k.box((sx * 0.18, math.cos(rad) * 0.13, math.sin(rad) * 0.13),
                  (0.025, 0.13, 0.042), "Mat_AlloyRim", rot=(a, 0, 0))
    return k


def build_drs_flap(mats):
    k = MeshKit("F1Car_DRSFlap", mats)
    # Pivoted at rear hinge (0,0,0) -> extends forward (-Y) so rotating around +X opens it up!
    k.box((0, -0.10, 0.02), (1.04, 0.22, 0.045), "Mat_WoxsenCoral", rot=(-14, 0, 0))
    k.box((0, -0.18, 0.05), (1.04, 0.06, 0.022), "Mat_GoalWhite", rot=(-14, 0, 0))
    return k


def main():
    reset_scene()
    mats = build_materials()
    col = bpy.data.collections.new("Woxsen_F1_Car")
    bpy.context.scene.collection.children.link(col)

    chassis = build_chassis_clean(mats).export(col)
    wheel = build_wheel(mats).export(col)
    drs = build_drs_flap(mats).export(col)

    # Arrange preview neatly inside .blend AFTER exporting centered FBXs
    wheel.location = (0.88, -1.78, 0.36)
    drs.location = (0.0, 2.38, 0.96)
    bpy.ops.wm.save_as_mainfile(filepath=BLEND_OUT)
    print(f"[SAVED] {BLEND_OUT}")


if __name__ == "__main__":
    main()
