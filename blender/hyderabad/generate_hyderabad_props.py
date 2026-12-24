"""
Generates Hyderabad street-circuit props and Indian AI city traffic vehicles
using headless Blender 5.1.0.

Outputs into /Users/imadmac/projects/f1_game/F1IndiaUnity/Assets/_Project/Art/Models/Hyderabad/:
  - Hyd_Prop_BoostArch.fbx          (26m overhead DRS boost gantry arch)
  - Hyd_Prop_RoundaboutMonument.fbx (iconic sculptural twin-arch roundabout centerpiece)
  - Hyd_Traffic_Auto.fbx            (Indian yellow-and-green Auto-Rickshaw, faces +Z in Unity)
  - Hyd_Traffic_Sedan.fbx           (modern Hyderabad city cab/sedan, faces +Z in Unity)

Conventions:
  - Metric 1m = 1 Unity unit, pivot at ground center (0, 0, 0)
  - Vehicles face -Y in Blender -> +Z forward in Unity (axis_forward='-Z', axis_up='Y')
"""

import math
import os
import bpy
import bmesh
from mathutils import Matrix, Vector

OUT_DIR = "/Users/imadmac/projects/f1_game/F1IndiaUnity/Assets/_Project/Art/Models/Hyderabad"
os.makedirs(OUT_DIR, exist_ok=True)

MAT_DEFS = {
    "Mat_SteelCharcoal": ("#2A2F36", 0.38, 0.72, None),
    "Mat_BrushedMetal":  ("#B2B8BE", 0.28, 0.80, None),
    "Mat_PrecastFacade": ("#66625C", 0.72, 0.0,  None),
    "Mat_WoxsenCoral":   ("#D93B48", 0.30, 0.20, None),
    "Mat_GoalWhite":     ("#ECEAE2", 0.28, 0.12, None),
    "Mat_EmissiveWarm":  ("#FFCF78", 0.22, 0.0,  "#FFCF78"),
    "Mat_FlagSaffron":   ("#EAB320", 0.32, 0.10, None),
    "Mat_SculptureLime": ("#2B8E42", 0.38, 0.10, None),
    "Mat_GlazingTeal":   ("#386578", 0.10, 0.45, None),
    "Mat_TireRubber":    ("#1B1E22", 0.88, 0.0,  None),
    "Mat_AlloyRim":      ("#C2C8CE", 0.22, 0.85, None),
    "Mat_BrakeGlow":     ("#FF3A1E", 0.25, 0.0,  "#FF3A1E"),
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

    def tube(self, pts, rad, segs, mat_name):
        prev = set(self.bm.faces)
        rings = []
        pr = Vector((1, 0, 0))
        for i, p in enumerate(pts):
            pt = Vector(p)
            if i == 0: tang = (Vector(pts[1]) - pt).normalized()
            elif i == len(pts) - 1: tang = (pt - Vector(pts[i - 1])).normalized()
            else: tang = (Vector(pts[i + 1]) - Vector(pts[i - 1])).normalized()
            ref = pr - tang * pr.dot(tang)
            if ref.length < 1e-4:
                alt = Vector((0, 1, 0)) if abs(tang.x) > 0.8 else Vector((1, 0, 0))
                ref = alt - tang * alt.dot(tang)
            right = ref.normalized()
            up = tang.cross(right).normalized()
            pr = right
            rings.append([self.bm.verts.new(pt + (right * math.cos(2 * math.pi * s / segs) + up * math.sin(2 * math.pi * s / segs)) * rad) for s in range(segs)])
        for i in range(len(rings) - 1):
            r0, r1 = rings[i], rings[i + 1]
            for s in range(segs):
                t = (s + 1) % segs
                self.bm.faces.new((r0[s], r0[t], r1[t], r1[s]))
        self._assign([f for f in self.bm.faces if f.is_valid and f not in prev], mat_name, smooth=True)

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


def build_boost_arch(mats):
    p = PropBuilder("Hyd_Prop_BoostArch", mats)
    # Angled steel portal legs flanking 24m avenue (span 26m)
    for sx in (-1, 1):
        p.box((sx * 13.4, 0, 0.7), (2.2, 2.8, 1.4), "Mat_PrecastFacade")
        p.box((sx * 13.0, 0, 5.2), (1.4, 1.8, 8.6), "Mat_SteelCharcoal", rot=(0, sx * 8, 0))
        p.box((sx * 12.2, -0.95, 5.2), (0.35, 0.16, 7.2), "Mat_EmissiveWarm", rot=(0, sx * 8, 0))
        p.box((sx * 12.2,  0.95, 5.2), (0.35, 0.16, 7.2), "Mat_EmissiveWarm", rot=(0, sx * 8, 0))
    # Overhead gantry truss beam
    p.box((0, 0, 9.5), (27.4, 2.2, 1.65), "Mat_SteelCharcoal", bevel=0.08)
    p.box((0, 0, 10.45), (25.6, 1.6, 0.35), "Mat_BrushedMetal")
    # Glowing coral + amber DRS boost chevron bars on BOTH faces
    for sy in (-1, 1):
        p.box((0, sy * 1.15, 9.55), (22.0, 0.18, 0.55), "Mat_WoxsenCoral")
        for cx in (-8.0, -4.0, 0.0, 4.0, 8.0):
            p.box((cx, sy * 1.18, 8.95), (2.2, 0.18, 0.28), "Mat_EmissiveWarm")
    return p


def build_roundabout_monument(mats):
    p = PropBuilder("Hyd_Prop_RoundaboutMonument", mats)
    # Tiered granite circular pedestal
    p.cyl((0, 0, 0.6), 9.2, 8.6, 1.2, 16, "Mat_PrecastFacade")
    p.cyl((0, 0, 1.6), 6.2, 5.4, 0.9, 16, "Mat_BrushedMetal")
    # Soaring twin twisting steel & coral sculpture arches
    for ang_deg in (0, 90):
        rad = math.radians(ang_deg)
        ca, sa = math.cos(rad), math.sin(rad)
        pts = []
        for i in range(13):
            t = i / 12.0
            a = t * math.pi
            r = math.cos(a) * 5.2
            z = 1.6 + math.sin(a) * 14.5
            pts.append((r * ca, r * sa, z))
        p.tube(pts, 0.62 if ang_deg == 0 else 0.48, 8, "Mat_WoxsenCoral" if ang_deg == 0 else "Mat_BrushedMetal")
    # Central glowing golden halo sphere suspended inside arches
    p.cyl((0, 0, 9.5), 1.85, 1.85, 0.55, 14, "Mat_EmissiveWarm")
    p.cyl((0, 0, 9.5), 2.35, 2.35, 0.35, 14, "Mat_SteelCharcoal")
    # Vertical brushed-metal spire
    p.cyl((0, 0, 10.5), 0.28, 0.10, 17.0, 8, "Mat_BrushedMetal")
    return p


def build_auto_rickshaw(mats):
    """Iconic Indian yellow-and-green Auto-Rickshaw (faces -Y in Blender -> +Z in Unity)."""
    p = PropBuilder("Hyd_Traffic_Auto", mats)
    # Lower green chassis skirt & cabin tub
    p.box((0, 0.12, 0.56), (1.32, 2.42, 0.52), "Mat_SculptureLime", bevel=0.05)
    # Classic golden-yellow mid body & curved front apron
    p.box((0, -0.82, 0.80), (1.24, 0.62, 0.62), "Mat_FlagSaffron", rot=(14, 0, 0), bevel=0.06)
    p.box((0,  0.46, 0.96), (1.30, 1.62, 0.46), "Mat_FlagSaffron", bevel=0.04)
    # Black curved canopy roof + rear drop curtain
    p.box((0, 0.26, 1.60), (1.34, 2.15, 0.26), "Mat_SteelCharcoal", bevel=0.09)
    p.box((0, 1.24, 1.26), (1.28, 0.16, 0.62), "Mat_SteelCharcoal", bevel=0.04)
    # Windshield & support pillars
    p.box((0, -0.78, 1.26), (1.12, 0.12, 0.48), "Mat_GlazingTeal", rot=(18, 0, 0))
    for sx in (-1, 1):
        p.box((sx * 0.61, -0.74, 1.26), (0.08, 0.08, 0.56), "Mat_SteelCharcoal", rot=(18, 0, 0))
        p.box((sx * 0.62,  0.32, 1.28), (0.07, 0.07, 0.54), "Mat_SteelCharcoal")
    # 3 wheels (1 front steering + 2 rear)
    p.cyl((0, -1.04, 0.26), 0.26, 0.26, 0.18, 12, "Mat_TireRubber", axis='X')
    for sx in (-1, 1):
        p.cyl((sx * 0.64, 0.86, 0.26), 0.26, 0.26, 0.18, 12, "Mat_TireRubber", axis='X')
        p.cyl((sx * 0.72, 0.86, 0.26), 0.12, 0.12, 0.06, 8,  "Mat_AlloyRim",   axis='X')
        # Rear brake lights
        p.box((sx * 0.48, 1.34, 0.62), (0.20, 0.06, 0.12), "Mat_BrakeGlow")
    # Single warm headlight in front center
    p.cyl((0, -1.14, 0.74), 0.11, 0.11, 0.08, 10, "Mat_EmissiveWarm", axis='Y')
    return p


def build_sedan(mats):
    """Sleek modern Hyderabad city cab / sedan (faces -Y in Blender -> +Z in Unity)."""
    p = PropBuilder("Hyd_Traffic_Sedan", mats)
    # Lower body slab
    p.box((0, 0.0, 0.58), (1.82, 4.32, 0.62), "Mat_GoalWhite", bevel=0.09)
    # Cabin greenhouse
    p.box((0, 0.18, 1.14), (1.56, 2.18, 0.54), "Mat_GoalWhite", bevel=0.10)
    # Tinted front windshield, rear window & side glazing
    p.box((0, -0.84, 1.12), (1.44, 0.28, 0.42), "Mat_GlazingTeal", rot=(32, 0, 0))
    p.box((0,  1.22, 1.12), (1.44, 0.28, 0.42), "Mat_GlazingTeal", rot=(-32, 0, 0))
    for sx in (-1, 1):
        p.box((sx * 0.79, 0.18, 1.12), (0.06, 1.72, 0.36), "Mat_GlazingTeal")
        # Front headlights & rear taillights
        p.box((sx * 0.64, -2.16, 0.66), (0.36, 0.08, 0.16), "Mat_EmissiveWarm")
        p.box((sx * 0.62,  2.16, 0.70), (0.42, 0.08, 0.16), "Mat_BrakeGlow")
    # 4 wheels with alloy rims
    for sx in (-1, 1):
        for wy in (-1.34, 1.32):
            p.cyl((sx * 0.88, wy, 0.34), 0.34, 0.34, 0.24, 14, "Mat_TireRubber", axis='X')
            p.cyl((sx * 0.99, wy, 0.34), 0.19, 0.19, 0.06, 10, "Mat_AlloyRim",   axis='X')
    return p


def main():
    reset_scene()
    mats = build_materials()
    col = bpy.data.collections.new("HyderabadProps")
    bpy.context.scene.collection.children.link(col)
    for b in (build_boost_arch(mats), build_roundabout_monument(mats), build_auto_rickshaw(mats), build_sedan(mats)):
        b.export(col)


if __name__ == "__main__":
    main()
