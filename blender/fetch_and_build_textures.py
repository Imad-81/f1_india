"""
Fetches CC0 PBR textures from Poly Haven and generates high-detail botanical
alpha-cutout leaf atlases + realistic F1 car textures for WoxsenF1 (Unity 6 URP).

Outputs:
  Updated Poly Haven textures in Assets/_Project/Art/GeneratedTextures/:
    - Tex_Bark_{Albedo,Normal,Roughness,AO}.png       (512x512, from bark_brown_02)
    - Tex_Asphalt_{Albedo,Normal,Roughness,AO}.png    (1024x1024, from asphalt_02)
    - Tex_GrassTurf_{Albedo,Normal,Roughness,AO}.png  (512x512, from leafy_grass)

  New realistic textures in Assets/_Project/Art/Textures/Realistic/:
    - Tex_PalmBark_{Albedo,Normal,MetallicGloss,AO}.png (512x512, from bark_willow_02 + ring mod)
    - Tex_Leaf_Broadleaf_{Albedo,Normal}.png            (1024x1024 RGBA cutout + tangent normal)
    - Tex_Leaf_Cypress_{Albedo,Normal}.png              (1024x1024 RGBA cutout + tangent normal)
    - Tex_Leaf_Palm_{Albedo,Normal}.png                 (1024x1024 RGBA cutout + tangent normal)
    - Tex_Leaf_Bougainvillea_{Albedo,Normal}.png        (1024x1024 RGBA cutout + tangent normal)
    - Tex_F1_TireSidewall_{Albedo,Normal}.png           (1024x1024, Pirelli P-Zero Soft Red)
    - Tex_F1_Carbon_{Albedo,Normal,MetallicGloss}.png   (512x512, 2x2 twill carbon weave)
    - Tex_F1_BrakeDisc_{Albedo,Normal}.png              (512x512, cross-drilled carbon-ceramic)
"""

import io
import json
import math
import os
import urllib.request
import numpy as np
from PIL import Image, ImageDraw, ImageFilter, ImageFont

PROJECT_ROOT = "/Users/imadmac/projects/f1_game/F1IndiaUnity"
GEN_TEX_DIR = os.path.join(PROJECT_ROOT, "Assets/_Project/Art/GeneratedTextures")
REAL_TEX_DIR = os.path.join(PROJECT_ROOT, "Assets/_Project/Art/Textures/Realistic")
os.makedirs(GEN_TEX_DIR, exist_ok=True)
os.makedirs(REAL_TEX_DIR, exist_ok=True)

HEADERS = {"User-Agent": "WoxsenF1AssetBuilder/1.0"}


def fetch_bytes(url, timeout=30):
    req = urllib.request.Request(url, headers=HEADERS)
    with urllib.request.urlopen(req, timeout=timeout) as r:
        return r.read()


def fetch_json(url):
    return json.loads(fetch_bytes(url).decode("utf-8"))


def find_map_url(files_json, keys):
    for k in keys:
        node = files_json.get(k, {})
        for res in ("1k", "2k"):
            res_node = node.get(res, {})
            for fmt in ("png", "jpg"):
                if fmt in res_node and "url" in res_node[fmt]:
                    return res_node[fmt]["url"]
    return None


def download_polyhaven_set(asset_id, size, metallic_val=0.0):
    print(f"[PolyHaven] Fetching {asset_id} ({size}x{size})...")
    files = fetch_json(f"https://api.polyhaven.com/files/{asset_id}")
    url_diff = find_map_url(files, ["Diffuse", "Color", "Albedo"])
    url_nor = find_map_url(files, ["nor_gl", "Normal"])
    url_rough = find_map_url(files, ["Rough", "roughness"])
    url_ao = find_map_url(files, ["AO", "ao"])

    def load_img(url, mode="RGB"):
        if not url:
            return None
        return Image.open(io.BytesIO(fetch_bytes(url))).convert(mode).resize((size, size), Image.Resampling.LANCZOS)

    diff = load_img(url_diff, "RGB")
    nor = load_img(url_nor, "RGB")
    rough = load_img(url_rough, "L")
    ao = load_img(url_ao, "L")

    if diff is None:
        raise RuntimeError(f"Missing diffuse map for {asset_id}")
    if nor is None:
        nor = Image.new("RGB", (size, size), (128, 128, 255))
    if rough is None:
        rough = Image.new("L", (size, size), 185)
    if ao is None:
        ao = Image.new("L", (size, size), 235)

    # Pack Unity URP MetallicGloss: RGB = Metallic, Alpha = Smoothness (1 - Roughness)
    r_arr = np.array(rough, dtype=np.float32) / 255.0
    smooth = np.clip((1.0 - r_arr) * 255.0, 0, 255).astype(np.uint8)
    m_byte = int(np.clip(metallic_val * 255.0, 0, 255))
    mg_arr = np.zeros((size, size, 4), dtype=np.uint8)
    mg_arr[..., 0] = m_byte
    mg_arr[..., 1] = m_byte
    mg_arr[..., 2] = m_byte
    mg_arr[..., 3] = smooth
    mg = Image.fromarray(mg_arr, mode="RGBA")

    ao_arr = np.array(ao, dtype=np.uint8)
    ao_rgba = Image.fromarray(np.stack([ao_arr, ao_arr, ao_arr, np.full_like(ao_arr, 255)], axis=-1), mode="RGBA")

    return diff, nor, mg, ao_rgba


def save_polyhaven_textures():
    # 1. Bark (bark_brown_02) -> GeneratedTextures/Tex_Bark_*
    try:
        diff, nor, mg, ao = download_polyhaven_set("bark_brown_02", 512, 0.0)
        # Slightly warm/enrich bark contrast so it reads clearly under sunlight
        d_arr = np.array(diff, dtype=np.float32)
        d_arr = np.clip(d_arr * np.array([1.12, 1.05, 0.96]), 0, 255).astype(np.uint8)
        Image.fromarray(d_arr).save(os.path.join(GEN_TEX_DIR, "Tex_Bark_Albedo.png"))
        nor.save(os.path.join(GEN_TEX_DIR, "Tex_Bark_Normal.png"))
        mg.save(os.path.join(GEN_TEX_DIR, "Tex_Bark_Roughness.png"))
        ao.save(os.path.join(GEN_TEX_DIR, "Tex_Bark_AO.png"))
        print("  -> Saved Tex_Bark_* (bark_brown_02)")
    except Exception as e:
        print(f"  [WARN] bark_brown_02 failed: {e}")

    # 2. Palm Bark (bark_willow_02 + horizontal leaf-scar rings) -> Realistic/Tex_PalmBark_*
    try:
        diff, nor, mg, ao = download_polyhaven_set("bark_willow_02", 512, 0.0)
        d_arr = np.array(diff, dtype=np.float32)
        y = np.linspace(0, 1, 512)[:, None]
        x = np.linspace(0, 1, 512)[None, :]
        # Subtle coconut/royal palm horizontal growth rings
        ring_wave = 0.5 + 0.5 * np.sin((y * 22.0 + 0.12 * np.sin(x * math.pi * 4.0)) * math.pi * 2.0)
        ring_groove = np.power(ring_wave, 4.0)
        d_arr = d_arr * (1.08 - 0.30 * ring_groove[..., None])
        d_arr = np.clip(d_arr * np.array([1.15, 1.10, 1.00]), 0, 255).astype(np.uint8)
        Image.fromarray(d_arr).save(os.path.join(REAL_TEX_DIR, "Tex_PalmBark_Albedo.png"))

        # Add horizontal ring slope to normal green channel
        n_arr = np.array(nor, dtype=np.float32) / 127.5 - 1.0
        dy_ring = np.gradient(ring_groove, axis=0) * 18.0
        n_arr[..., 1] = np.clip(n_arr[..., 1] - dy_ring, -1.0, 1.0)
        norm_len = np.maximum(np.linalg.norm(n_arr, axis=-1, keepdims=True), 1e-5)
        n_out = np.clip((n_arr / norm_len * 0.5 + 0.5) * 255.0, 0, 255).astype(np.uint8)
        Image.fromarray(n_out).save(os.path.join(REAL_TEX_DIR, "Tex_PalmBark_Normal.png"))
        mg.save(os.path.join(REAL_TEX_DIR, "Tex_PalmBark_MetallicGloss.png"))
        ao.save(os.path.join(REAL_TEX_DIR, "Tex_PalmBark_AO.png"))
        print("  -> Saved Tex_PalmBark_* (bark_willow_02 + rings)")
    except Exception as e:
        print(f"  [WARN] bark_willow_02 failed: {e}")

    # 3. Asphalt (asphalt_02) -> GeneratedTextures/Tex_Asphalt_*
    try:
        diff, nor, mg, ao = download_polyhaven_set("asphalt_02", 1024, 0.0)
        # Ensure clean dark charcoal asphalt with crisp aggregate grain
        d_arr = np.array(diff, dtype=np.float32)
        d_arr = np.clip(d_arr * 0.72, 0, 255).astype(np.uint8)
        Image.fromarray(d_arr).save(os.path.join(GEN_TEX_DIR, "Tex_Asphalt_Albedo.png"))
        nor.save(os.path.join(GEN_TEX_DIR, "Tex_Asphalt_Normal.png"))
        mg.save(os.path.join(GEN_TEX_DIR, "Tex_Asphalt_Roughness.png"))
        ao.save(os.path.join(GEN_TEX_DIR, "Tex_Asphalt_AO.png"))
        print("  -> Saved Tex_Asphalt_* (asphalt_02)")
    except Exception as e:
        print(f"  [WARN] asphalt_02 failed: {e}")

    # 4. Grass Turf (leafy_grass) -> GeneratedTextures/Tex_GrassTurf_*
    try:
        diff, nor, mg, ao = download_polyhaven_set("leafy_grass", 512, 0.0)
        diff.save(os.path.join(GEN_TEX_DIR, "Tex_GrassTurf_Albedo.png"))
        nor.save(os.path.join(GEN_TEX_DIR, "Tex_GrassTurf_Normal.png"))
        mg.save(os.path.join(GEN_TEX_DIR, "Tex_GrassTurf_Roughness.png"))
        ao.save(os.path.join(GEN_TEX_DIR, "Tex_GrassTurf_AO.png"))
        print("  -> Saved Tex_GrassTurf_* (leafy_grass)")
    except Exception as e:
        print(f"  [WARN] leafy_grass failed: {e}")


# ---------------------------------------------------------------------------
# Normal map helper from heightfield + edge dilation to eliminate alpha halos
# ---------------------------------------------------------------------------
def height_to_normal(height, strength=4.0):
    h = height.astype(np.float32)
    dx = (np.roll(h, -1, axis=1) - np.roll(h, 1, axis=1)) * 0.5 * strength
    dy = (np.roll(h, -1, axis=0) - np.roll(h, 1, axis=0)) * 0.5 * strength
    nx = -dx
    ny = dy  # OpenGL +Y up
    nz = np.ones_like(h)
    inv_len = 1.0 / np.maximum(np.sqrt(nx * nx + ny * ny + nz * nz), 1e-6)
    rgb = np.stack([(nx * inv_len * 0.5 + 0.5), (ny * inv_len * 0.5 + 0.5), (nz * inv_len * 0.5 + 0.5)], axis=-1)
    return Image.fromarray(np.clip(rgb * 255.0, 0, 255).astype(np.uint8), mode="RGB")


def dilate_rgb_under_alpha(rgba_img, iterations=12):
    """Bleeds opaque edge colors into transparent pixels so mipmaps never show dark/black fringes."""
    arr = np.array(rgba_img, dtype=np.uint8)
    rgb = arr[..., :3].astype(np.float32)
    alpha = arr[..., 3]
    mask = alpha > 16
    if not np.any(mask):
        return rgba_img
    out_rgb = rgb.copy()
    valid = mask.copy()
    for _ in range(iterations):
        # Average valid 4-neighbors
        sum_c = np.zeros_like(out_rgb)
        cnt = np.zeros(valid.shape, dtype=np.float32)
        for dy, dx in ((-1, 0), (1, 0), (0, -1), (0, 1)):
            sv = np.roll(np.roll(valid, dy, axis=0), dx, axis=1)
            sc = np.roll(np.roll(out_rgb, dy, axis=0), dx, axis=1)
            sum_c += sc * sv[..., None]
            cnt += sv.astype(np.float32)
        fill = (~valid) & (cnt > 0)
        if not np.any(fill):
            break
        out_rgb[fill] = sum_c[fill] / cnt[fill, None]
        valid[fill] = True
    out = np.dstack([np.clip(out_rgb, 0, 255).astype(np.uint8), alpha])
    return Image.fromarray(out, mode="RGBA")


def draw_leaflet(draw_col, draw_h, draw_a, cx, cy, angle, length, width, col_base, col_tip, col_vein, curve=0.0, serrated=False, height_val=180):
    ca, sa = math.cos(angle), math.sin(angle)
    px, py = -sa, ca
    steps = 12
    left_pts = []
    right_pts = []
    spine_pts = []
    for i in range(steps + 1):
        t = i / steps
        # Natural teardrop/lanceolate leaf profile
        prof = math.sin(math.pow(t, 0.72) * math.pi)
        if serrated and 0.15 < t < 0.92 and i % 2 == 1:
            prof *= 1.13
        w = width * 0.5 * prof
        bend = curve * (t * t) * length
        sx = cx + ca * (t * length) + px * bend
        sy = cy + sa * (t * length) + py * bend
        spine_pts.append((sx, sy))
        left_pts.append((sx + px * w, sy + py * w))
        right_pts.append((sx - px * w, sy - py * w))

    poly = left_pts + list(reversed(right_pts))
    # Shadowed base -> sunlit tip blend via 2 polygons
    mid_i = max(2, steps // 2)
    poly_base = left_pts[:mid_i + 1] + list(reversed(right_pts[:mid_i + 1]))
    poly_tip = left_pts[mid_i - 1:] + list(reversed(right_pts[mid_i - 1:]))

    draw_a.polygon(poly, fill=255)
    draw_col.polygon(poly_base, fill=col_base)
    draw_col.polygon(poly_tip, fill=col_tip)
    draw_h.polygon(poly, fill=height_val)

    # Raised central midrib vein
    draw_col.line(spine_pts, fill=col_vein, width=max(2, int(width * 0.08)))
    draw_h.line(spine_pts, fill=min(255, height_val + 40), width=max(2, int(width * 0.09)))

    # Subtle side veins
    for i in (3, 5, 7, 9):
        t = i / steps
        sx, sy = spine_pts[i]
        lx, ly = left_pts[i]
        rx, ry = right_pts[i]
        vx1 = sx * 0.45 + lx * 0.55
        vy1 = sy * 0.45 + ly * 0.55
        vx2 = sx * 0.45 + rx * 0.55
        vy2 = sy * 0.45 + ry * 0.55
        draw_col.line([(sx, sy), (vx1, vy1)], fill=col_vein, width=1)
        draw_col.line([(sx, sy), (vx2, vy2)], fill=col_vein, width=1)
        draw_h.line([(sx, sy), (vx1, vy1)], fill=min(255, height_val + 18), width=2)
        draw_h.line([(sx, sy), (vx2, vy2)], fill=min(255, height_val + 18), width=2)


# ---------------------------------------------------------------------------
# 1. Broadleaf Twig Cluster (Neem / Banyan / Median Hedge)
# ---------------------------------------------------------------------------
def build_leaf_broadleaf():
    S = 1024
    rng = np.random.default_rng(42)
    col = Image.new("RGB", (S, S), (46, 78, 30))
    alpha = Image.new("L", (S, S), 0)
    hgt = Image.new("L", (S, S), 0)
    dc, da, dh = ImageDraw.Draw(col), ImageDraw.Draw(alpha), ImageDraw.Draw(hgt)

    # Branching woody twigs from bottom center
    branches = [
        [(512, 995), (508, 760), (496, 510), (506, 290), (512, 130)],
        [(508, 770), (385, 620), (260, 480), (165, 360)],
        [(508, 740), (635, 595), (755, 460), (855, 330)],
        [(498, 540), (360, 395), (245, 255)],
        [(500, 520), (650, 385), (770, 235)],
        [(508, 860), (330, 790), (185, 700)],
        [(510, 845), (695, 775), (840, 680)],
        [(504, 340), (410, 200), (355, 115)],
        [(506, 335), (610, 195), (665, 110)],
    ]
    for bi, pts in enumerate(branches):
        w = 16 if bi == 0 else 10
        dc.line(pts, fill=(84, 62, 42), width=w)
        da.line(pts, fill=255, width=w)
        dh.line(pts, fill=140, width=w)

    # Layer dark inner leaves first, then brighter outer leaves
    for layer in range(2):
        for pts in branches:
            for si in range(len(pts) - 1):
                p0, p1 = pts[si], pts[si + 1]
                segs = 4 if layer == 0 else 3
                for k in range(segs):
                    t = (k + 0.35 + rng.uniform(-0.15, 0.15)) / segs
                    t = np.clip(t, 0.05, 0.98)
                    bx = p0[0] + (p1[0] - p0[0]) * t
                    by = p0[1] + (p1[1] - p0[1]) * t
                    tang = math.atan2(p1[1] - p0[1], p1[0] - p0[0])
                    for side in (-1, 1):
                        if rng.random() < 0.15:
                            continue
                        ang = tang + side * rng.uniform(0.55, 1.15) + rng.uniform(-0.18, 0.18)
                        length = rng.uniform(105, 178) * (0.95 if layer == 1 else 1.08)
                        width = length * rng.uniform(0.32, 0.48)
                        dist_c = math.hypot(bx - 512, by - 480) / 512.0
                        if layer == 0:
                            g_base = int(rng.integers(58, 86))
                            c_base = (int(g_base * 0.56), g_base, int(g_base * 0.36))
                            c_tip = (int(g_base * 0.72), min(255, int(g_base * 1.24)), int(g_base * 0.42))
                            c_vein = (int(g_base * 0.85), min(255, int(g_base * 1.38)), int(g_base * 0.52))
                            hv = int(rng.integers(135, 170))
                        else:
                            boost = 1.0 + 0.25 * (1.0 - min(dist_c, 1.0))
                            g_base = int(rng.integers(86, 128) * boost)
                            g_base = min(195, g_base)
                            c_base = (int(g_base * 0.58), g_base, int(g_base * 0.32))
                            c_tip = (min(255, int(g_base * 0.78)), min(255, int(g_base * 1.20)), int(g_base * 0.38))
                            c_vein = (min(255, int(g_base * 0.90)), min(255, int(g_base * 1.30)), int(g_base * 0.48))
                            hv = int(rng.integers(178, 225))
                        curve = rng.uniform(-0.18, 0.18)
                        draw_leaflet(dc, dh, da, bx, by, ang, length, width, c_base, c_tip, c_vein, curve=curve, serrated=True, height_val=hv)

    rgba = Image.merge("RGBA", (*col.split(), alpha))
    rgba = dilate_rgb_under_alpha(rgba, iterations=18)
    nrm = height_to_normal(np.array(hgt.filter(ImageFilter.GaussianBlur(1.4))), strength=3.6)

    rgba.save(os.path.join(REAL_TEX_DIR, "Tex_Leaf_Broadleaf_Albedo.png"))
    nrm.save(os.path.join(REAL_TEX_DIR, "Tex_Leaf_Broadleaf_Normal.png"))
    print("  -> Saved Tex_Leaf_Broadleaf_{Albedo,Normal}.png")


# ---------------------------------------------------------------------------
# 2. Feathery Evergreen Cypress / Ashoka Needle Spray
# ---------------------------------------------------------------------------
def build_leaf_cypress():
    S = 1024
    rng = np.random.default_rng(101)
    col = Image.new("RGB", (S, S), (28, 56, 26))
    alpha = Image.new("L", (S, S), 0)
    hgt = Image.new("L", (S, S), 0)
    dc, da, dh = ImageDraw.Draw(col), ImageDraw.Draw(alpha), ImageDraw.Draw(hgt)

    # Central woody vertical shoot + fanning side sprays
    stems = [
        [(512, 1000), (512, 620), (512, 260), (512, 70)],
        [(512, 860), (390, 680), (265, 495), (170, 320)],
        [(512, 860), (635, 680), (760, 495), (855, 320)],
        [(512, 720), (370, 520), (255, 290)],
        [(512, 720), (655, 520), (770, 290)],
        [(512, 540), (410, 340), (340, 145)],
        [(512, 540), (615, 340), (685, 145)],
        [(512, 930), (335, 810), (185, 665)],
        [(512, 930), (690, 810), (840, 665)],
    ]
    for bi, pts in enumerate(stems):
        dc.line(pts, fill=(68, 52, 34), width=12 if bi == 0 else 8)
        da.line(pts, fill=255, width=12 if bi == 0 else 8)
        dh.line(pts, fill=125, width=12 if bi == 0 else 8)

    # Dense feathery upward-pointing Cypress scale-leaf plumes
    for layer in range(2):
        for pts in stems:
            for si in range(len(pts) - 1):
                p0, p1 = pts[si], pts[si + 1]
                steps = 12 if layer == 0 else 10
                for k in range(steps):
                    t = (k + 0.5) / steps
                    bx = p0[0] + (p1[0] - p0[0]) * t
                    by = p0[1] + (p1[1] - p0[1]) * t
                    tang = math.atan2(p1[1] - p0[1], p1[0] - p0[0])
                    for side in (-1, 1):
                        ang = tang + side * rng.uniform(0.28, 0.78)
                        length = rng.uniform(68, 128) * (0.95 - 0.15 * t)
                        width = rng.uniform(20, 36)
                        if layer == 0:
                            g = int(rng.integers(52, 76))
                            c_base = (int(g * 0.44), g, int(g * 0.42))
                            c_tip = (int(g * 0.58), min(255, int(g * 1.24)), int(g * 0.48))
                            hv = int(rng.integers(140, 175))
                        else:
                            g = int(rng.integers(76, 118))
                            c_base = (int(g * 0.46), g, int(g * 0.40))
                            c_tip = (int(g * 0.68), min(255, int(g * 1.22)), int(g * 0.44))
                            hv = int(rng.integers(180, 230))
                        c_vein = (min(255, c_base[0] + 16), min(255, c_base[1] + 22), min(255, c_base[2] + 10))
                        draw_leaflet(dc, dh, da, bx, by, ang, length, width, c_base, c_tip, c_vein, curve=rng.uniform(-0.12, 0.12), serrated=False, height_val=hv)

    rgba = Image.merge("RGBA", (*col.split(), alpha))
    rgba = dilate_rgb_under_alpha(rgba, iterations=18)
    nrm = height_to_normal(np.array(hgt.filter(ImageFilter.GaussianBlur(1.2))), strength=4.2)

    rgba.save(os.path.join(REAL_TEX_DIR, "Tex_Leaf_Cypress_Albedo.png"))
    nrm.save(os.path.join(REAL_TEX_DIR, "Tex_Leaf_Cypress_Normal.png"))
    print("  -> Saved Tex_Leaf_Cypress_{Albedo,Normal}.png")


# ---------------------------------------------------------------------------
# 3. Pinnate Coconut / Royal Palm Frond (V = 0 base -> V = 1 tip)
# ---------------------------------------------------------------------------
def build_leaf_palm():
    S = 1024
    rng = np.random.default_rng(77)
    col = Image.new("RGB", (S, S), (58, 92, 30))
    alpha = Image.new("L", (S, S), 0)
    hgt = Image.new("L", (S, S), 0)
    dc, da, dh = ImageDraw.Draw(col), ImageDraw.Draw(alpha), ImageDraw.Draw(hgt)

    # Central rachis spine running bottom (y=1010) to top (y=36)
    n_spine = 64
    for i in range(n_spine):
        t0 = i / n_spine
        t1 = (i + 1) / n_spine
        y0 = 1012 - t0 * 972
        y1 = 1012 - t1 * 972
        w = max(3, int(22 * (1.0 - t0 * 0.85)))
        c_rachis = (int(98 + 26 * t0), int(124 + 18 * t0), int(52 + 10 * t0))
        dc.line([(512, y0), (512, y1)], fill=c_rachis, width=w)
        da.line([(512, y0), (512, y1)], fill=255, width=w)
        dh.line([(512, y0), (512, y1)], fill=240, width=w)

    # ~32 pairs of long narrow arching pinnate leaflets
    n_pairs = 34
    for i in range(n_pairs):
        t = (i + 1) / (n_pairs + 1)
        y = 975 - t * 915
        env = math.sin(math.pow(t, 0.65) * math.pi)
        max_len = 468.0 * (0.28 + 0.72 * env)
        for side in (-1, 1):
            if rng.random() < 0.04:
                continue  # tiny natural gap
            length = max_len * rng.uniform(0.90, 1.04)
            width = rng.uniform(22, 34) * (0.72 + 0.28 * env)
            base_ang = -math.pi * 0.5 + side * (1.18 - 0.65 * t) + rng.uniform(-0.05, 0.05)
            curve = side * (0.16 + 0.10 * (1.0 - t))
            g = int(rng.integers(78, 118))
            c_base = (int(g * 0.56), g, int(g * 0.30))
            c_tip = (min(255, int(g * 0.82 + 18 * t)), min(255, int(g * 1.24)), int(g * 0.34))
            c_vein = (min(255, int(g * 0.94)), min(255, int(g * 1.32)), int(g * 0.45))
            hv = int(rng.integers(165, 220))
            draw_leaflet(dc, dh, da, 512, y, base_ang, length, width, c_base, c_tip, c_vein, curve=curve, serrated=False, height_val=hv)

    rgba = Image.merge("RGBA", (*col.split(), alpha))
    rgba = dilate_rgb_under_alpha(rgba, iterations=16)
    nrm = height_to_normal(np.array(hgt.filter(ImageFilter.GaussianBlur(1.1))), strength=3.8)

    rgba.save(os.path.join(REAL_TEX_DIR, "Tex_Leaf_Palm_Albedo.png"))
    nrm.save(os.path.join(REAL_TEX_DIR, "Tex_Leaf_Palm_Normal.png"))
    print("  -> Saved Tex_Leaf_Palm_{Albedo,Normal}.png")


# ---------------------------------------------------------------------------
# 4. Bougainvillea Flowering Branch (lush green + vivid magenta/coral bracts)
# ---------------------------------------------------------------------------
def build_leaf_bougainvillea():
    S = 1024
    rng = np.random.default_rng(2026)
    # Start from freshly painted lush green foliage base
    col = Image.new("RGB", (S, S), (42, 74, 28))
    alpha = Image.new("L", (S, S), 0)
    hgt = Image.new("L", (S, S), 0)
    dc, da, dh = ImageDraw.Draw(col), ImageDraw.Draw(alpha), ImageDraw.Draw(hgt)

    branches = [
        [(512, 990), (505, 720), (510, 440), (505, 175)],
        [(508, 760), (355, 600), (210, 435)],
        [(508, 760), (675, 595), (815, 425)],
        [(508, 520), (350, 345), (225, 200)],
        [(508, 520), (670, 355), (795, 210)],
        [(510, 860), (310, 795), (175, 695)],
        [(510, 860), (710, 790), (850, 685)],
    ]
    for pts in branches:
        dc.line(pts, fill=(82, 58, 40), width=10)
        da.line(pts, fill=255, width=10)
        dh.line(pts, fill=135, width=10)

    # Green leaves
    for pts in branches:
        for si in range(len(pts) - 1):
            p0, p1 = pts[si], pts[si + 1]
            for k in range(5):
                t = (k + 0.4) / 5.0
                bx = p0[0] + (p1[0] - p0[0]) * t
                by = p0[1] + (p1[1] - p0[1]) * t
                tang = math.atan2(p1[1] - p0[1], p1[0] - p0[0])
                for side in (-1, 1):
                    ang = tang + side * rng.uniform(0.55, 1.2)
                    length = rng.uniform(95, 150)
                    width = length * rng.uniform(0.42, 0.56)
                    g = int(rng.integers(72, 114))
                    draw_leaflet(
                        dc, dh, da, bx, by, ang, length, width,
                        (int(g * 0.52), g, int(g * 0.34)),
                        (int(g * 0.70), min(255, int(g * 1.20)), int(g * 0.40)),
                        (int(g * 0.85), min(255, int(g * 1.32)), int(g * 0.50)),
                        curve=rng.uniform(-0.14, 0.14), height_val=int(rng.integers(150, 190))
                    )

    # Vivid Bougainvillea flower bract clusters (3 petals per bract, magenta/crimson/coral)
    bract_palettes = [
        ((196, 36, 98), (236, 68, 134), (255, 224, 155)),
        ((212, 48, 86), (242, 86, 116), (255, 232, 175)),
        ((178, 28, 108), (222, 58, 148), (255, 220, 165)),
    ]
    for _ in range(38):
        cx = rng.uniform(195, 830)
        cy = rng.uniform(135, 770)
        c_base, c_tip, c_center = bract_palettes[int(rng.integers(0, len(bract_palettes)))]
        rot0 = rng.uniform(0, math.pi * 2.0)
        for p in range(3):
            ang = rot0 + p * (2.0 * math.pi / 3.0) + rng.uniform(-0.15, 0.15)
            plen = rng.uniform(52, 86)
            pwid = plen * rng.uniform(0.58, 0.72)
            draw_leaflet(dc, dh, da, cx, cy, ang, plen, pwid, c_base, c_tip, c_tip, curve=rng.uniform(-0.08, 0.08), height_val=int(rng.integers(205, 240)))
        dc.ellipse((cx - 7, cy - 7, cx + 7, cy + 7), fill=c_center)
        da.ellipse((cx - 7, cy - 7, cx + 7, cy + 7), fill=255)

    rgba = Image.merge("RGBA", (*col.split(), alpha))
    rgba = dilate_rgb_under_alpha(rgba, iterations=18)
    nrm = height_to_normal(np.array(hgt.filter(ImageFilter.GaussianBlur(1.3))), strength=3.4)

    rgba.save(os.path.join(REAL_TEX_DIR, "Tex_Leaf_Bougainvillea_Albedo.png"))
    nrm.save(os.path.join(REAL_TEX_DIR, "Tex_Leaf_Bougainvillea_Normal.png"))
    print("  -> Saved Tex_Leaf_Bougainvillea_{Albedo,Normal}.png")


# ---------------------------------------------------------------------------
# 5. F1 Tire Sidewall (1024x1024 Pirelli P-ZERO Soft Red compound)
# ---------------------------------------------------------------------------
def build_f1_tire_sidewall():
    S = 1024
    c = S // 2
    yy, xx = np.mgrid[0:S, 0:S].astype(np.float32)
    dx = (xx - c) / c
    dy = (yy - c) / c
    r = np.sqrt(dx * dx + dy * dy)
    theta = np.arctan2(dy, dx)

    rng = np.random.default_rng(7)
    # Matte vulcanized rubber grain + concentric sidewall molding rings
    grain = rng.normal(0.0, 2.8, (S, S))
    rings = np.sin(r * 130.0) * 1.4
    radial_ribs = np.sin(theta * 96.0) * 0.8 * ((r > 0.58) & (r < 0.94))
    base_val = np.clip(28.0 + grain + rings + radial_ribs, 16, 48)
    rgb = np.stack([base_val, base_val * 1.01, base_val * 1.04], axis=-1).astype(np.uint8)
    hgt = np.clip(128.0 + rings * 8.0 + radial_ribs * 6.0 + grain * 2.0, 0, 255).astype(np.uint8)

    # Outer glossy black bead ridge near rim
    rim_ring = (r >= 0.53) & (r <= 0.59)
    rgb[rim_ring] = [38, 39, 42]

    img = Image.fromarray(rgb, mode="RGB")
    h_img = Image.fromarray(hgt, mode="L")
    draw = ImageDraw.Draw(img)
    hdraw = ImageDraw.Draw(h_img)

    # Iconic Pirelli P-ZERO Soft Compound RED sidewall arcs
    red_soft = (224, 38, 42)
    white_txt = (236, 236, 232)
    for rad_frac, width_px in ((0.785, 22),):
        rad = int(c * rad_frac)
        bbox = (c - rad, c - rad, c + rad, c + rad)
        for start_deg, end_deg in ((-58, 58), (122, 238)):
            draw.arc(bbox, start=start_deg, end=end_deg, fill=red_soft, width=width_px)
            hdraw.arc(bbox, start=start_deg, end=end_deg, fill=190, width=width_px)

    # Thin inner red accent circle
    rad_in = int(c * 0.65)
    bbox_in = (c - rad_in, c - rad_in, c + rad_in, c + rad_in)
    draw.arc(bbox_in, start=0, end=360, fill=(185, 32, 36), width=5)

    # Curved white sidewall text: "P ZERO" top & "PIRELLI" bottom
    try:
        font = ImageFont.truetype("/System/Library/Fonts/Helvetica.ttc", 62)
        font_sm = ImageFont.truetype("/System/Library/Fonts/Helvetica.ttc", 42)
    except Exception:
        font = ImageFont.load_default()
        font_sm = font

    def draw_curved_text(text, radius_frac, center_deg, span_deg, use_font, fill_col):
        rad = c * radius_frac
        n = len(text)
        for i, ch in enumerate(text):
            frac = 0.0 if n == 1 else (i / (n - 1)) - 0.5
            ang_deg = center_deg + frac * span_deg
            ang = math.radians(ang_deg)
            tx = c + math.cos(ang) * rad
            ty = c + math.sin(ang) * rad
            glyph = Image.new("RGBA", (120, 120), (0, 0, 0, 0))
            gd = ImageDraw.Draw(glyph)
            gd.text((60, 60), ch, font=use_font, fill=(*fill_col, 255), anchor="mm")
            rot_deg = -(ang_deg + 90.0) if center_deg < 0 else -(ang_deg - 90.0)
            glyph = glyph.rotate(rot_deg, resample=Image.Resampling.BICUBIC)
            img.paste(glyph, (int(tx - 60), int(ty - 60)), glyph)

    draw_curved_text("PIRELLI", 0.785, -90, 44, font, red_soft)
    draw_curved_text("P ZERO", 0.785, 90, -40, font, white_txt)
    draw_curved_text("WOXSEN SOFT", 0.68, -90, 44, font_sm, (185, 188, 192))

    nrm = height_to_normal(np.array(h_img.filter(ImageFilter.GaussianBlur(0.8))), strength=2.6)
    img.save(os.path.join(REAL_TEX_DIR, "Tex_F1_TireSidewall_Albedo.png"))
    nrm.save(os.path.join(REAL_TEX_DIR, "Tex_F1_TireSidewall_Normal.png"))
    print("  -> Saved Tex_F1_TireSidewall_{Albedo,Normal}.png")


# ---------------------------------------------------------------------------
# 6. Crisp 2x2 Twill Carbon Fiber Weave (512x512 seamless)
# ---------------------------------------------------------------------------
def build_f1_carbon():
    S = 512
    yy, xx = np.mgrid[0:S, 0:S].astype(np.float32)
    cell = 16.0  # 32x32 weaves per tile
    u = (xx / cell) % 4.0
    v = (yy / cell) % 4.0
    iu = np.floor(u).astype(np.int32)
    iv = np.floor(v).astype(np.int32)
    fu = u - iu
    fv = v - iv

    # 2x2 twill pattern: diagonal warp vs weft
    is_warp = ((iu + iv) % 4) < 2
    strand_warp = np.sin(fu * math.pi) * (0.75 + 0.25 * np.sin(fv * math.pi))
    strand_weft = np.sin(fv * math.pi) * (0.75 + 0.25 * np.sin(fu * math.pi))
    height = np.where(is_warp, strand_warp, strand_weft)

    # Distinct specular sheen difference between warp and weft strands
    base = np.where(is_warp, 26.0 + 28.0 * strand_warp, 18.0 + 20.0 * strand_weft)
    rgb = np.stack([base, base * 1.02, base * 1.06], axis=-1)
    albedo = Image.fromarray(np.clip(rgb, 0, 255).astype(np.uint8), mode="RGB")
    nrm = height_to_normal(height * 255.0, strength=3.2)

    smooth = np.where(is_warp, 165.0 + 55.0 * strand_warp, 115.0 + 45.0 * strand_weft)
    metal = np.full((S, S), 68, dtype=np.uint8)
    mg = np.stack([metal, metal, metal, np.clip(smooth, 0, 255).astype(np.uint8)], axis=-1)

    albedo.save(os.path.join(REAL_TEX_DIR, "Tex_F1_Carbon_Albedo.png"))
    nrm.save(os.path.join(REAL_TEX_DIR, "Tex_F1_Carbon_Normal.png"))
    Image.fromarray(mg, mode="RGBA").save(os.path.join(REAL_TEX_DIR, "Tex_F1_Carbon_MetallicGloss.png"))
    print("  -> Saved Tex_F1_Carbon_{Albedo,Normal,MetallicGloss}.png")


# ---------------------------------------------------------------------------
# 7. Cross-Drilled Carbon-Ceramic Brake Disc (512x512)
# ---------------------------------------------------------------------------
def build_f1_brake_disc():
    S = 512
    c = S // 2
    yy, xx = np.mgrid[0:S, 0:S].astype(np.float32)
    dx = (xx - c) / c
    dy = (yy - c) / c
    r = np.sqrt(dx * dx + dy * dy)
    theta = np.arctan2(dy, dx)

    # Radial lathe scoring on steel-carbon rotor ring
    scoring = 0.5 + 0.5 * np.sin(r * 220.0)
    rotor_mask = (r >= 0.42) & (r <= 0.94)
    val = np.where(rotor_mask, 118.0 + 36.0 * scoring, 38.0)
    rgb = np.stack([val, val * 0.98, val * 0.95], axis=-1).astype(np.float32)
    hgt = np.where(rotor_mask, 165.0 + 18.0 * scoring, 90.0).astype(np.float32)

    # Hat bolts
    for b in range(8):
        ang = b * (2.0 * math.pi / 8.0)
        bx, by = 0.30 * math.cos(ang), 0.30 * math.sin(ang)
        d = np.sqrt((dx - bx) ** 2 + (dy - by) ** 2)
        rgb[d < 0.045] = [180, 182, 186]
        hgt[d < 0.045] = 225.0

    # Curved cross-drilled cooling hole rows
    for k in range(18):
        base_ang = k * (2.0 * math.pi / 18.0)
        for j in range(4):
            rad = 0.50 + j * 0.115
            ang = base_ang + j * 0.08
            hx, hy = rad * math.cos(ang), rad * math.sin(ang)
            d = np.sqrt((dx - hx) ** 2 + (dy - hy) ** 2)
            hole = d < 0.022
            rgb[hole] = [14, 14, 16]
            hgt[hole] = 20.0

    Image.fromarray(np.clip(rgb, 0, 255).astype(np.uint8), mode="RGB").save(
        os.path.join(REAL_TEX_DIR, "Tex_F1_BrakeDisc_Albedo.png")
    )
    height_to_normal(hgt, strength=3.4).save(
        os.path.join(REAL_TEX_DIR, "Tex_F1_BrakeDisc_Normal.png")
    )
    print("  -> Saved Tex_F1_BrakeDisc_{Albedo,Normal}.png")


if __name__ == "__main__":
    save_polyhaven_textures()
    build_leaf_broadleaf()
    build_leaf_cypress()
    build_leaf_palm()
    build_leaf_bougainvillea()
    build_f1_tire_sidewall()
    build_f1_carbon()
    build_f1_brake_disc()
    print("[DONE] All Poly Haven + botanical + F1 car textures built.")
