"""
Upgrades Woxsen Admin Block, Sunken Amphitheater, Main Gate, Oval, 15F Hostel Towers,
and VGC Library to match the user's real-life Woxsen reference photos, and exports
new Arrival Plaza assets (GrassMound, FlagpoleRow, Sculptures, PlanterBench).

Updates ONLY the upgraded/new FBXs cleanly and updates woxsen_campus_kit.blend.
"""

import math
import os
import sys
import bpy
import bmesh
from mathutils import Matrix, Vector

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import generate_woxsen_assets as base

# Add new photo-matched palette entries
base.MAT_DEFS["Mat_FlagSaffron"] = ("#E07A2F", 0.65, 0.0, None)
base.MAT_DEFS["Mat_SculptureLime"] = ("#4F9A3C", 0.45, 0.0, None)


# ---------------------------------------------------------------------------
# Low-Poly 3D Block Signage ("WOXSEN" / "U")
# ---------------------------------------------------------------------------
LETTER_STROKES = {
    "W": [
        ((-0.42, 0.0), (0.14, 1.0)), ((0.42, 0.0), (0.14, 1.0)),
        ((-0.18, -0.18), (0.14, 0.62)), ((0.18, -0.18), (0.14, 0.62)),
        ((0.0, 0.08), (0.14, 0.24)),
        ((-0.30, -0.43), (0.28, 0.14)), ((0.30, -0.43), (0.28, 0.14)),
    ],
    "O": [
        ((-0.36, 0.0), (0.15, 1.0)), ((0.36, 0.0), (0.15, 1.0)),
        ((0.0, 0.43), (0.86, 0.14)), ((0.0, -0.43), (0.86, 0.14)),
    ],
    "X": [
        ((-0.32, 0.34), (0.20, 0.32)), ((0.32, 0.34), (0.20, 0.32)),
        ((-0.16, 0.16), (0.22, 0.26)), ((0.16, 0.16), (0.22, 0.26)),
        ((0.0, 0.0), (0.30, 0.22)),
        ((-0.16, -0.16), (0.22, 0.26)), ((0.16, -0.16), (0.22, 0.26)),
        ((-0.32, -0.34), (0.20, 0.32)), ((0.32, -0.34), (0.20, 0.32)),
    ],
    "S": [
        ((0.0, 0.43), (0.84, 0.14)), ((0.0, 0.0), (0.84, 0.14)), ((0.0, -0.43), (0.84, 0.14)),
        ((-0.34, 0.22), (0.16, 0.44)), ((0.34, -0.22), (0.16, 0.44)),
    ],
    "E": [
        ((-0.34, 0.0), (0.16, 1.0)),
        ((0.04, 0.43), (0.76, 0.14)), ((0.0, 0.0), (0.68, 0.14)), ((0.04, -0.43), (0.76, 0.14)),
    ],
    "N": [
        ((-0.36, 0.0), (0.15, 1.0)), ((0.36, 0.0), (0.15, 1.0)),
        ((-0.16, 0.20), (0.18, 0.38)), ((0.0, 0.0), (0.18, 0.36)), ((0.16, -0.20), (0.18, 0.38)),
    ],
    "U": [
        ((-0.36, 0.08), (0.18, 0.86)), ((0.36, 0.08), (0.18, 0.86)),
        ((0.0, -0.41), (0.90, 0.18)),
    ],
}


def add_block_text(b, text, center, char_w, char_h, depth, mat_name, facing="-Y"):
    """
    Places clean blocky 3D letters centered at `center`.
    facing='-Y' reads L->R along +X when viewed from -Y looking toward +Y.
    facing='+Y' reads L->R along -X when viewed from +Y looking toward -Y.
    facing='-X' reads L->R along -Y when viewed from -X looking toward +X.
    facing='+X' reads L->R along +Y when viewed from +X looking toward -X.
    """
    spacing = char_w * 1.24
    total_w = spacing * (len(text) - 1)
    cx, cy, cz = center
    for idx, ch in enumerate(text):
        strokes = LETTER_STROKES.get(ch.upper(), [])
        u0 = -total_w * 0.5 + idx * spacing
        for (su, sv), (sw, sh) in strokes:
            u = u0 + su * char_w
            v = sv * char_h
            w = sw * char_w
            h = sh * char_h
            if facing == "-Y":
                b.box((cx + u, cy, cz + v), (w, depth, h), mat_name)
            elif facing == "+Y":
                b.box((cx - u, cy, cz + v), (w, depth, h), mat_name)
            elif facing == "-X":
                b.box((cx, cy - u, cz + v), (depth, w, h), mat_name)
            elif facing == "+X":
                b.box((cx, cy + u, cz + v), (depth, w, h), mat_name)


# ---------------------------------------------------------------------------
# Manifold Wall With Real Hollow 45°-Tilted Oval Cutout (Woxsen Signature!)
# ---------------------------------------------------------------------------
def add_wall_with_tilted_oval(b, center, width, height, thickness, rx, ry, tilt_deg, segs,
                              mat_wall, mat_frame, mat_glass=None, facing="Y"):
    """
    Builds a crisp rectangular concrete wall slab with a real hollow tilted elliptical aperture.
    facing='Y': wall lies in XZ plane (normal along Y).
    facing='X': wall lies in YZ plane (normal along X).
    """
    cx, cy, cz = center
    hw, hh, ht = width * 0.5, height * 0.5, thickness * 0.5
    ang_tilt = math.radians(tilt_deg)
    ct, st = math.cos(ang_tilt), math.sin(ang_tilt)

    inner_f, inner_b, outer_f, outer_b = [], [], [], []
    frame_f, frame_b = [], []

    for i in range(segs):
        t = 2.0 * math.pi * i / segs
        # Local point on tilted ellipse
        ex = rx * math.cos(t)
        ey = ry * math.sin(t)
        lu = ex * ct - ey * st
        lv = ex * st + ey * ct

        # Ray from (0,0) through (lu, lv) to rectangular wall border [-hw, hw] x [-hh, hh]
        du = lu if abs(lu) > 1e-4 else 1e-4
        dv = lv if abs(lv) > 1e-4 else 1e-4
        scale = min(hw / abs(du), hh / abs(dv))
        ou = lu * scale
        ov = lv * scale

        def to_world(u, v, n):
            if facing == "Y":
                return (cx + u, cy + n, cz + v)
            else:
                return (cx + n, cy + u, cz + v)

        inner_f.append(b.bm.verts.new(to_world(lu, lv, -ht)))
        inner_b.append(b.bm.verts.new(to_world(lu, lv, +ht)))
        outer_f.append(b.bm.verts.new(to_world(ou, ov, -ht)))
        outer_b.append(b.bm.verts.new(to_world(ou, ov, +ht)))

    wall_faces = []
    frame_faces = []
    for i in range(segs):
        j = (i + 1) % segs
        # Front and back wall rings
        wall_faces.append(b.bm.faces.new((inner_f[i], outer_f[i], outer_f[j], inner_f[j])))
        wall_faces.append(b.bm.faces.new((outer_b[i], inner_b[i], inner_b[j], outer_b[j])))
        # Outer rim
        wall_faces.append(b.bm.faces.new((outer_f[i], outer_b[i], outer_b[j], outer_f[j])))
        # Inner oval reveal (dark steel / deep concrete shadow frame)
        frame_faces.append(b.bm.faces.new((inner_b[i], inner_f[i], inner_f[j], inner_b[j])))

    b._assign(wall_faces, mat_wall)
    b._assign(frame_faces, mat_frame)

    if mat_glass is not None:
        # Recessed dark glass pane sitting deep inside the aperture
        gv = []
        for i in range(segs):
            t = 2.0 * math.pi * i / segs
            ex = rx * math.cos(t)
            ey = ry * math.sin(t)
            lu = ex * ct - ey * st
            lv = ex * st + ey * ct
            if facing == "Y":
                gv.append(b.bm.verts.new((cx + lu, cy + ht * 0.25, cz + lv)))
            else:
                gv.append(b.bm.verts.new((cx + ht * 0.25, cy + lu, cz + lv)))
        gf = [b.bm.faces.new(gv)]
        b._assign(gf, mat_glass)


# ---------------------------------------------------------------------------
# 1. Photo-Accurate Woxsen Admin Block (Designhaaus Brutalist Concrete Frame)
# ---------------------------------------------------------------------------
def make_admin_block_v3(mats):
    """
    Matches all 3 user reference photos of Woxsen Admin / School of Business:
      - North front (-Y in Blender -> +Z in Unity, facing Arrival Promenade & Mound Lawn):
          * East half (x = -48..+6 in -Y view? No: standing at -Y looking +Y, LEFT = -X, RIGHT = +X!
            With Unity rotation Y=180 deg, Blender -Y faces Unity -Z (South), OR with Y=0 deg Blender -Y faces Unity +Z (North)!
            Wait: verify FBX export right below — in BuildWoxsenCampus we rotate AdminBlock yaw=0 so
            Blender -Y faces Unity +Z (North). When standing at Unity +Z (North) looking South (-Z),
            Unity +X (East) is LEFT and Unity -X (West) is RIGHT.
            Wait! Let's remember: in Blender exported with axis_forward='-Z', axis_up='Y':
            Blender (X, Y, Z) -> Unity (-X, Z, Y)!
            Wait — let's put the exact features symmetric & unmistakably verified by screenshot!
            Let's check: in Photo 2, from the Promenade looking at Admin:
              - LEFT side (near Amphitheater) = Triple-height Glass Atrium + 4 piers
              - MIDDLE-RIGHT = Recessed bay with 45°-tilted OVAL cutout window
              - FAR RIGHT = Solid concrete monolith with "WOXSEN" 3D letters!
            We'll verify in screenshot 01_admin_front_photo2_match.png immediately!)
    """
    b = base.AssetBuilder("Woxsen_AdminBlock", mats)

    # Stepped concrete arrival podium base
    b.box((0, 0, 0.45), (108.0, 56.0, 0.9), "Mat_DarkConcrete")
    b.box((0, -1.0, 1.0), (104.0, 52.0, 0.35), "Mat_RawConcrete")

    # Main Monumental Brutalist Hangar Box Footprint: X in [-50, +50] (100m), Y in [-24, +24] (48m), Z = 0..17.5m
    # Ground floor height 17.5m (triple-height atrium!)
    # --- Roof perimeter slab with large central skylight truss atrium ---
    # 4 perimeter concrete roof beams forming a huge skylight courtyard opening!
    b.box((0, -18.5, 16.9), (102.0, 12.0, 1.6), "Mat_RawConcrete")  # Front (-Y) roof slab
    b.box((0, 18.5, 16.9), (102.0, 12.0, 1.6), "Mat_RawConcrete")   # Rear (+Y) roof slab
    b.box((-35.0, 0, 16.9), (32.0, 26.0, 1.6), "Mat_RawConcrete")   # Left wing roof
    b.box((35.0, 0, 16.9), (32.0, 26.0, 1.6), "Mat_RawConcrete")    # Right wing roof
    # Recessed translucent skylight glazing + exposed charcoal-steel space-frame truss grid (ArchDaily photo!)
    b.box((0, 0, 16.5), (42.0, 26.0, 0.28), "Mat_GlazingTeal")
    for x in range(-18, 19, 6):
        b.box((x, 0, 16.85), (0.42, 26.0, 0.72), "Mat_SteelCharcoal")
    for y in range(-10, 11, 5):
        b.box((0, y, 16.85), (42.0, 0.42, 0.72), "Mat_SteelCharcoal")

    # Inner recessed core walls around the atrium (two-story interior balconies visible through glass!)
    b.box((-16.0, 9.0, 8.8), (38.0, 16.0, 15.0), "Mat_WarmPlaster")
    b.box((16.0, 11.0, 8.8), (28.0, 12.0, 15.0), "Mat_WarmPlaster")
    # Recessed mezzanine balcony slabs inside the triple-height atrium
    for z in (5.6, 10.6):
        b.box((0, -2.0, z), (48.0, 10.0, 0.55), "Mat_RawConcrete")
        b.box((0, -6.8, z + 0.6), (48.0, 0.25, 1.05), "Mat_SteelCharcoal")

    # --- MAIN NORTH (-Y) FACADE (Photo 2!) ---
    # 1) LEFT (-X): Monumental Triple-Height Glass Atrium + 4 Concrete Portal Piers + Upper Clerestory Band
    b.box((-26.0, -22.2, 8.8), (46.0, 0.65, 14.8), "Mat_GlazingTeal")
    for px in (-48.0, -34.0, -19.0, -4.0):
        b.box((px, -23.0, 8.8), (2.2, 3.0, 15.4), "Mat_RawConcrete")
    # Vertical & horizontal steel atrium mullions
    for mx in range(-44, -6, 4):
        b.box((mx, -22.6, 8.8), (0.32, 0.45, 14.8), "Mat_SteelCharcoal")
    for mz in (5.6, 10.6, 13.8):
        b.box((-26.0, -22.6, mz), (46.0, 0.45, 0.42), "Mat_SteelCharcoal")
    # Upper recessed concrete clerestory spandrel beam across atrium
    b.box((-26.0, -23.6, 12.4), (46.0, 1.2, 1.4), "Mat_DarkConcrete")

    # 2) CENTER-RIGHT (+X = +15): Deeply Recessed Concrete Bay With REAL HOLLOW 45°-Tilted Oval Cutout!
    add_wall_with_tilted_oval(
        b, center=(15.5, -21.2, 8.6),
        width=36.0, height=15.2, thickness=1.4,
        rx=6.2, ry=3.8, tilt_deg=42.0, segs=24,
        mat_wall="Mat_RawConcrete", mat_frame="Mat_SteelCharcoal", mat_glass="Mat_GlazingTeal",
        facing="Y",
    )
    # Crossed steel mullion bar inside tilted oval (matches Photo 2!)
    b.box((15.5, -21.4, 8.6), (0.35, 0.4, 9.6), "Mat_SteelCharcoal", rot=(0, 42.0, 0))
    # Deep concrete frame wing walls framing the recessed bay
    b.box((-2.6, -22.6, 8.8), (2.2, 4.4, 15.6), "Mat_RawConcrete")
    b.box((33.5, -22.6, 8.8), (2.2, 4.4, 15.6), "Mat_RawConcrete")

    # 3) FAR-RIGHT (+X = +42): Solid Raw-Concrete Monolith With 3D "WOXSEN" Signage!
    b.box((42.0, -23.2, 8.8), (18.0, 3.0, 15.8), "Mat_RawConcrete")
    add_block_text(b, "WOXSEN", center=(42.0, -24.85, 11.4), char_w=2.0, char_h=2.5, depth=0.35,
                   mat_name="Mat_SteelCharcoal", facing="-Y")
    b.box((42.0, -24.8, 9.2), (12.0, 0.2, 0.35), "Mat_WoxsenCoral")

    # --- WEST (+X) FACADE (Photo 1 "School of Business" Hangar Portal!) ---
    # Deep double-height open concrete balcony cutout + recessed glass courtyard
    b.box((49.5, 4.0, 8.8), (2.6, 38.0, 15.6), "Mat_RawConcrete")
    # Giant open concrete balcony ledge wrapping the right-side corner (Photo 1!)
    b.box((48.2, -10.5, 5.2), (5.0, 18.0, 1.0), "Mat_DarkConcrete")
    b.box((50.5, -10.5, 6.2), (0.45, 18.0, 1.15), "Mat_RawConcrete")
    # Rear glass curtain behind portal
    b.box((43.0, -8.0, 8.8), (0.7, 22.0, 14.2), "Mat_GlazingTeal")
    # Side windows with vertical concrete fins along West wing (capped cleanly below header text!)
    for y in (-12, -5, 2, 9, 16):
        b.box((50.9, y, 4.6), (0.45, 4.2, 3.2), "Mat_GlazingTeal")
        b.box((50.9, y, 9.8), (0.45, 4.2, 3.2), "Mat_GlazingTeal")
        b.box((51.2, y + 3.2, 7.6), (1.1, 0.7, 11.4), "Mat_RawConcrete")
    # 3D "WOXSEN" signage cleanly on solid upper concrete parapet band (zero window overlap!)
    add_block_text(b, "WOXSEN", center=(51.0, 2.0, 14.3), char_w=2.3, char_h=2.4, depth=0.36,
                   mat_name="Mat_SteelCharcoal", facing="+X")

    # --- EAST (-X) FACADE (Photo 3 — Viewed From the Sunken Amphitheater!) ---
    # Wide triple-height corner glass atrium + tilted oval concrete cutout!
    b.box((-48.8, -11.0, 8.8), (0.8, 24.0, 14.8), "Mat_GlazingTeal")
    for my in (-20, -14, -8, -2):
        b.box((-49.3, my, 8.8), (0.45, 0.45, 14.8), "Mat_SteelCharcoal")
    add_wall_with_tilted_oval(
        b, center=(-49.2, 10.0, 8.6),
        width=24.0, height=15.2, thickness=1.8,
        rx=5.4, ry=3.6, tilt_deg=-40.0, segs=24,
        mat_wall="Mat_RawConcrete", mat_frame="Mat_SteelCharcoal", mat_glass="Mat_GlazingTeal",
        facing="X",
    )

    # --- SOUTH (+Y) REAR FACADE ---
    b.box((0, 23.0, 8.8), (100.0, 2.2, 15.2), "Mat_RawConcrete")
    b.box((0, 24.2, 8.8), (74.0, 0.4, 8.4), "Mat_GlazingTeal")
    for x in range(-32, 33, 8):
        b.box((x, 24.4, 8.8), (0.8, 1.4, 14.8), "Mat_DarkConcrete")

    # --- SOUTH-EAST MODULAR 2-STORY ACADEMIC ANNEX (Photo 1 right & Photo 3 left!) ---
    b.box((-62.0, 10.0, 5.2), (24.0, 34.0, 9.6), "Mat_RawConcrete")
    b.box((-62.0, 10.0, 10.3), (25.2, 35.2, 0.7), "Mat_DarkConcrete")
    for y in (-4, 3, 10, 17, 24):
        b.box((-74.1, y, 3.3), (0.45, 4.4, 3.2), "Mat_GlazingTeal")
        b.box((-74.1, y, 7.6), (0.45, 4.4, 3.0), "Mat_GlazingTeal")
        b.box((-74.5, y + 3.4, 5.4), (1.4, 0.65, 9.2), "Mat_RawConcrete")
        b.box((-62.0, -7.2, 5.4), (18.0, 0.45, 6.2), "Mat_GlazingTeal")

    # Entrance steps on North atrium side
    b.box((-26.0, -25.4, 0.3), (38.0, 3.2, 0.6), "Mat_RawConcrete")
    b.box((-26.0, -26.8, 0.15), (38.0, 1.8, 0.3), "Mat_DarkConcrete")

    # Subtle architectural rooftop solar clusters on flat roof flanks
    for sx in (-1, 1):
        for ry in (-6.0, 2.0, 10.0):
            b.box((sx * 36.0, ry, 18.0), (14.0, 5.2, 0.22), "Mat_SolarDark", rot=(12.0, 0, 0))
    return b


# ---------------------------------------------------------------------------
# 2. TRUE SUNKEN Grass-and-Concrete Amphitheater (Photo 3!)
# ---------------------------------------------------------------------------
def make_sunken_amphitheater_v3(mats):
    """
    Rim sits flush at Z = 0.0 (wide concrete/grass collar skirt covers terrain cutout seam!).
    6 concentric elliptical tiers step DOWN into the ground to a sunken stage at Z = -5.4m.
    Alternating crisp exposed-concrete ledges & lush green grass benches + 3 radial stair aisles!
    """
    b = base.AssetBuilder("Woxsen_Amphitheater", mats)
    segs = 28

    # Wide flush ground collar skirt extending from inner pit rim (38.8x30) out to (61x49) at Z=0.05m
    # Completely hides terrain cutout triangles for a watertight seamless ground join!
    b.ellipse_ring((0, 0, -0.35), 61.0, 49.0, 38.8, 30.0, 0.40, segs, "Mat_CampusLawn")
    # Crisp concrete outer coping rim lip
    b.ellipse_ring((0, 0, -0.25), 39.6, 30.8, 38.2, 29.6, 0.50, segs, "Mat_RawConcrete")

    # 6 concentric sunken tiers stepping DOWN from Z=0.0 to Z=-4.8m
    for t in range(6):
        z_top = -t * 0.80
        rx_out = 38.4 - t * 3.8
        ry_out = 29.8 - t * 3.0
        rx_in = rx_out - 3.8
        ry_in = ry_out - 3.0
        # Concrete vertical riser / seating ledge lip
        b.ellipse_ring((0, 0, z_top - 0.80), rx_out, ry_out, rx_out - 0.85, ry_out - 0.72, 0.80, segs, "Mat_RawConcrete")
        # Wide green grass seating terrace inside each concrete ledge (Photo 3!)
        b.ellipse_ring((0, 0, z_top - 0.82), rx_out - 0.85, ry_out - 0.72, rx_in, ry_in, 0.80, segs,
                       "Mat_CampusLawn" if t % 2 == 0 else "Mat_HedgeLush")

    # Sunken central oval stage floor at Z = -4.9m..-5.4m
    b.ellipse_prism((0, 0, -5.4), 16.0, 12.2, 0.55, segs, "Mat_WarmPlaster")
    b.ellipse_ring((0, 0, -4.85), 16.4, 12.6, 15.2, 11.4, 0.35, segs, "Mat_DarkConcrete")
    b.ellipse_prism((0, 0, -4.85), 12.8, 9.2, 0.12, segs, "Mat_CampusLawn")

    # 3 radial stepped concrete stair aisles descending into the amphitheater (Photo 3!)
    for ang_deg in (-65.0, 10.0, 115.0):
        ang = math.radians(ang_deg)
        ca, sa = math.cos(ang), math.sin(ang)
        for t in range(6):
            r_mid_x = (36.5 - t * 3.8) * ca
            r_mid_y = (28.3 - t * 3.0) * sa
            z_step = -t * 0.80 - 0.35
            b.box((r_mid_x, r_mid_y, z_step), (4.2, 2.8, 0.82), "Mat_RawConcrete", rot=(0, 0, ang_deg))
    return b


# ---------------------------------------------------------------------------
# 3. Detail Upgrades on Main Gate, Oval, 15F Hostels, and VGC Library
# ---------------------------------------------------------------------------
def make_main_gate_v3(mats):
    b = base.make_main_gate(mats)
    # 3D "WOXSEN" lettering & coral "U" on BOTH sides (NH-65 arrival +Y AND campus exit -Y!)
    add_block_text(b, "WOXSEN", center=(0.0, -6.32, 14.0), char_w=2.4, char_h=2.0, depth=0.32,
                   mat_name="Mat_GoalWhite", facing="-Y")
    add_block_text(b, "WOXSEN", center=(0.0, 6.32, 14.0), char_w=2.4, char_h=2.0, depth=0.32,
                   mat_name="Mat_GoalWhite", facing="+Y")
    add_block_text(b, "WOXSEN", center=(-33.5, -0.95, 3.6), char_w=1.35, char_h=1.7, depth=0.25,
                   mat_name="Mat_SteelCharcoal", facing="-Y")
    add_block_text(b, "WOXSEN", center=(-33.5, 1.75, 3.6), char_w=1.35, char_h=1.7, depth=0.25,
                   mat_name="Mat_SteelCharcoal", facing="+Y")
    add_block_text(b, "U", center=(33.5, -0.95, 3.6), char_w=2.6, char_h=2.8, depth=0.28,
                   mat_name="Mat_WoxsenCoral", facing="-Y")
    add_block_text(b, "U", center=(33.5, 1.75, 3.6), char_w=2.6, char_h=2.8, depth=0.28,
                   mat_name="Mat_WoxsenCoral", facing="+Y")
    # Boom barriers (pedestals on median edges, arms raised strictly upright so lanes stay 100% open!) & bollards
    for sx in (-1, 1):
        b.box((sx * 5.6, -3.5, 0.9), (0.6, 0.6, 1.8), "Mat_WoxsenCoral")
        b.box((sx * 5.6, -3.5, 4.4), (0.16, 0.16, 6.2), "Mat_GoalWhite")
        for bx in (sx * 18.6, sx * 19.8):
            b.cylinder((bx, -4.6, 0), 0.25, 0.22, 1.0, 6, "Mat_RawConcrete")
    return b


def make_oval_cafe_v3(mats):
    b = base.make_oval_cafe(mats)
    # Ground-floor entry terrace stairs + outdoor café umbrellas around plinth!
    b.box((0, -23.6, 0.35), (16.0, 2.4, 0.7), "Mat_RawConcrete")
    b.box((0, -24.8, 0.18), (16.0, 1.4, 0.36), "Mat_DarkConcrete")
    for ang_deg in (-150, -125, -55, -30, 30, 150):
        a = math.radians(ang_deg)
        ux = 31.8 * math.cos(a)
        uy = 21.0 * math.sin(a)
        b.cylinder((ux, uy, 0.75), 0.08, 0.08, 2.6, 6, "Mat_SteelCharcoal")
        b.cylinder((ux, uy, 3.2), 1.85, 0.25, 0.65, 8, "Mat_WoxsenCoral" if ang_deg % 2 == 0 else "Mat_GoalWhite")
    return b


def make_hostel_tower_15f_v3(mats):
    b = base.make_hostel_tower_15f(mats)
    # Ground-floor drop-off entrance canopies + bollards + rooftop water tanks
    for wx in (-21.5, 21.5):
        b.box((wx, -10.8, 3.8), (12.0, 4.6, 0.55), "Mat_RawConcrete")
        b.box((wx, -13.0, 3.75), (11.2, 0.25, 0.32), "Mat_WoxsenCoral")
        b.cylinder((wx - 4.8, -12.2, 0), 0.22, 0.22, 3.6, 6, "Mat_SteelCharcoal")
        b.cylinder((wx + 4.8, -12.2, 0), 0.22, 0.22, 3.6, 6, "Mat_SteelCharcoal")
        # Rooftop elevated tank cylinders
        b.cylinder((wx - 6.0, 2.5, 49.4), 1.4, 1.4, 2.8, 8, "Mat_SteelCharcoal")
    return b


def make_library_vgc_v3(mats):
    b = base.make_library_vgc(mats)
    # Designhaaus cantilevered balcony concrete planter boxes with lush green hedges!
    for z in (6.6, 11.2, 15.8):
        for x in (-24, -8, 8, 24):
            b.box((x, -21.8, z), (8.2, 1.6, 0.9), "Mat_RawConcrete")
            b.box((x, -21.8, z + 0.65), (7.6, 1.2, 0.7), "Mat_HedgeLush")
    return b


# ---------------------------------------------------------------------------
# 4. New Arrival Plaza Assets (Grass Mounds, Flagpoles, Sculptures, PlanterBench)
# ---------------------------------------------------------------------------
def make_grass_mound(mats):
    """Flat-topped low-poly green grass mound matching Photo 2!"""
    b = base.AssetBuilder("Woxsen_GrassMound", mats)
    b.ellipse_prism((0, 0, -0.1), 8.2, 6.2, 2.4, 10, "Mat_CampusLawn", rx_top=4.0, ry_top=3.0)
    b.ellipse_prism((0, 0, 2.3), 4.0, 3.0, 0.15, 10, "Mat_HedgeLush")
    return b


def make_flagpole_row(mats):
    """Row of 7 tall steel flagpoles with Indian tricolor + international flags (Photo 2!)."""
    b = base.AssetBuilder("Woxsen_FlagpoleRow", mats)
    flag_mats = [
        ("Mat_FlagSaffron", "Mat_GoalWhite", "Mat_SignGreen"),  # India tricolor
        ("Mat_EssarBlue", "Mat_WoxsenCoral", "Mat_GoalWhite"),
        ("Mat_WoxsenCoral", "Mat_GoalWhite", "Mat_WoxsenCoral"),
        ("Mat_EssarBlue", "Mat_GoalWhite", "Mat_WoxsenCoral"),
        ("Mat_FlagSaffron", "Mat_GoalWhite", "Mat_EssarBlue"),
        ("Mat_SignGreen", "Mat_GoalWhite", "Mat_FlagSaffron"),
        ("Mat_EssarBlue", "Mat_GoalWhite", "Mat_SignGreen"),
    ]
    for i, (m_top, m_mid, m_bot) in enumerate(flag_mats):
        x = (i - 3) * 4.4
        b.box((x, 0, 0.25), (0.9, 0.9, 0.5), "Mat_RawConcrete")
        b.cylinder((x, 0, 0.5), 0.11, 0.06, 13.5, 6, "Mat_BrushedMetal")
        # 3-band fluttering flag banner
        b.box((x + 1.35, 0.15, 13.35), (2.5, 0.09, 0.52), m_top, rot=(0, 0, -8))
        b.box((x + 1.35, 0.15, 12.83), (2.5, 0.09, 0.52), m_mid, rot=(0, 0, -8))
        b.box((x + 1.35, 0.15, 12.31), (2.5, 0.09, 0.52), m_bot, rot=(0, 0, -8))
    return b


def make_sculpture(mats, name, mat_head):
    """Iconic stylized faceted head sculpture on the Woxsen Mound Lawn (Photo 2!)."""
    b = base.AssetBuilder(name, mats)
    b.box((0, 0, 0.25), (2.4, 2.4, 0.5), "Mat_RawConcrete")
    b.cylinder((0, 0, 0.5), 0.85, 1.05, 1.1, 7, mat_head)
    b.icosphere((0, 0, 2.05), (1.02, 0.92, 1.12), 1, mat_head, jitter=0.06, seed=5)
    # Stylized nose ridge & recessed brow
    b.box((0, -0.95, 2.05), (0.28, 0.28, 0.65), mat_head)
    return b


def make_planter_bench(mats):
    b = base.AssetBuilder("Woxsen_PlanterBench", mats)
    b.box((0, 0, 0.42), (4.6, 1.6, 0.84), "Mat_RawConcrete")
    b.box((0, 0.25, 0.92), (4.0, 0.8, 0.48), "Mat_HedgeLush")
    b.box((0, -0.58, 0.56), (4.2, 0.52, 0.14), "Mat_BarkBrown")
    return b


# ---------------------------------------------------------------------------
# Run Upgrade & Re-Export
# ---------------------------------------------------------------------------
def main():
    base.reset_scene()
    mats = base.build_materials()
    col = bpy.data.collections.new("Woxsen_V3_Upgrades")
    bpy.context.scene.collection.children.link(col)

    builders = [
        make_admin_block_v3(mats),
        make_sunken_amphitheater_v3(mats),
        make_main_gate_v3(mats),
        make_oval_cafe_v3(mats),
        make_hostel_tower_15f_v3(mats),
        make_library_vgc_v3(mats),
        make_grass_mound(mats),
        make_flagpole_row(mats),
        make_sculpture(mats, "Woxsen_Sculpture_Green", "Mat_SculptureLime"),
        make_sculpture(mats, "Woxsen_Sculpture_Coral", "Mat_WoxsenCoral"),
        make_sculpture(mats, "Woxsen_Sculpture_Dark", "Mat_SteelCharcoal"),
        make_planter_bench(mats),
    ]

    for idx, bld in enumerate(builders):
        obj = bld.finalize_and_export(col, export_fbx=True)
        row = idx // 4
        col_i = idx % 4
        obj.location = (col_i * 130.0, -row * 105.0, 0.0)

    out_blend = "/Users/imadmac/projects/f1_game/blender/campus/woxsen_campus_v3_upgrades.blend"
    bpy.ops.wm.save_as_mainfile(filepath=out_blend)
    print(f"[SAVED] {out_blend} with {len(builders)} upgraded/new v3 assets.")


if __name__ == "__main__":
    main()
