"""
Fetches CC0 architectural PBR textures from Poly Haven and generates crisp
curtain-wall glass, solar panel, and Hyderabad skyscraper facade PBR atlases
for WoxsenF1 (Unity 6 URP).

Outputs:
  Updated Poly Haven textures in Assets/_Project/Art/GeneratedTextures/:
    - Tex_Concrete_{Albedo,Normal,Roughness,AO}.png     (512x512, from brushed_concrete)
    - Tex_BrushedMetal_{Albedo,Normal,Roughness,AO}.png (512x512, from metal_plate_02, metallic=0.78)

  New realistic architectural textures in Assets/_Project/Art/Textures/Realistic/:
    - Tex_WarmPlaster_{Albedo,Normal,MetallicGloss,AO}.png     (512x512, from white_stucco_02)
    - Tex_PrecastFacade_{Albedo,Normal,MetallicGloss,AO}.png   (512x512, from concrete_tile_facade)
    - Tex_Granite_{Albedo,Normal,MetallicGloss,AO}.png         (512x512, from granite_wall)
    - Tex_GlassCurtainWall_{Albedo,Normal,MetallicGloss}.png   (1024x1024, campus mullion glass)
    - Tex_SolarPanel_{Albedo,Normal,MetallicGloss}.png         (512x512, monocrystalline PV cells)
    - Tex_HydGlassBlue_{Albedo,Normal,MetallicGloss}.png       (1024x1024, HITEC City silver-blue glass)
    - Tex_HydGlassGold_{Albedo,Normal,MetallicGloss}.png       (1024x1024, Financial District bronze-gold glass)
    - Tex_HydResidentialFacade_{Albedo,Normal,MetallicGloss}.png (1024x1024, Kokapet/My Home residential)
"""

import io
import json
import math
import os
import urllib.request
import numpy as np
from PIL import Image, ImageDraw, ImageFilter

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
        rough = Image.new("L", (size, size), 190)
    if ao is None:
        ao = Image.new("L", (size, size), 235)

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


def height_to_normal(height, strength=3.5):
    h = height.astype(np.float32)
    dx = (np.roll(h, -1, axis=1) - np.roll(h, 1, axis=1)) * 0.5 * strength
    dy = (np.roll(h, -1, axis=0) - np.roll(h, 1, axis=0)) * 0.5 * strength
    nx, ny, nz = -dx, dy, np.ones_like(h)
    inv_len = 1.0 / np.maximum(np.sqrt(nx * nx + ny * ny + nz * nz), 1e-6)
    rgb = np.stack([(nx * inv_len * 0.5 + 0.5), (ny * inv_len * 0.5 + 0.5), (nz * inv_len * 0.5 + 0.5)], axis=-1)
    return Image.fromarray(np.clip(rgb * 255.0, 0, 255).astype(np.uint8), mode="RGB")


def save_polyhaven_textures():
    specs = [
        ("brushed_concrete",     512, 0.0,  GEN_TEX_DIR,  "Tex_Concrete",      "Roughness",     (1.06, 1.04, 1.00)),
        ("metal_plate_02",       512, 0.78, GEN_TEX_DIR,  "Tex_BrushedMetal",  "Roughness",     (1.05, 1.06, 1.08)),
        ("white_stucco_02",      512, 0.0,  REAL_TEX_DIR, "Tex_WarmPlaster",   "MetallicGloss", (1.03, 0.99, 0.92)),
        ("concrete_tile_facade", 512, 0.0,  REAL_TEX_DIR, "Tex_PrecastFacade", "MetallicGloss", (1.02, 1.00, 0.97)),
        ("granite_wall",         512, 0.0,  REAL_TEX_DIR, "Tex_Granite",       "MetallicGloss", (1.06, 1.04, 1.02)),
    ]
    for asset_id, sz, metal, out_dir, prefix, rgh_suf, tint in specs:
        try:
            diff, nor, mg, ao = download_polyhaven_set(asset_id, sz, metal)
            d_arr = np.clip(np.array(diff, dtype=np.float32) * np.array(tint), 0, 255).astype(np.uint8)
            Image.fromarray(d_arr).save(os.path.join(out_dir, f"{prefix}_Albedo.png"))
            nor.save(os.path.join(out_dir, f"{prefix}_Normal.png"))
            mg.save(os.path.join(out_dir, f"{prefix}_{rgh_suf}.png"))
            ao.save(os.path.join(out_dir, f"{prefix}_AO.png"))
            print(f"  -> Saved {prefix}_* ({asset_id})")
        except Exception as e:
            print(f"  [WARN] {asset_id} failed: {e}")


# ---------------------------------------------------------------------------
# Procedural High-Detail Architectural Curtain Wall Generator
# ---------------------------------------------------------------------------
def build_curtain_wall(out_prefix, rows, cols, glass_base, spandrel_col, mullion_col,
                       interior_warm, interior_cool, seed, spandrel_frac=0.22,
                       mullion_px=12, transom_px=10, glass_smooth=236, glass_metal=96,
                       lit_prob=0.14):
    S = 1024
    rng = np.random.default_rng(seed)
    rgb = np.zeros((S, S, 3), dtype=np.float32)
    hgt = np.full((S, S), 115.0, dtype=np.float32)
    smooth = np.full((S, S), glass_smooth, dtype=np.float32)
    metal = np.full((S, S), glass_metal, dtype=np.float32)

    cell_h = S / rows
    cell_w = S / cols

    yy, xx = np.mgrid[0:S, 0:S].astype(np.float32)

    # Slight sky-reflection vertical gradient per floor + subtle pane distortion
    for r in range(rows):
        y0 = int(r * cell_h)
        y1 = int((r + 1) * cell_h)
        sp_h = int(cell_h * spandrel_frac)
        for c in range(cols):
            x0 = int(c * cell_w)
            x1 = int((c + 1) * cell_w)

            # Glass pane interior region
            gy0 = y0 + sp_h
            gy1 = y1
            ph = max(1, gy1 - gy0)
            pw = max(1, x1 - x0)

            ly = np.linspace(0.0, 1.0, ph)[:, None]
            lx = np.linspace(0.0, 1.0, pw)[None, :]

            # Subtle diagonal sky reflection sheen across each glass pane
            refl = 0.88 + 0.24 * (1.0 - ly) + 0.08 * np.sin((lx * 1.4 + ly * 0.7 + rng.uniform(0, 3)) * math.pi)
            tint_var = rng.uniform(0.90, 1.12)
            pane = np.array(glass_base, dtype=np.float32)[None, None, :] * (refl[..., None] * tint_var)

            # Interior blinds / office floorplate depth
            roll = rng.random()
            if roll < lit_prob:
                # Subtle warmly lit office room interior
                glow = np.array(interior_warm, dtype=np.float32) * rng.uniform(0.65, 1.05)
                pane = pane * 0.45 + glow[None, None, :] * 0.55
            elif roll < lit_prob + 0.30:
                # Subtle lowered venetian blind stripes on upper portion
                blind_drop = rng.uniform(0.25, 0.72)
                stripes = 0.86 + 0.14 * np.sin(ly * 75.0)
                mask = (ly < blind_drop).astype(np.float32) * stripes
                pane = pane * (1.0 - mask[..., None] * 0.35) + np.array(interior_cool, dtype=np.float32)[None, None, :] * (mask[..., None] * 0.35)
            else:
                # Soft dark office interior gradient near bottom
                pane *= (0.78 + 0.26 * (1.0 - ly * 0.55))[..., None]

            rgb[gy0:gy1, x0:x1] = pane
            # Tiny pane bevel bow for realistic skyscraper shimmer
            bow = np.sin(lx * math.pi) * np.sin(ly * math.pi) * 6.0
            hgt[gy0:gy1, x0:x1] = 100.0 + bow

            # Opaque metallic floor spandrel band
            if sp_h > 0:
                sp_grad = np.linspace(0.92, 1.08, sp_h)[:, None, None]
                rgb[y0:gy0, x0:x1] = np.array(spandrel_col, dtype=np.float32)[None, None, :] * sp_grad
                hgt[y0:gy0, x0:x1] = 152.0
                smooth[y0:gy0, x0:x1] = 115.0
                metal[y0:gy0, x0:x1] = 165.0

    # Vertical anodized aluminum mullions
    hm = mullion_px // 2
    for c in range(cols + 1):
        xc = int(c * cell_w) % S
        for dx in range(-hm, hm):
            ix = (xc + dx) % S
            rgb[:, ix] = mullion_col
            hgt[:, ix] = 205.0
            smooth[:, ix] = 98.0
            metal[:, ix] = 175.0

    # Horizontal floor slab transoms + mid-window transom
    ht = transom_px // 2
    for r in range(rows + 1):
        yc = int(r * cell_h) % S
        for dy in range(-ht, ht):
            iy = (yc + dy) % S
            rgb[iy, :] = mullion_col
            hgt[iy, :] = 212.0
            smooth[iy, :] = 98.0
            metal[iy, :] = 175.0
        # Secondary sill transom below spandrel
        ys = int(r * cell_h + cell_h * spandrel_frac) % S
        for dy in range(-ht // 2, ht // 2 + 1):
            iy = (ys + dy) % S
            rgb[iy, :] = mullion_col
            hgt[iy, :] = 198.0
            smooth[iy, :] = 98.0
            metal[iy, :] = 175.0

    albedo = Image.fromarray(np.clip(rgb, 0, 255).astype(np.uint8), mode="RGB")
    nrm = height_to_normal(np.array(Image.fromarray(np.clip(hgt, 0, 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(0.8))), strength=2.8)
    mg = Image.fromarray(np.stack([
        np.clip(metal, 0, 255).astype(np.uint8),
        np.clip(metal, 0, 255).astype(np.uint8),
        np.clip(metal, 0, 255).astype(np.uint8),
        np.clip(smooth, 0, 255).astype(np.uint8),
    ], axis=-1), mode="RGBA")

    albedo.save(os.path.join(REAL_TEX_DIR, f"{out_prefix}_Albedo.png"))
    nrm.save(os.path.join(REAL_TEX_DIR, f"{out_prefix}_Normal.png"))
    mg.save(os.path.join(REAL_TEX_DIR, f"{out_prefix}_MetallicGloss.png"))
    print(f"  -> Saved {out_prefix}_{{Albedo,Normal,MetallicGloss}}.png")


# ---------------------------------------------------------------------------
# Monocrystalline Solar Panel Grid (512x512)
# ---------------------------------------------------------------------------
def build_solar_panel():
    S = 512
    rgb = np.full((S, S, 3), [14, 22, 42], dtype=np.float32)
    hgt = np.full((S, S), 118.0, dtype=np.float32)
    smooth = np.full((S, S), 228.0, dtype=np.float32)
    metal = np.full((S, S), 90.0, dtype=np.float32)

    cells_x, cells_y = 6, 10
    cw, ch = S / cells_x, S / cells_y
    yy, xx = np.mgrid[0:S, 0:S].astype(np.float32)
    # Subtle silicon crystal sheen variation
    rgb[..., 2] += 10.0 * (0.5 + 0.5 * np.sin(xx * 0.04 + yy * 0.03))
    rgb[..., 1] += 5.0 * (0.5 + 0.5 * np.cos(yy * 0.05))

    # Fine silver busbars inside each cell
    for c in range(cells_x):
        for b in (0.28, 0.72):
            bx = int((c + b) * cw)
            rgb[:, max(0, bx - 1):min(S, bx + 1)] = [148, 160, 178]
            metal[:, max(0, bx - 1):min(S, bx + 1)] = 195.0

    # White backsheet gaps between cells
    for c in range(cells_x + 1):
        xc = int(c * cw) % S
        for dx in range(-2, 3):
            ix = (xc + dx) % S
            rgb[:, ix] = [195, 202, 210]
            hgt[:, ix] = 148.0
            smooth[:, ix] = 135.0
    for r in range(cells_y + 1):
        yc = int(r * ch) % S
        for dy in range(-2, 3):
            iy = (yc + dy) % S
            rgb[iy, :] = [195, 202, 210]
            hgt[iy, :] = 148.0
            smooth[iy, :] = 135.0

    # Outer brushed aluminum frame border
    b = 14
    for sl in (slice(0, b), slice(S - b, S)):
        rgb[sl, :] = [165, 172, 180]
        rgb[:, sl] = [165, 172, 180]
        hgt[sl, :] = 225.0
        hgt[:, sl] = 225.0
        smooth[sl, :] = 155.0
        smooth[:, sl] = 155.0
        metal[sl, :] = 210.0
        metal[:, sl] = 210.0

    Image.fromarray(np.clip(rgb, 0, 255).astype(np.uint8), mode="RGB").save(os.path.join(REAL_TEX_DIR, "Tex_SolarPanel_Albedo.png"))
    height_to_normal(hgt, strength=2.6).save(os.path.join(REAL_TEX_DIR, "Tex_SolarPanel_Normal.png"))
    Image.fromarray(np.stack([
        metal.astype(np.uint8), metal.astype(np.uint8), metal.astype(np.uint8), smooth.astype(np.uint8)
    ], axis=-1), mode="RGBA").save(os.path.join(REAL_TEX_DIR, "Tex_SolarPanel_MetallicGloss.png"))
    print("  -> Saved Tex_SolarPanel_{Albedo,Normal,MetallicGloss}.png")


# ---------------------------------------------------------------------------
# Modern Hyderabad High-Rise Residential Facade (Kokapet / My Home style)
# ---------------------------------------------------------------------------
def build_hyd_residential():
    S = 1024
    rng = np.random.default_rng(909)
    rows, cols = 4, 3
    cell_h, cell_w = S / rows, S / cols
    rgb = np.full((S, S, 3), [212, 204, 190], dtype=np.float32)  # warm architectural concrete
    hgt = np.full((S, S), 192.0, dtype=np.float32)
    smooth = np.full((S, S), 62.0, dtype=np.float32)
    metal = np.full((S, S), 12.0, dtype=np.float32)

    # Subtle concrete grain
    rgb += rng.normal(0.0, 4.0, (S, S, 1))

    for r in range(rows):
        y0 = int(r * cell_h)
        y1 = int((r + 1) * cell_h)
        slab_h = int(cell_h * 0.16)
        bal_h = int(cell_h * 0.34)
        for c in range(cols):
            x0 = int(c * cell_w)
            x1 = int((c + 1) * cell_w)
            pier_w = int(cell_w * 0.09)
            wx0, wx1 = x0 + pier_w, x1 - pier_w
            wy0, wy1 = y0 + slab_h, y1 - 8

            # Dark recessed sliding glass balcony door behind railing
            lit = rng.random() < 0.22
            if lit:
                base_g = np.array([156, 132, 92], dtype=np.float32) * rng.uniform(0.85, 1.15)
            else:
                base_g = np.array([42, 62, 74], dtype=np.float32) * rng.uniform(0.88, 1.16)
            rgb[wy0:wy1, wx0:wx1] = base_g
            hgt[wy0:wy1, wx0:wx1] = 85.0
            smooth[wy0:wy1, wx0:wx1] = 225.0
            metal[wy0:wy1, wx0:wx1] = 80.0

            # Sliding door vertical mullion divider
            xm = (wx0 + wx1) // 2
            rgb[wy0:wy1, xm - 4:xm + 4] = [38, 42, 46]
            hgt[wy0:wy1, xm - 4:xm + 4] = 128.0
            smooth[wy0:wy1, xm - 4:xm + 4] = 100.0

            # Tinted glass balcony balustrade across lower portion of bay
            by0 = wy1 - bal_h
            rgb[by0:wy1, wx0:wx1] = rgb[by0:wy1, wx0:wx1] * 0.45 + np.array([98, 132, 146])[None, None, :] * 0.55
            hgt[by0:wy1, wx0:wx1] = 165.0
            smooth[by0:wy1, wx0:wx1] = 235.0
            metal[by0:wy1, wx0:wx1] = 95.0

            # Aluminum top handrail
            rgb[by0 - 5:by0 + 3, wx0:wx1] = [52, 56, 62]
            hgt[by0 - 5:by0 + 3, wx0:wx1] = 215.0
            metal[by0 - 5:by0 + 3, wx0:wx1] = 185.0
            smooth[by0 - 5:by0 + 3, wx0:wx1] = 140.0

        # Projecting white concrete floor slab band
        rgb[y0:y0 + slab_h, :] = [226, 220, 208]
        hgt[y0:y0 + slab_h, :] = 232.0
        smooth[y0:y0 + slab_h, :] = 68.0
        metal[y0:y0 + slab_h, :] = 8.0
        # Soft ambient shadow line under slab overhang
        rgb[y0 + slab_h:y0 + slab_h + 10, :] *= 0.62

    Image.fromarray(np.clip(rgb, 0, 255).astype(np.uint8), mode="RGB").save(os.path.join(REAL_TEX_DIR, "Tex_HydResidentialFacade_Albedo.png"))
    height_to_normal(hgt, strength=3.0).save(os.path.join(REAL_TEX_DIR, "Tex_HydResidentialFacade_Normal.png"))
    Image.fromarray(np.stack([
        np.clip(metal, 0, 255).astype(np.uint8),
        np.clip(metal, 0, 255).astype(np.uint8),
        np.clip(metal, 0, 255).astype(np.uint8),
        np.clip(smooth, 0, 255).astype(np.uint8),
    ], axis=-1), mode="RGBA").save(os.path.join(REAL_TEX_DIR, "Tex_HydResidentialFacade_MetallicGloss.png"))
    print("  -> Saved Tex_HydResidentialFacade_{Albedo,Normal,MetallicGloss}.png")


if __name__ == "__main__":
    save_polyhaven_textures()
    # Campus architectural curtain wall glass
    build_curtain_wall(
        "Tex_GlassCurtainWall", rows=3, cols=4,
        glass_base=(56, 102, 122), spandrel_col=(36, 48, 56), mullion_col=(32, 38, 44),
        interior_warm=(186, 158, 118), interior_cool=(136, 162, 174), seed=101,
        spandrel_frac=0.14, mullion_px=12, transom_px=10, glass_smooth=238, glass_metal=98, lit_prob=0.10,
    )
    # HITEC City silver-blue corporate glass curtain wall
    build_curtain_wall(
        "Tex_HydGlassBlue", rows=4, cols=6,
        glass_base=(72, 118, 148), spandrel_col=(48, 66, 82), mullion_col=(44, 54, 66),
        interior_warm=(208, 184, 142), interior_cool=(156, 188, 208), seed=202,
        spandrel_frac=0.22, mullion_px=10, transom_px=10, glass_smooth=242, glass_metal=128, lit_prob=0.18,
    )
    # Financial District champagne / bronze-gold corporate glass
    build_curtain_wall(
        "Tex_HydGlassGold", rows=4, cols=6,
        glass_base=(128, 108, 82), spandrel_col=(72, 62, 50), mullion_col=(48, 42, 36),
        interior_warm=(226, 192, 134), interior_cool=(182, 168, 148), seed=303,
        spandrel_frac=0.22, mullion_px=10, transom_px=10, glass_smooth=242, glass_metal=136, lit_prob=0.22,
    )
    build_solar_panel()
    build_hyd_residential()
    print("[DONE] All architectural & Hyderabad skyscraper PBR textures built.")
