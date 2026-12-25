"""
Generates realistic, WebGL-optimized trees and bushes using headless Blender 5.1.0.

Outputs into /Users/imadmac/projects/f1_game/F1IndiaUnity/Assets/_Project/Art/Models/Campus/:
  Full hero foliage (roadside / campus avenue / median):
    - Woxsen_Tree_Neem.fbx        (~420-520 tris)
    - Woxsen_Tree_Banyan.fbx      (~520-620 tris)
    - Woxsen_Tree_Cypress.fbx     (~320-420 tris)
    - Woxsen_Tree_Palm.fbx        (~360-440 tris)
    - Woxsen_BushHedge.fbx        (~160-240 tris)
    - Woxsen_FloweringBush.fbx    (~160-220 tris)

  Lightweight LOD foliage (for baked Forest_Chunks):
    - Woxsen_Tree_Neem_LOD.fbx    (~180-240 tris)
    - Woxsen_Tree_Banyan_LOD.fbx  (~210-270 tris)
    - Woxsen_Tree_Cypress_LOD.fbx (~140-190 tris)
    - Woxsen_Tree_Palm_LOD.fbx    (~160-220 tris)

Conventions:
  - Metric 1m = 1 Unity unit
  - Authored UVs on every vertex (trunk cylindrical UVs, leaf cards full 0..1)
  - Smooth-shaded trunks + outward-biased spherical normals on foliage clusters
  - Exported with axis_forward='-Z', axis_up='Y'
"""

import math
import os
import random
import bpy
import bmesh
from mathutils import Matrix, Vector

OUT_DIR = "/Users/imadmac/projects/f1_game/F1IndiaUnity/Assets/_Project/Art/Models/Campus"
BLEND_OUT = "/Users/imadmac/projects/f1_game/blender/campus/woxsen_realistic_foliage.blend"
os.makedirs(OUT_DIR, exist_ok=True)
os.makedirs(os.path.dirname(BLEND_OUT), exist_ok=True)

MAT_DEFS = {
    "Mat_BarkBrown":          ("#5B432F", 0.90, 0.0),
    "Mat_PalmBark":           ("#6D5944", 0.88, 0.0),
    "Mat_Leaf_Broadleaf":     ("#4E7F34", 0.72, 0.0),
    "Mat_Leaf_Cypress":       ("#2F5A2E", 0.74, 0.0),
    "Mat_Leaf_Palm":          ("#4B7C2C", 0.68, 0.0),
    "Mat_Leaf_Bougainvillea": ("#C83A70", 0.68, 0.0),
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
    for name, (hx, rough, metal) in MAT_DEFS.items():
        mat = bpy.data.materials.new(name=name)
        mat.use_nodes = True
        bsdf = mat.node_tree.nodes.get("Principled BSDF")
        if bsdf:
            bsdf.inputs["Base Color"].default_value = hex_to_rgba(hx)
            bsdf.inputs["Roughness"].default_value = rough
            bsdf.inputs["Metallic"].default_value = metal
        mats[name] = mat
    return mats


class FoliageBuilder:
    def __init__(self, name, mats):
        self.name = name
        self.mats = mats
        self.bm = bmesh.new()
        self.uv_layer = self.bm.loops.layers.uv.new("UVMap")
        self.mat_list = []
        self.mat_idx = {}
        self.normal_targets = {}  # vertex -> custom normal Vector

    def _midx(self, name):
        if name not in self.mat_idx:
            self.mat_idx[name] = len(self.mat_list)
            self.mat_list.append(self.mats[name])
        return self.mat_idx[name]

    def _assign_uv(self, face, uvs, mat_name):
        face.material_index = self._midx(mat_name)
        face.smooth = True
        for loop, uv in zip(face.loops, uvs):
            loop[self.uv_layer].uv = uv

    def tube(self, points, radii, segs, mat_name, v_tile=2.2, cap_end=False):
        """Sweeps a smooth curved tube along 3D points with cylindrical UVs."""
        rings = []
        cum_len = 0.0
        prev_pt = Vector(points[0])
        prev_right = Vector((1, 0, 0))
        for i, (pt_raw, rad) in enumerate(zip(points, radii)):
            pt = Vector(pt_raw)
            if i > 0:
                cum_len += (pt - prev_pt).length
            if i == 0:
                tang = (Vector(points[1]) - pt).normalized()
            elif i == len(points) - 1:
                tang = (pt - Vector(points[i - 1])).normalized()
            else:
                tang = (Vector(points[i + 1]) - Vector(points[i - 1])).normalized()
            if tang.length < 1e-5:
                tang = Vector((0, 0, 1))
            # Parallel-transport frame to avoid twisting
            ref = prev_right - tang * prev_right.dot(tang)
            if ref.length < 1e-4:
                alt = Vector((0, 1, 0)) if abs(tang.x) > 0.8 else Vector((1, 0, 0))
                ref = alt - tang * alt.dot(tang)
            right = ref.normalized()
            fwd = tang.cross(right).normalized()
            prev_right = right
            prev_pt = pt

            ring = []
            for s in range(segs + 1):
                u = s / segs
                a = u * math.pi * 2.0
                # Duplicate seam vertex at s==segs for crisp cylindrical UV wrapping
                if s == segs:
                    v = ring[0][0]
                else:
                    pos = pt + (right * math.cos(a) + fwd * math.sin(a)) * rad
                    v = self.bm.verts.new(pos)
                ring.append((v, u, cum_len / v_tile))
            rings.append(ring)

        for i in range(len(rings) - 1):
            r0 = rings[i]
            r1 = rings[i + 1]
            for s in range(segs):
                v00, u00, w00 = r0[s]
                v01, u01, w01 = r0[s + 1]
                v11, u11, w11 = r1[s + 1]
                v10, u10, w10 = r1[s]
                try:
                    f = self.bm.faces.new((v00, v01, v11, v10))
                    self._assign_uv(f, [(u00, w00), (u01, w01), (u11, w11), (u10, w10)], mat_name)
                except ValueError:
                    pass

        if cap_end and len(rings) > 0:
            last_pts = [p[0] for p in rings[-1][:-1]]
            try:
                f = self.bm.faces.new(last_pts)
                self._assign_uv(f, [(0.5, 0.5)] * len(last_pts), mat_name)
            except ValueError:
                pass

    def leaf_card(self, origin, direction, up_hint, width, length, arch, fold, mat_name, canopy_center,
                  spherical_bias=0.72, segs_w=2, segs_l=2):
        """Adds an arched, V-folded leaf-cluster card with outward-biased spherical normals."""
        orig = Vector(origin)
        fwd = Vector(direction).normalized()
        side = fwd.cross(Vector(up_hint))
        if side.length < 1e-4:
            side = fwd.cross(Vector((1, 0, 0)))
        side.normalize()
        up = side.cross(fwd).normalized()

        grid = []
        for il in range(segs_l + 1):
            vl = il / segs_l
            row = []
            for iw in range(segs_w + 1):
                ul = iw / segs_w
                # Center across width in [-0.5, 0.5]
                wx = (ul - 0.5) * width
                ly = vl * length
                # Gentle arch downward along length + slight V-fold across width
                droop = -arch * (vl * vl) * length
                crease = fold * abs(ul - 0.5) * width
                pos = orig + fwd * ly + side * wx + up * (droop + crease)
                v = self.bm.verts.new(pos)
                # Compute outward-biased spherical normal for lush volumetric shading
                out_dir = pos - canopy_center
                if out_dir.length < 1e-4:
                    out_dir = Vector((0, 0, 1))
                out_dir.normalize()
                blended = (out_dir * spherical_bias + Vector((0, 0, 1)) * (1.0 - spherical_bias)).normalized()
                self.normal_targets[v] = blended
                row.append((v, ul, vl))
            grid.append(row)

        for il in range(segs_l):
            for iw in range(segs_w):
                v00, u00, w00 = grid[il][iw]
                v01, u01, w01 = grid[il][iw + 1]
                v11, u11, w11 = grid[il + 1][iw + 1]
                v10, u10, w10 = grid[il + 1][iw]
                try:
                    f = self.bm.faces.new((v00, v01, v11, v10))
                    self._assign_uv(f, [(u00, w00), (u01, w01), (u11, w11), (u10, w10)], mat_name)
                except ValueError:
                    pass

    def palm_frond(self, origin, yaw_rad, pitch_rad, length, width, droop, mat_name, segs_l=4):
        """Adds a gracefully arching V-folded pinnate palm frond mapped 0..1 along length."""
        orig = Vector(origin)
        horiz = Vector((math.cos(yaw_rad), math.sin(yaw_rad), 0.0))
        side = Vector((-math.sin(yaw_rad), math.cos(yaw_rad), 0.0))
        rows = []
        for il in range(segs_l + 1):
            t = il / segs_l
            # Initial upward launch bending gracefully downward under gravity
            reach = length * (t - 0.14 * t * t * t)
            height = length * (math.sin(pitch_rad) * t - droop * t * t)
            # Subtle tapering width near tip
            w_scale = 0.85 + 0.25 * math.sin(t * math.pi)
            hw = width * 0.5 * w_scale
            v_drop = -0.14 * hw  # realistic inverted-V leaflet droop
            center = orig + horiz * reach + Vector((0, 0, height))
            vl = self.bm.verts.new(center - side * hw + Vector((0, 0, v_drop)))
            vm = self.bm.verts.new(center)
            vr = self.bm.verts.new(center + side * hw + Vector((0, 0, v_drop)))
            # Soft sky-facing normals for sunlit palm sheen
            self.normal_targets[vl] = (Vector((0, 0, 1)) - side * 0.35).normalized()
            self.normal_targets[vm] = Vector((0, 0, 1))
            self.normal_targets[vr] = (Vector((0, 0, 1)) + side * 0.35).normalized()
            rows.append(((vl, 0.0, t), (vm, 0.5, t), (vr, 1.0, t)))

        for il in range(segs_l):
            l0, m0, r0 = rows[il]
            l1, m1, r1 = rows[il + 1]
            for quad in ((l0, m0, m1, l1), (m0, r0, r1, m1)):
                f = self.bm.faces.new([q[0] for q in quad])
                self._assign_uv(f, [(q[1], q[2]) for q in quad], mat_name)

    def icosphere_simple(self, center, radius, mat_name):
        res = bmesh.ops.create_icosphere(self.bm, subdivisions=1, radius=radius)
        cx, cy, cz = center
        for v in res["verts"]:
            v.co += Vector((cx, cy, cz))
        vset = set(res["verts"])
        for f in self.bm.faces:
            if all(v in vset for v in f.verts):
                self._assign_uv(f, [(0.5, 0.5)] * len(f.verts), mat_name)

    def export(self, col):
        mesh = bpy.data.meshes.new(self.name)
        # Preserve index mapping for custom normals before to_mesh
        self.bm.verts.ensure_lookup_table()
        self.bm.verts.index_update()
        target_by_idx = {}
        for v, n in self.normal_targets.items():
            target_by_idx[v.index] = n

        self.bm.to_mesh(mesh)
        self.bm.free()

        for m in self.mat_list:
            mesh.materials.append(m)
        for p in mesh.polygons:
            p.use_smooth = True

        # Apply outward-biased spherical normals to leaf vertices while keeping trunk smooth
        if target_by_idx:
            mesh.normals_split_custom_set_from_vertices([
                target_by_idx[i] if i in target_by_idx else mesh.vertices[i].normal
                for i in range(len(mesh.vertices))
            ])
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
        print(f"[EXPORTED] {self.name}.fbx | {tris} tris | {len(mesh.vertices)} verts | {os.path.getsize(path)/1024:.1f} KB")
        return obj


def scatter_canopy_cards(b, center, rx, ry, rz, count, card_w, card_l, mat_name, seed,
                         segs_w=2, segs_l=2, arch=0.22, fold=0.14, sph_bias=0.72, inner_bias=0.35):
    rng = random.Random(seed)
    c = Vector(center)
    golden = math.pi * (3.0 - math.sqrt(5.0))
    for i in range(count):
        t = (i + 0.5) / count
        z_norm = 1.0 - 2.0 * t
        # Bias cards toward upper hemisphere so crowns feel airy underneath
        z_norm = z_norm * 0.85 + 0.15
        z_norm = max(-0.85, min(0.98, z_norm))
        r_xy = math.sqrt(max(0.0, 1.0 - z_norm * z_norm))
        theta = golden * i + rng.uniform(-0.32, 0.32)
        radial = rng.uniform(inner_bias, 1.0)
        dir_vec = Vector((math.cos(theta) * r_xy, math.sin(theta) * r_xy, z_norm)).normalized()
        origin = c + Vector((
            dir_vec.x * rx * radial * 0.62,
            dir_vec.y * ry * radial * 0.62,
            dir_vec.z * rz * radial * 0.62,
        ))
        # Rotate card tangent/outward with natural pitch variation
        card_dir = (dir_vec + Vector((rng.uniform(-0.35, 0.35), rng.uniform(-0.35, 0.35), rng.uniform(-0.22, 0.30)))).normalized()
        cw = card_w * rng.uniform(0.84, 1.18)
        cl = card_l * rng.uniform(0.84, 1.18)
        b.leaf_card(origin, card_dir, Vector((0, 0, 1)), cw, cl, arch, fold, mat_name, c,
                    spherical_bias=sph_bias, segs_w=segs_w, segs_l=segs_l)


# ---------------------------------------------------------------------------
# 1. Indian Neem Tree (spreading graceful crown, curved trunk + limbs)
# ---------------------------------------------------------------------------
def build_neem(mats, lod=False):
    name = "Woxsen_Tree_Neem_LOD" if lod else "Woxsen_Tree_Neem"
    b = FoliageBuilder(name, mats)
    # Root flare + gently curved tapered trunk
    segs = 6 if lod else 8
    trunk_pts = [(0, 0, 0), (0.04, -0.03, 0.9), (0.12, -0.08, 2.3), (0.08, -0.02, 3.8), (0.0, 0.04, 5.1)]
    trunk_r = [0.68, 0.44, 0.36, 0.30, 0.22]
    b.tube(trunk_pts, trunk_r, segs, "Mat_BarkBrown", v_tile=2.4)

    # Spreading primary limbs
    limb_specs = [
        [(0.08, -0.02, 3.7), (1.05, 0.45, 5.2), (2.25, 0.95, 6.4)],
        [(0.08, -0.02, 3.8), (-1.10, 0.55, 5.1), (-2.15, 1.10, 6.2)],
        [(0.06, 0.0, 4.1), (0.35, -1.25, 5.5), (0.75, -2.35, 6.6)],
        [(0.02, 0.03, 4.4), (-0.75, -1.10, 5.8), (-1.55, -2.05, 6.9)],
        [(0.0, 0.04, 4.6), (0.15, 0.95, 6.2), (0.35, 1.75, 7.6)],
    ]
    n_limbs = 3 if lod else len(limb_specs)
    for lp in limb_specs[:n_limbs]:
        b.tube(lp, [0.22, 0.14, 0.07], 5 if lod else 6, "Mat_BarkBrown", v_tile=1.8)

    canopy_c = Vector((0.0, 0.0, 6.9))
    if lod:
        scatter_canopy_cards(b, canopy_c, 3.8, 3.6, 2.6, 28, 5.0, 5.0, "Mat_Leaf_Broadleaf", seed=11,
                             segs_w=1, segs_l=1, arch=0.18, fold=0.12, inner_bias=0.10)
    else:
        # Dense inner core eliminates see-through gaps
        scatter_canopy_cards(b, canopy_c, 2.4, 2.2, 1.7, 22, 3.8, 3.8, "Mat_Leaf_Broadleaf", seed=19,
                             segs_w=1, segs_l=1, arch=0.16, fold=0.10, inner_bias=0.06)
        scatter_canopy_cards(b, canopy_c, 4.0, 3.8, 2.7, 52, 4.1, 4.2, "Mat_Leaf_Broadleaf", seed=11,
                             segs_w=2, segs_l=2, arch=0.22, fold=0.14, inner_bias=0.28)
    return b


# ---------------------------------------------------------------------------
# 2. Iconic Banyan Tree (wide fluted trunk, aerial prop roots, massive dome)
# ---------------------------------------------------------------------------
def build_banyan(mats, lod=False):
    name = "Woxsen_Tree_Banyan_LOD" if lod else "Woxsen_Tree_Banyan"
    b = FoliageBuilder(name, mats)
    segs = 6 if lod else 9
    trunk_pts = [(0, 0, 0), (0.08, -0.05, 1.1), (0.16, -0.08, 2.7), (0.10, 0.0, 4.5), (0.0, 0.05, 5.7)]
    trunk_r = [1.35, 0.92, 0.72, 0.58, 0.40]
    b.tube(trunk_pts, trunk_r, segs, "Mat_BarkBrown", v_tile=2.5)

    # Hanging aerial prop roots reaching the ground
    roots = [
        [(1.85, 0.55, 5.2), (1.92, 0.62, 2.6), (1.78, 0.58, 0.0)],
        [(-1.75, 0.95, 5.0), (-1.82, 1.02, 2.5), (-1.68, 0.92, 0.0)],
        [(0.95, -1.72, 5.1), (1.02, -1.80, 2.4), (0.88, -1.68, 0.0)],
        [(-1.25, -1.45, 5.2), (-1.30, -1.52, 2.7), (-1.18, -1.40, 0.0)],
        [(2.45, -0.80, 5.4), (2.52, -0.85, 2.8), (2.38, -0.76, 0.0)],
    ]
    for rp in roots[:(3 if lod else 5)]:
        b.tube(rp, [0.16, 0.13, 0.19], 4 if lod else 5, "Mat_BarkBrown", v_tile=2.0)

    boughs = [
        [(0.12, 0.0, 4.2), (1.95, 0.62, 5.4), (3.85, 1.35, 6.4)],
        [(0.10, 0.0, 4.3), (-1.85, 0.95, 5.3), (-3.75, 1.55, 6.3)],
        [(0.08, -0.04, 4.4), (0.95, -1.82, 5.4), (2.35, -3.20, 6.5)],
        [(0.06, -0.02, 4.4), (-1.35, -1.55, 5.5), (-2.95, -2.85, 6.6)],
        [(0.02, 0.04, 4.8), (0.25, 2.15, 6.0), (0.65, 3.65, 7.2)],
        [(0.04, 0.02, 4.9), (2.35, -0.75, 5.8), (4.15, -1.15, 6.8)],
    ]
    for bp in boughs[:(3 if lod else 6)]:
        b.tube(bp, [0.36, 0.24, 0.12], 5 if lod else 6, "Mat_BarkBrown", v_tile=2.2)

    canopy_c = Vector((0.0, 0.0, 7.5))
    if lod:
        scatter_canopy_cards(b, canopy_c, 6.3, 5.8, 3.2, 32, 6.4, 6.4, "Mat_Leaf_Broadleaf", seed=41,
                             segs_w=1, segs_l=1, arch=0.20, fold=0.14, inner_bias=0.10)
    else:
        # Dense inner core eliminates hollow dome gaps
        scatter_canopy_cards(b, canopy_c, 3.8, 3.5, 2.1, 24, 5.0, 5.0, "Mat_Leaf_Broadleaf", seed=49,
                             segs_w=1, segs_l=1, arch=0.18, fold=0.12, inner_bias=0.06)
        scatter_canopy_cards(b, canopy_c, 6.6, 6.0, 3.3, 58, 5.4, 5.4, "Mat_Leaf_Broadleaf", seed=41,
                             segs_w=2, segs_l=2, arch=0.24, fold=0.15, inner_bias=0.26)
    return b


# ---------------------------------------------------------------------------
# 3. Columnar Cypress / Ashoka Tree (slender feathered evergreen spire)
# ---------------------------------------------------------------------------
def build_cypress(mats, lod=False):
    name = "Woxsen_Tree_Cypress_LOD" if lod else "Woxsen_Tree_Cypress"
    b = FoliageBuilder(name, mats)
    trunk_pts = [(0, 0, 0), (0.02, 0.0, 2.6), (0.0, 0.02, 6.2), (0.0, 0.0, 9.6)]
    trunk_r = [0.30, 0.20, 0.11, 0.04]
    b.tube(trunk_pts, trunk_r, 5 if lod else 7, "Mat_BarkBrown", v_tile=2.2)

    rng = random.Random(303)
    canopy_c = Vector((0.0, 0.0, 5.5))
    tiers = 9 if lod else 14
    for ti in range(tiers):
        frac = ti / max(1, tiers - 1)
        z = 1.35 + frac * 8.4
        # Fuller tapered flame/cypress silhouette starting lower down the trunk
        env = math.sin(math.pow(frac, 0.55) * math.pi) * (1.0 - 0.14 * frac)
        rad = 0.35 + 1.55 * env
        n_cards = (4 if lod else 6) if frac < 0.78 else (2 if lod else 3)
        for k in range(n_cards):
            ang = k * (2.0 * math.pi / n_cards) + ti * 1.15 + rng.uniform(-0.22, 0.22)
            out = Vector((math.cos(ang), math.sin(ang), 0.0))
            orig = Vector((out.x * rad * 0.22, out.y * rad * 0.22, z))
            card_dir = (out * 0.58 + Vector((0, 0, 0.82))).normalized()
            cw = (2.10 if lod else 1.85) * (0.68 + 0.56 * env)
            cl = (2.70 if lod else 2.45) * (0.68 + 0.56 * env)
            b.leaf_card(orig, card_dir, Vector((0, 0, 1)), cw, cl, arch=0.14, fold=0.16,
                        mat_name="Mat_Leaf_Cypress", canopy_center=canopy_c, spherical_bias=0.68,
                        segs_w=1 if lod else 2, segs_l=1 if lod else 2)
    return b


# ---------------------------------------------------------------------------
# 4. Graceful Ringed Royal / Coconut Palm (curved trunk + arching pinnate fronds)
# ---------------------------------------------------------------------------
def build_palm(mats, lod=False):
    name = "Woxsen_Tree_Palm_LOD" if lod else "Woxsen_Tree_Palm"
    b = FoliageBuilder(name, mats)
    segs = 6 if lod else 8
    steps = 6 if lod else 9
    trunk_pts = []
    trunk_r = []
    for i in range(steps + 1):
        t = i / steps
        # Graceful organic S-curve lean
        lean_x = 0.72 * math.sin(t * math.pi * 0.75) + 0.18 * t * t
        lean_y = 0.25 * math.sin(t * math.pi)
        z = t * 9.8
        rad = 0.44 * (1.0 - 0.54 * math.pow(t, 0.72)) + (0.14 * math.pow(max(0.0, 1.0 - t * 4.0), 2.0))
        trunk_pts.append((lean_x, lean_y, z))
        trunk_r.append(rad)
    b.tube(trunk_pts, trunk_r, segs, "Mat_PalmBark", v_tile=1.9)

    crown = Vector(trunk_pts[-1])
    # Small cluster of coconuts under crownshaft
    if not lod:
        for i in range(3):
            a = i * 2.1 + 0.4
            b.icosphere_simple(crown + Vector((math.cos(a) * 0.26, math.sin(a) * 0.26, -0.22)), 0.16, "Mat_BarkBrown")

    # Radiating arching pinnate fronds in 2 lush tiers (upper emerging + lower mature drooping)
    rng = random.Random(77)
    n_upper = 6 if lod else 9
    n_lower = 7 if lod else 11
    frond_segs = 2 if lod else 4
    w_min, w_max = (2.00, 2.40) if lod else (1.85, 2.30)
    for i in range(n_upper):
        yaw = i * (2.0 * math.pi / n_upper) + rng.uniform(-0.18, 0.18)
        b.palm_frond(crown + Vector((0, 0, 0.20)), yaw, pitch_rad=rng.uniform(0.56, 0.80),
                     length=rng.uniform(4.2, 4.9), width=rng.uniform(w_min, w_max), droop=0.52,
                     mat_name="Mat_Leaf_Palm", segs_l=frond_segs)
    for i in range(n_lower):
        yaw = i * (2.0 * math.pi / n_lower) + 0.35 + rng.uniform(-0.18, 0.18)
        b.palm_frond(crown + Vector((0, 0, 0.02)), yaw, pitch_rad=rng.uniform(0.16, 0.38),
                     length=rng.uniform(4.5, 5.4), width=rng.uniform(w_min, w_max), droop=0.66,
                     mat_name="Mat_Leaf_Palm", segs_l=frond_segs)
    return b


# ---------------------------------------------------------------------------
# 5. Roadside Median Bush Hedge (5.6m x 1.6m x 1.1m organic leaf-card mound)
# ---------------------------------------------------------------------------
def build_bush_hedge(mats):
    b = FoliageBuilder("Woxsen_BushHedge", mats)
    rng = random.Random(21)
    canopy_c = Vector((0.0, 0.0, 0.65))
    # 10 inner volume cards so hedges look thick and solid from low driving angles
    for i in range(10):
        x = -2.2 + (i / 9.0) * 4.4
        ang = rng.uniform(0, math.pi * 2.0)
        d = Vector((math.cos(ang) * 0.45, math.sin(ang) * 0.45, 0.90)).normalized()
        b.leaf_card(Vector((x, rng.uniform(-0.18, 0.18), 0.10)), d, Vector((0, 0, 1)),
                    rng.uniform(1.85, 2.20), rng.uniform(1.40, 1.80),
                    arch=0.18, fold=0.12, mat_name="Mat_Leaf_Broadleaf", canopy_center=canopy_c,
                    spherical_bias=0.58, segs_w=1, segs_l=1)
    for i in range(44):
        x = rng.uniform(-2.45, 2.45)
        y = rng.uniform(-0.52, 0.52)
        z = rng.uniform(0.05, 0.75)
        ang = rng.uniform(0, math.pi * 2.0)
        d = Vector((math.cos(ang) * 0.72, math.sin(ang) * 0.72, rng.uniform(0.45, 1.0))).normalized()
        b.leaf_card(Vector((x, y, z)), d, Vector((0, 0, 1)), rng.uniform(1.65, 2.15), rng.uniform(1.35, 1.85),
                    arch=0.22, fold=0.14, mat_name="Mat_Leaf_Broadleaf", canopy_center=canopy_c,
                    spherical_bias=0.62, segs_w=2, segs_l=1)
    return b


# ---------------------------------------------------------------------------
# 6. Flowering Bougainvillea Shrub (lush green + magenta/coral bract cards)
# ---------------------------------------------------------------------------
def build_flowering_bush(mats):
    b = FoliageBuilder("Woxsen_FloweringBush", mats)
    canopy_c = Vector((0.0, 0.0, 0.85))
    scatter_canopy_cards(b, canopy_c, 1.85, 1.50, 1.08, 28, 1.85, 1.75, "Mat_Leaf_Broadleaf", seed=31,
                         segs_w=2, segs_l=1, arch=0.20, fold=0.14, sph_bias=0.65, inner_bias=0.08)
    scatter_canopy_cards(b, canopy_c + Vector((0, 0, 0.22)), 1.75, 1.42, 0.98, 26, 1.78, 1.68, "Mat_Leaf_Bougainvillea", seed=37,
                         segs_w=2, segs_l=1, arch=0.18, fold=0.12, sph_bias=0.65, inner_bias=0.22)
    return b


def main():
    reset_scene()
    mats = build_materials()
    col = bpy.data.collections.new("RealisticFoliage")
    bpy.context.scene.collection.children.link(col)

    builders = [
        build_neem(mats, lod=False),
        build_neem(mats, lod=True),
        build_banyan(mats, lod=False),
        build_banyan(mats, lod=True),
        build_cypress(mats, lod=False),
        build_cypress(mats, lod=True),
        build_palm(mats, lod=False),
        build_palm(mats, lod=True),
        build_bush_hedge(mats),
        build_flowering_bush(mats),
    ]
    for i, b in enumerate(builders):
        obj = b.export(col)
        obj.location = ((i % 5) * 14.0, (i // 5) * 14.0, 0.0)

    bpy.ops.wm.save_as_mainfile(filepath=BLEND_OUT)
    print(f"[SAVED] {BLEND_OUT}")


if __name__ == "__main__":
    main()
