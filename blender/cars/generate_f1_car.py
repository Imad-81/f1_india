"""
Generates a realistic, WebGL-optimized 2024/2025 Ground-Effect Woxsen F1 Race Car
using headless Blender 5.1.0 with smooth curved multi-station lofts, bevels, airfoil
wings, tubular Halo, downwash sidepods, venturi floor, visible drilled brake discs &
calipers, and 32-segment lathe-revolved 18" Pirelli P-Zero Soft wheels.

Outputs:
  - /Users/imadmac/projects/f1_game/blender/cars/woxsen_f1_car.blend
  - /Users/imadmac/projects/f1_game/F1IndiaUnity/Assets/_Project/Art/Models/Cars/F1Car_Chassis.fbx
  - /Users/imadmac/projects/f1_game/F1IndiaUnity/Assets/_Project/Art/Models/Cars/F1Car_Wheel.fbx
  - /Users/imadmac/projects/f1_game/F1IndiaUnity/Assets/_Project/Art/Models/Cars/F1Car_DRSFlap.fbx

Exact attachment coordinates preserved for SetupF1Car.cs & F1CarController.cs:
  - Metric units, 1 Blender unit = 1m = 1 Unity unit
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
    "Mat_WoxsenCoral":  ("#D9323F", 0.16, 0.35, None),
    "Mat_GoalWhite":    ("#F2F0EA", 0.18, 0.15, None),
    "Mat_CarbonFiber":  ("#1B1E23", 0.34, 0.28, None),
    "Mat_TireRubber":   ("#181A1D", 0.88, 0.0, None),
    "Mat_TireSidewall": ("#1B1D20", 0.82, 0.0, None),
    "Mat_AlloyRim":     ("#C2C8CE", 0.22, 0.88, None),
    "Mat_SteelCharcoal":("#2D3238", 0.36, 0.78, None),
    "Mat_BrakeDisc":    ("#8A8D91", 0.32, 0.85, None),
    "Mat_GlazingTeal":  ("#2A5E72", 0.06, 0.85, None),
    "Mat_BrakeGlow":    ("#FF3818", 0.22, 0.0, "#FF3818"),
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


class CarMeshKit:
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

    def _box_uv(self, face, scale=1.6):
        n = face.normal
        ax, ay, az = abs(n.x), abs(n.y), abs(n.z)
        for loop in face.loops:
            co = loop.vert.co
            if az >= ax and az >= ay:
                loop[self.uv_layer].uv = (co.x * scale, co.y * scale)
            elif ax >= ay:
                loop[self.uv_layer].uv = (co.y * scale, co.z * scale)
            else:
                loop[self.uv_layer].uv = (co.x * scale, co.z * scale)

    def _assign(self, faces, mat_name, smooth=True, uv_scale=1.6):
        idx = self._midx(mat_name)
        for f in faces:
            f.material_index = idx
            f.smooth = smooth
            self._box_uv(f, uv_scale)

    def loft_rings(self, rings_pts, mat_name, closed_u=True, cap_start=True, cap_end=True, smooth=True, uv_scale=1.6):
        """Lofts a smooth surface through a sequence of equal-length 3D cross-section rings."""
        bm_rings = [[self.bm.verts.new(Vector(p)) for p in r] for r in rings_pts]
        n = len(bm_rings[0])
        faces = []
        for i in range(len(bm_rings) - 1):
            r0, r1 = bm_rings[i], bm_rings[i + 1]
            count = n if closed_u else (n - 1)
            for j in range(count):
                k = (j + 1) % n
                try:
                    faces.append(self.bm.faces.new((r0[j], r0[k], r1[k], r1[j])))
                except ValueError:
                    pass
        if closed_u and cap_start:
            try:
                faces.append(self.bm.faces.new(list(reversed(bm_rings[0]))))
            except ValueError:
                pass
        if closed_u and cap_end:
            try:
                faces.append(self.bm.faces.new(bm_rings[-1]))
            except ValueError:
                pass
        self._assign(faces, mat_name, smooth=smooth, uv_scale=uv_scale)
        return faces

    def rounded_rect_ring(self, cx, y, cz, hw, hh, segs=16, p=2.8, top_bulge=0.0, bot_flat=0.0):
        """Superellipse cross-section for sleek organic Formula 1 bodywork."""
        pts = []
        for s in range(segs):
            a = 2.0 * math.pi * s / segs
            ca, sa = math.cos(a), math.sin(a)
            sx = math.copysign(math.pow(abs(ca), 2.0 / p), ca)
            sz = math.copysign(math.pow(abs(sa), 2.0 / p), sa)
            if sz > 0 and top_bulge != 0.0:
                sz += top_bulge * (1.0 - sx * sx)
            if sz < 0 and bot_flat > 0.0:
                sz *= (1.0 - bot_flat)
            pts.append((cx + sx * hw, y, cz + sz * hh))
        return pts

    def box(self, center, size, mat_name, rot=(0.0, 0.0, 0.0), smooth=False, bevel=0.0):
        prev_faces = set(self.bm.faces)
        xf = (
            Matrix.Translation(Vector(center))
            @ Matrix.Rotation(math.radians(rot[2]), 4, 'Z')
            @ Matrix.Rotation(math.radians(rot[1]), 4, 'Y')
            @ Matrix.Rotation(math.radians(rot[0]), 4, 'X')
            @ Matrix.Diagonal((size[0], size[1], size[2], 1.0))
        )
        res = bmesh.ops.create_cube(self.bm, size=1.0, matrix=xf)
        vset = set(res["verts"])
        if bevel > 0.0:
            edges = [e for e in self.bm.edges if all(v in vset for v in e.verts)]
            bmesh.ops.bevel(self.bm, geom=edges, offset=bevel, segments=2, affect='EDGES', clamp_overlap=True)
        new_faces = [f for f in self.bm.faces if f.is_valid and f not in prev_faces]
        self._assign(new_faces, mat_name, smooth=smooth)

    def airfoil_wing(self, y_center, z_center, span, chord, thick, aoa_deg, sweep_back, dihedral, mat_name, segs_span=12, segs_prof=10):
        """Swept cambered airfoil wing spanning symmetrically along X."""
        rings = []
        aoa = math.radians(aoa_deg)
        for i in range(segs_span + 1):
            t = (i / segs_span) * 2.0 - 1.0  # -1..+1
            x = t * span * 0.5
            at = abs(t)
            y_off = sweep_back * (at * at)
            z_off = dihedral * (at * at)
            loc_chord = chord * (1.0 - 0.14 * at * at)
            ring = []
            for j in range(segs_prof):
                a = 2.0 * math.pi * j / segs_prof
                # Cambered teardrop airfoil profile
                u = 0.5 - 0.5 * math.cos(a)  # 0 leading -> 1 trailing
                camber = 0.045 * math.sin(u * math.pi)
                half_t = 0.5 * thick * (2.969 * math.sqrt(max(u, 0.0)) - 1.26 * u - 3.516 * u * u + 2.843 * u * u * u - 1.015 * u ** 4)
                side = 1.0 if math.sin(a) >= 0.0 else -1.0
                ly = (u - 0.35) * loc_chord
                lz = (camber * loc_chord) + side * half_t
                # Rotate by AoA around X axis
                ry = ly * math.cos(aoa) - lz * math.sin(aoa)
                rz = ly * math.sin(aoa) + lz * math.cos(aoa)
                ring.append((x, y_center + y_off + ry, z_center + z_off + rz))
            rings.append(ring)
        self.loft_rings(rings, mat_name, closed_u=True, cap_start=True, cap_end=True, smooth=True)

    def tube(self, points, radii, segs, mat_name, flatten=1.0):
        """Smooth swept circular/aero-flattened strut along 3D polyline."""
        rings = []
        prev_right = Vector((1, 0, 0))
        for i, (pt_raw, rad) in enumerate(zip(points, radii)):
            pt = Vector(pt_raw)
            if i == 0:
                tang = (Vector(points[1]) - pt).normalized()
            elif i == len(points) - 1:
                tang = (pt - Vector(points[i - 1])).normalized()
            else:
                tang = (Vector(points[i + 1]) - Vector(points[i - 1])).normalized()
            ref = prev_right - tang * prev_right.dot(tang)
            if ref.length < 1e-4:
                alt = Vector((0, 1, 0)) if abs(tang.x) > 0.8 else Vector((1, 0, 0))
                ref = alt - tang * alt.dot(tang)
            right = ref.normalized()
            up = tang.cross(right).normalized()
            prev_right = right
            ring = []
            for s in range(segs):
                a = 2.0 * math.pi * s / segs
                pos = pt + right * (math.cos(a) * rad) + up * (math.sin(a) * rad * flatten)
                ring.append(pos)
            rings.append(ring)
        self.loft_rings(rings, mat_name, closed_u=True, cap_start=True, cap_end=True, smooth=True)

    def strut(self, p0, p1, thick_w, thick_h, mat_name, segs=8):
        """Aero-flattened carbon suspension wishbone strut."""
        a, b = Vector(p0), Vector(p1)
        vec = b - a
        if vec.length < 1e-4:
            return
        self.tube([a, b], [thick_w, thick_w], segs, mat_name, flatten=thick_h / max(thick_w, 1e-4))

    def cyl_x(self, center, r1, r2, width, segs, mat_name, cap_uv_planar=False):
        cx, cy, cz = center
        xf = Matrix.Translation(Vector((cx, cy, cz))) @ Matrix.Rotation(math.radians(90.0), 4, 'Y')
        res = bmesh.ops.create_cone(
            self.bm, cap_ends=True, cap_tris=False, segments=segs,
            radius1=r1, radius2=r2, depth=width, matrix=xf
        )
        vset = set(res["verts"])
        faces = [f for f in self.bm.faces if all(v in vset for v in f.verts)]
        self._assign(faces, mat_name, smooth=True)
        if cap_uv_planar:
            max_r = max(r1, r2, 1e-4)
            for f in faces:
                if abs(f.normal.x) > 0.7:
                    for loop in f.loops:
                        co = loop.vert.co
                        u = 0.5 + (co.y - cy) / (2.0 * max_r)
                        v = 0.5 + (co.z - cz) / (2.0 * max_r)
                        loop[self.uv_layer].uv = (u, v)

    def cyl_hollow_x(self, center, r_out, r_in, width, segs, mat_name):
        """Open hollow rim barrel so cross-drilled brake disc & caliper are visible through spokes!"""
        cx, cy, cz = center
        x0, x1 = cx - width * 0.5, cx + width * 0.5
        o0, i0, o1, i1 = [], [], [], []
        for s in range(segs):
            a = 2.0 * math.pi * s / segs
            ca, sa = math.cos(a), math.sin(a)
            o0.append(self.bm.verts.new((x0, cy + r_out * ca, cz + r_out * sa)))
            i0.append(self.bm.verts.new((x0, cy + r_in * ca,  cz + r_in * sa)))
            o1.append(self.bm.verts.new((x1, cy + r_out * ca, cz + r_out * sa)))
            i1.append(self.bm.verts.new((x1, cy + r_in * ca,  cz + r_in * sa)))
        faces = []
        for s in range(segs):
            t = (s + 1) % segs
            faces.append(self.bm.faces.new((o0[s], o0[t], o1[t], o1[s])))
            faces.append(self.bm.faces.new((i1[s], i1[t], i0[t], i0[s])))
            faces.append(self.bm.faces.new((o0[s], i0[s], i0[t], o0[t])))
            faces.append(self.bm.faces.new((i1[s], o1[s], o1[t], i1[t])))
        self._assign(faces, mat_name, smooth=True)

    def icosphere(self, center, scale, subdivisions, mat_name):
        res = bmesh.ops.create_icosphere(self.bm, subdivisions=subdivisions, radius=1.0)
        sx, sy, sz = scale
        cx, cy, cz = center
        for v in res["verts"]:
            v.co = Vector((cx + v.co.x * sx, cy + v.co.y * sy, cz + v.co.z * sz))
        vset = set(res["verts"])
        self._assign([f for f in self.bm.faces if all(v in vset for v in f.verts)], mat_name, smooth=True)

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
        tris = sum(max(0, len(p.vertices) - 2) for p in mesh.polygons)
        print(f"[EXPORTED] {self.name}.fbx | {tris} tris | {len(mesh.vertices)} verts | {os.path.getsize(path)/1024:.1f} KB")
        return obj


def build_chassis(mats):
    k = CarMeshKit("F1Car_Chassis", mats)

    # 1. Sculpted Monocoque, Bullet Nose & Tapered Engine Cover (14 organic lofted stations)
    # (y, half_width, half_height, center_z, superellipse_p, top_bulge, bot_flat)
    body_stations = [
        (-2.76, 0.085, 0.048, 0.21, 2.0, 0.0,  0.15),  # Rounded nose tip
        (-2.55, 0.135, 0.082, 0.25, 2.2, 0.06, 0.22),
        (-2.22, 0.195, 0.125, 0.31, 2.5, 0.08, 0.28),
        (-1.85, 0.245, 0.165, 0.37, 2.8, 0.10, 0.30),  # Front axle bulkhead
        (-1.35, 0.305, 0.210, 0.42, 3.0, 0.12, 0.30),
        (-0.82, 0.355, 0.245, 0.44, 3.2, 0.10, 0.32),  # Cockpit front rim
        (-0.20, 0.385, 0.255, 0.44, 3.2, 0.04, 0.34),  # Cockpit mid
        ( 0.30, 0.380, 0.275, 0.46, 3.0, 0.18, 0.32),  # Behind headrest
        ( 0.72, 0.335, 0.285, 0.48, 2.6, 0.36, 0.30),  # Engine cover crest
        ( 1.25, 0.245, 0.240, 0.45, 2.4, 0.28, 0.28),  # Coke-bottle taper
        ( 1.72, 0.145, 0.165, 0.39, 2.2, 0.18, 0.24),
        ( 2.05, 0.095, 0.115, 0.33, 2.1, 0.05, 0.20),  # Gearbox tail
    ]
    body_rings = [k.rounded_rect_ring(0.0, y, cz, hw, hh, segs=18, p=p, top_bulge=tb, bot_flat=bf)
                  for (y, hw, hh, cz, p, tb, bf) in body_stations]
    k.loft_rings(body_rings, "Mat_WoxsenCoral", smooth=True)

    # Crisp white center racing livery stripe conforming along nose top
    stripe_rings = [
        k.rounded_rect_ring(0.0, y, cz + hh * (1.0 + tb * 0.92), hw * 0.32, 0.012, segs=8, p=2.2)
        for (y, hw, hh, cz, p, tb, bf) in body_stations[1:6]
    ]
    k.loft_rings(stripe_rings, "Mat_GoalWhite", smooth=True)

    # 2. Teardrop Roll-Hoop Airbox + Dorsal Shark Fin + FIA T-Cam
    airbox_stations = [
        (0.16, 0.145, 0.155, 0.85, 2.2, 0.15, 0.0),
        (0.32, 0.160, 0.168, 0.88, 2.2, 0.12, 0.0),
        (0.58, 0.132, 0.150, 0.83, 2.2, 0.08, 0.0),
        (0.95, 0.075, 0.115, 0.74, 2.0, 0.04, 0.0),
        (1.38, 0.032, 0.070, 0.61, 2.0, 0.0,  0.0),
    ]
    k.loft_rings([k.rounded_rect_ring(0.0, y, cz, hw, hh, segs=14, p=p, top_bulge=tb) for (y, hw, hh, cz, p, tb, bf) in airbox_stations],
                 "Mat_GoalWhite", smooth=True)
    # Dark intake recess inside airbox
    k.rounded_rect_ring(0, 0, 0, 0.1, 0.1)  # no-op
    k.box((0.0, 0.155, 0.86), (0.20, 0.05, 0.19), "Mat_CarbonFiber", smooth=True, bevel=0.018)
    # Shark fin connecting engine cover to rear wing zone
    k.box((0.0, 1.18, 0.78), (0.028, 1.18, 0.28), "Mat_GoalWhite", smooth=False, bevel=0.006)
    k.box((0.0, 1.66, 0.85), (0.028, 0.28, 0.16), "Mat_WoxsenCoral", smooth=False, bevel=0.005)
    # FIA T-Cam camera pod
    k.box((0.0, 0.28, 1.07), (0.055, 0.09, 0.10), "Mat_CarbonFiber", smooth=True, bevel=0.01)
    k.box((0.0, 0.28, 1.125), (0.36, 0.08, 0.042), "Mat_SteelCharcoal", smooth=True, bevel=0.012)
    k.box((0.18, 0.28, 1.125), (0.05, 0.085, 0.045), "Mat_WoxsenCoral", smooth=True, bevel=0.008)

    # 3. Sculpted Downwash Sidepods with Undercut, Radiator Intakes & Coke-Bottle Taper
    for sx in (-1, 1):
        sp_stations = [
            # (cx, y, hw, hh, cz, p)
            (sx * 0.56, -0.78, 0.24, 0.145, 0.43, 2.8),  # Overhanging inlet lip
            (sx * 0.62, -0.45, 0.27, 0.175, 0.40, 2.6),  # Widest shoulder
            (sx * 0.61,  0.02, 0.26, 0.168, 0.37, 2.5),  # Smooth downwash slope
            (sx * 0.54,  0.52, 0.21, 0.140, 0.32, 2.4),
            (sx * 0.41,  1.05, 0.145, 0.110, 0.27, 2.2), # Coke-bottle tuck
            (sx * 0.27,  1.52, 0.085, 0.085, 0.24, 2.0),
        ]
        k.loft_rings([k.rounded_rect_ring(cx, y, cz, hw, hh, segs=14, p=p, top_bulge=0.08, bot_flat=0.22)
                      for (cx, y, hw, hh, cz, p) in sp_stations], "Mat_WoxsenCoral", smooth=True)
        # White sponsor flank streak conforming to sidepod
        k.box((sx * 0.855, -0.10, 0.40), (0.022, 1.05, 0.075), "Mat_GoalWhite", rot=(0, 0, sx * -4), smooth=True, bevel=0.006)
        # Dark recessed carbon radiator intake mouth clearly proud of red front face
        k.box((sx * 0.56, -0.825, 0.432), (0.40, 0.09, 0.205), "Mat_CarbonFiber", smooth=True, bevel=0.015)
        k.box((sx * 0.56, -0.865, 0.430), (0.34, 0.03, 0.155), "Mat_TireRubber", smooth=False)
        # Upper cooling louver gills
        for gi in range(4):
            k.box((sx * 0.58, -0.22 + gi * 0.18, 0.548 - gi * 0.018), (0.16, 0.055, 0.016), "Mat_CarbonFiber", rot=(12, 0, 0))
        # Aero wing mirror + twin stalks
        k.box((sx * 0.60, -0.62, 0.64), (0.17, 0.10, 0.06), "Mat_GoalWhite", smooth=True, bevel=0.016)
        k.strut((sx * 0.36, -0.62, 0.56), (sx * 0.53, -0.62, 0.63), 0.016, 0.028, "Mat_CarbonFiber")

    # 4. Ground-Effect Venturi Floor, Edge Wings, Strakes & Multi-Tunnel Rear Diffuser
    k.box((0.0, 0.08, 0.105), (1.46, 3.22, 0.042), "Mat_CarbonFiber", smooth=False, bevel=0.008)
    k.box((0.0, 1.62, 0.135), (1.22, 0.92, 0.048), "Mat_CarbonFiber", smooth=False, bevel=0.008)
    for sx in (-1, 1):
        # Curled floor edge blades
        k.box((sx * 0.74, 0.16, 0.115), (0.04, 2.38, 0.055), "Mat_CarbonFiber", rot=(0, sx * -14, 0), smooth=True, bevel=0.006)
        # Front venturi floor inlet fences / strakes
        for fx in (0.42, 0.56, 0.68):
            k.box((sx * fx, -0.98, 0.175), (0.018, 0.38, 0.135), "Mat_CarbonFiber", rot=(0, 0, sx * 8))
    # Rear diffuser strakes & kicked-up tunnel roof
    for dx in (-0.44, -0.22, 0.0, 0.22, 0.44):
        k.box((dx, 2.04, 0.19), (0.024, 0.56, 0.17), "Mat_CarbonFiber", rot=(-14, 0, 0))

    # 5. Swept 4-Element Cambered Front Wing + Swan-Neck Pylons + Curved Endplates
    k.airfoil_wing(-2.60, 0.135, 1.94, 0.34, 0.040, aoa_deg=4.0,  sweep_back=0.14, dihedral=0.015, mat_name="Mat_CarbonFiber")
    k.airfoil_wing(-2.46, 0.192, 1.88, 0.20, 0.028, aoa_deg=11.0, sweep_back=0.16, dihedral=0.022, mat_name="Mat_WoxsenCoral")
    k.airfoil_wing(-2.36, 0.244, 1.80, 0.15, 0.024, aoa_deg=16.0, sweep_back=0.18, dihedral=0.028, mat_name="Mat_GoalWhite")
    k.airfoil_wing(-2.27, 0.286, 1.72, 0.11, 0.020, aoa_deg=20.0, sweep_back=0.19, dihedral=0.032, mat_name="Mat_WoxsenCoral")
    for sx in (-1, 1):
        # Sleek carbon swept-up endplates with crisp flush coral accent + outer diveplane
        k.box((sx * 0.96, -2.44, 0.245), (0.026, 0.56, 0.25), "Mat_CarbonFiber", rot=(-5, sx * -8, 0), smooth=True, bevel=0.007)
        k.box((sx * 0.976, -2.45, 0.285), (0.012, 0.42, 0.055), "Mat_WoxsenCoral", rot=(-5, sx * -8, 0))
        k.box((sx * 1.00, -2.43, 0.205), (0.055, 0.22, 0.016), "Mat_CarbonFiber", rot=(-10, 0, 0))
        # Pylons attaching front wing cleanly to nose underside
        k.box((sx * 0.105, -2.44, 0.21), (0.024, 0.26, 0.16), "Mat_CarbonFiber", smooth=True, bevel=0.005)
        # Nose tip camera pods
        k.box((sx * 0.20, -2.06, 0.35), (0.12, 0.19, 0.045), "Mat_CarbonFiber", smooth=True, bevel=0.01)

    # 6. Recessed Cockpit, Steering Wheel, HANS Collar & Realistic Driver Helmet
    k.box((0.0, -0.18, 0.61), (0.48, 0.72, 0.16), "Mat_CarbonFiber", smooth=True, bevel=0.02)
    # Carbon butterfly steering wheel
    k.box((0.0, -0.44, 0.65), (0.26, 0.035, 0.13), "Mat_CarbonFiber", rot=(-18, 0, 0), smooth=True, bevel=0.008)
    # Sculpted HANS collar & driver shoulders
    k.box((0.0, 0.06, 0.65), (0.34, 0.22, 0.11), "Mat_CarbonFiber", smooth=True, bevel=0.028)
    # Smooth high-segment driver helmet + curved metallic visor
    k.icosphere((0.0, 0.04, 0.775), (0.155, 0.188, 0.160), 2, "Mat_GoalWhite")
    k.icosphere((0.0, -0.055, 0.785), (0.140, 0.112, 0.058), 2, "Mat_GlazingTeal")
    # Helmet subtle coral stripe
    k.box((0.0, 0.06, 0.925), (0.06, 0.22, 0.022), "Mat_WoxsenCoral", smooth=True, bevel=0.005)

    # 7. Smooth Tubular Titanium/Carbon HALO Safety Hoop
    halo_pts = [
        (-0.31,  0.24, 0.79),
        (-0.32,  0.04, 0.85),
        (-0.27, -0.22, 0.875),
        (-0.14, -0.42, 0.885),
        ( 0.00, -0.48, 0.888),
        ( 0.14, -0.42, 0.885),
        ( 0.27, -0.22, 0.875),
        ( 0.32,  0.04, 0.85),
        ( 0.31,  0.24, 0.79),
    ]
    k.tube(halo_pts, [0.029] * len(halo_pts), 10, "Mat_CarbonFiber", flatten=0.88)
    # Central forward Halo pillar
    k.tube([(0.0, -0.74, 0.65), (0.0, -0.60, 0.77), (0.0, -0.48, 0.888)], [0.024, 0.026, 0.030], 10, "Mat_CarbonFiber", flatten=1.25)

    # 8. Aero Double-Wishbone Suspension, Brake Ducts, Visible Drilled Discs & Coral Calipers
    for sx in (-1, 1):
        # Front wheel hub center: (+/-0.88, -1.78, 0.36)
        fx, fy, fz = sx * 0.88, -1.78, 0.36
        k.strut((sx * 0.22, -1.98, 0.45), (sx * 0.78, fy, 0.44), 0.028, 0.014, "Mat_CarbonFiber")
        k.strut((sx * 0.24, -1.56, 0.45), (sx * 0.78, fy, 0.44), 0.028, 0.014, "Mat_CarbonFiber")
        k.strut((sx * 0.20, -1.90, 0.24), (sx * 0.78, fy, 0.28), 0.028, 0.014, "Mat_CarbonFiber")
        k.strut((sx * 0.22, -1.50, 0.24), (sx * 0.78, fy, 0.28), 0.028, 0.014, "Mat_CarbonFiber")
        k.strut((sx * 0.24, -1.74, 0.49), (sx * 0.78, fy, 0.30), 0.016, 0.016, "Mat_CarbonFiber")  # pushrod
        # Brake duct scoop + visible brake rotor + coral caliper (stationary inside rotating wheel!)
        k.box((sx * 0.71, fy - 0.03, fz), (0.075, 0.24, 0.24), "Mat_CarbonFiber", smooth=True, bevel=0.018)
        k.cyl_x((sx * 0.81, fy, fz), 0.205, 0.205, 0.036, 20, "Mat_BrakeDisc", cap_uv_planar=True)
        k.box((sx * 0.81, fy - 0.165, fz + 0.04), (0.068, 0.095, 0.16), "Mat_WoxsenCoral", rot=(16, 0, 0), smooth=True, bevel=0.012)

        # Rear wheel hub center: (+/-0.92, +1.55, 0.38)
        rx, ry, rz = sx * 0.92, 1.55, 0.38
        k.strut((sx * 0.22, 1.30, 0.45), (sx * 0.78, ry, 0.46), 0.030, 0.015, "Mat_CarbonFiber")
        k.strut((sx * 0.18, 1.78, 0.43), (sx * 0.78, ry, 0.46), 0.030, 0.015, "Mat_CarbonFiber")
        k.strut((sx * 0.20, 1.34, 0.24), (sx * 0.78, ry, 0.28), 0.030, 0.015, "Mat_CarbonFiber")
        k.strut((sx * 0.16, 1.80, 0.25), (sx * 0.78, ry, 0.28), 0.030, 0.015, "Mat_CarbonFiber")
        k.strut((sx * 0.22, 1.50, 0.26), (sx * 0.78, ry, 0.47), 0.018, 0.018, "Mat_CarbonFiber")  # pullrod
        k.box((sx * 0.72, ry - 0.02, rz), (0.08, 0.24, 0.24), "Mat_CarbonFiber", smooth=True, bevel=0.018)
        k.cyl_x((sx * 0.82, ry, rz), 0.20, 0.20, 0.036, 20, "Mat_BrakeDisc", cap_uv_planar=True)
        k.box((sx * 0.82, ry + 0.155, rz + 0.05), (0.068, 0.095, 0.16), "Mat_WoxsenCoral", rot=(-18, 0, 0), smooth=True, bevel=0.012)

    # 9. Rear Crash Structure, LED Rain Light, Exhaust & Beam Wing
    k.box((0.0, 2.22, 0.29), (0.16, 0.56, 0.16), "Mat_CarbonFiber", smooth=True, bevel=0.022)
    k.box((0.0, 2.51, 0.29), (0.075, 0.035, 0.13), "Mat_BrakeGlow", smooth=True, bevel=0.008)
    k.cyl_x((0.0, 2.18, 0.42), 0.052, 0.048, 0.18, 12, "Mat_AlloyRim")
    # Lower twin-element Beam Wing
    k.airfoil_wing(2.26, 0.42, 0.96, 0.22, 0.028, aoa_deg=14.0, sweep_back=0.0, dihedral=0.0, mat_name="Mat_CarbonFiber", segs_span=8, segs_prof=8)

    # 10. Curved Rear Wing Mainplane, Swan-Neck Pylon & Rounded Endplates
    # (DRS upper flap is separate FBX pivoted at (0, 2.38, 0.96))
    k.airfoil_wing(2.28, 0.77, 1.06, 0.28, 0.036, aoa_deg=10.0, sweep_back=0.02, dihedral=0.025, mat_name="Mat_CarbonFiber", segs_span=10, segs_prof=10)
    # Swan-neck central pylon
    k.box((0.0, 2.22, 0.62), (0.038, 0.30, 0.44), "Mat_CarbonFiber", smooth=True, bevel=0.008)
    for sx in (-1, 1):
        # Sculpted rounded rear wing endplates
        k.box((sx * 0.54, 2.28, 0.76), (0.028, 0.56, 0.52), "Mat_CarbonFiber", smooth=True, bevel=0.012)
        k.box((sx * 0.558, 2.28, 0.82), (0.014, 0.42, 0.12), "Mat_WoxsenCoral", smooth=True, bevel=0.004)
        k.box((sx * 0.558, 2.28, 0.66), (0.014, 0.40, 0.055), "Mat_GoalWhite", smooth=True, bevel=0.003)

    return k


def build_wheel(mats):
    k = CarMeshKit("F1Car_Wheel", mats)
    # Realistic 32-segment lathe-revolved 18" F1 slick tire (R = 0.36m, width = 0.36m)
    segs = 32
    # Profile (x, radius, mat_name) going from inner bead -> tread -> outer bead
    prof = [
        (-0.145, 0.232, "Mat_TireSidewall"),
        (-0.172, 0.268, "Mat_TireSidewall"),
        (-0.184, 0.308, "Mat_TireSidewall"),  # subtle sidewall bulge
        (-0.178, 0.340, "Mat_TireSidewall"),
        (-0.158, 0.357, "Mat_TireRubber"),    # rounded shoulder
        (-0.080, 0.362, "Mat_TireRubber"),
        ( 0.000, 0.363, "Mat_TireRubber"),
        ( 0.080, 0.362, "Mat_TireRubber"),
        ( 0.158, 0.357, "Mat_TireRubber"),
        ( 0.178, 0.340, "Mat_TireSidewall"),
        ( 0.184, 0.308, "Mat_TireSidewall"),
        ( 0.172, 0.268, "Mat_TireSidewall"),
        ( 0.145, 0.232, "Mat_TireSidewall"),
    ]
    rings = []
    for x, r, _ in prof:
        ring = []
        for s in range(segs):
            a = 2.0 * math.pi * s / segs
            ring.append(k.bm.verts.new(Vector((x, math.cos(a) * r, math.sin(a) * r))))
        rings.append(ring)

    # Create quads per strip with planar sidewall UVs for Pirelli P-Zero graphics!
    for i in range(len(prof) - 1):
        mat_name = prof[i][2] if prof[i][2] == prof[i + 1][2] else "Mat_TireRubber"
        midx = k._midx(mat_name)
        r0, r1 = rings[i], rings[i + 1]
        is_sidewall = (mat_name == "Mat_TireSidewall")
        for s in range(segs):
            t = (s + 1) % segs
            f = k.bm.faces.new((r0[s], r0[t], r1[t], r1[s]))
            f.material_index = midx
            f.smooth = True
            for loop in f.loops:
                co = loop.vert.co
                if is_sidewall:
                    # Map full sidewall diameter [-0.36, +0.36] onto [0, 1] x [0, 1]
                    u = 0.5 + (co.y / 0.72) * (1.0 if co.x >= 0 else -1.0)
                    v = 0.5 + (co.z / 0.72)
                    loop[k.uv_layer].uv = (u, v)
                else:
                    ang = math.atan2(co.z, co.y) / (2.0 * math.pi) + 0.5
                    loop[k.uv_layer].uv = (ang * 3.0, (co.x + 0.18) * 3.0)

    # Deep-dish HOLLOW forged 18" Alloy Rim Barrel so drilled brake disc & caliper shine through spokes!
    k.cyl_hollow_x((0.0, 0.0, 0.0), 0.236, 0.218, 0.285, 24, "Mat_SteelCharcoal")
    # Dark inner recessed brake hub backing
    k.cyl_x((0.0, 0.0, 0.0), 0.195, 0.195, 0.08, 20, "Mat_TireRubber")
    for sx in (-1, 1):
        # Outer rim lip ring (hollow)
        k.cyl_hollow_x((sx * 0.145, 0.0, 0.0), 0.239, 0.220, 0.024, 24, "Mat_AlloyRim")
        # Recessed hub core + anodized coral center-lock wheel nut
        k.cyl_x((sx * 0.148, 0.0, 0.0), 0.064, 0.052, 0.036, 12, "Mat_AlloyRim")
        k.cyl_x((sx * 0.168, 0.0, 0.0), 0.038, 0.032, 0.026, 6, "Mat_WoxsenCoral")
        # 5 Y-split forged spokes (10 sleek arms clearly proud in front of brake disc!)
        for sp in range(5):
            base_a = sp * (360.0 / 5.0)
            for fork in (-15.0, 15.0):
                ang = math.radians(base_a + fork * 0.65)
                p0 = (sx * 0.150, math.cos(math.radians(base_a)) * 0.052, math.sin(math.radians(base_a)) * 0.052)
                p1 = (sx * 0.142, math.cos(ang) * 0.224, math.sin(ang) * 0.224)
                k.strut(p0, p1, 0.015, 0.021, "Mat_AlloyRim", segs=6)

    return k


def build_drs_flap(mats):
    k = CarMeshKit("F1Car_DRSFlap", mats)
    # Cambered upper DRS flap pivoted cleanly at hinge (0, 0, 0), extending forward (-Y)
    k.airfoil_wing(-0.10, 0.028, 1.04, 0.21, 0.026, aoa_deg=17.0, sweep_back=0.01, dihedral=0.015, mat_name="Mat_WoxsenCoral", segs_span=10, segs_prof=10)
    k.box((0.0, -0.175, 0.058), (1.03, 0.048, 0.016), "Mat_GoalWhite", rot=(-17, 0, 0), smooth=True, bevel=0.004)
    return k


def main():
    reset_scene()
    mats = build_materials()
    col = bpy.data.collections.new("Woxsen_F1_Car")
    bpy.context.scene.collection.children.link(col)

    chassis = build_chassis(mats).export(col)
    wheel = build_wheel(mats).export(col)
    drs = build_drs_flap(mats).export(col)

    # Arrange neat preview inside .blend AFTER exporting centered FBXs
    wheel.location = (0.88, -1.78, 0.36)
    drs.location = (0.0, 2.38, 0.96)
    bpy.ops.wm.save_as_mainfile(filepath=BLEND_OUT)
    print(f"[SAVED] {BLEND_OUT}")


if __name__ == "__main__":
    main()
