"""
Adds architectural realism details (precast granite plinths, cantilevered steel-and-glass
canopies, vertical louver fins, mullion ribs, rooftop HVAC & solar banks, warm LED trims)
on top of the photo-matched v3 Woxsen hero campus buildings.

Overwrites ONLY the 5 hero FBXs in Assets/_Project/Art/Models/Campus/, preserving exact
world pivots, footprints, and 3D "WOXSEN" / "U" signage.
"""

import math
import os
import sys
import bpy

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import generate_woxsen_assets as base
import upgrade_woxsen_v3 as v3

# Register new realistic architectural materials
base.MAT_DEFS["Mat_PrecastFacade"] = ("#5C5A56", 0.72, 0.0, None)


def make_main_gate_realistic(mats):
    b = v3.make_main_gate_v3(mats)
    # Dark precast granite plinth skirts around main piers & wing walls
    for sx in (-1, 1):
        b.box((sx * 21.8, 0, 0.75), (5.05, 8.65, 1.5), "Mat_PrecastFacade")
        b.box((sx * 33.5, 0.8, 0.45), (16.25, 1.95, 0.9), "Mat_PrecastFacade")
    # Crisp dark steel roof coping rim framing cantilevered canopy
    b.box((0, -6.28, 15.10), (58.8, 0.35, 0.65), "Mat_SteelCharcoal")
    b.box((0,  6.28, 15.10), (58.8, 0.35, 0.65), "Mat_SteelCharcoal")
    # Subtle warm linear architectural LED cove strips beneath canopy
    b.box((0, -5.85, 12.66), (40.0, 0.24, 0.14), "Mat_EmissiveWarm")
    b.box((0,  5.85, 12.66), (40.0, 0.24, 0.14), "Mat_EmissiveWarm")
    # Guard cabin glazed side frame mullions
    for gx in (-2.2, 0.0, 2.2):
        b.box((gx, -2.02, 2.75), (0.18, 0.22, 1.65), "Mat_SteelCharcoal")
        b.box((gx,  2.02, 2.75), (0.18, 0.22, 1.65), "Mat_SteelCharcoal")
    return b


def make_admin_block_realistic(mats):
    b = v3.make_admin_block_v3(mats)
    # Precast granite plinth skirt hugging base (approx 110m x 44m)
    b.box((0, -21.9, 0.70), (108.0, 0.8, 1.4), "Mat_PrecastFacade")
    b.box((0,  21.9, 0.70), (108.0, 0.8, 1.4), "Mat_PrecastFacade")
    # Rooftop HVAC cooling units & mechanical louver screens
    for rx in (-24.0, -16.0, 18.0, 26.0):
        b.box((rx, 6.0, 22.8), (5.2, 3.8, 2.2), "Mat_BrushedMetal")
        b.box((rx, 6.0, 24.0), (4.6, 3.2, 0.22), "Mat_SteelCharcoal")
    # Cantilevered architectural entrance canopy on north promenade side
    b.box((0, -23.6, 5.2), (18.0, 4.4, 0.42), "Mat_SteelCharcoal")
    b.box((0, -25.7, 5.2), (18.2, 0.22, 0.50), "Mat_WoxsenCoral")
    for sx in (-7.2, 7.2):
        b.box((sx, -24.8, 2.6), (0.38, 0.38, 5.2), "Mat_BrushedMetal")
    return b


def make_hostel_tower_15f_realistic(mats):
    b = v3.make_hostel_tower_15f_v3(mats)
    # Dark precast base podium band grounding both staggered wings
    for wx in (-21.5, 21.5):
        b.box((wx, 0.0, 1.35), (36.8, 18.8, 2.7), "Mat_PrecastFacade")
        # Crisp dark steel roof parapet coping
        b.box((wx, -9.2, 48.1), (36.6, 0.55, 0.75), "Mat_SteelCharcoal")
        b.box((wx,  9.2, 48.1), (36.6, 0.55, 0.75), "Mat_SteelCharcoal")
        # Vertical architectural louver fins flanking stairwell glazing
        for lx in (-4.2, -2.6, 2.6, 4.2):
            b.box((wx + lx, -9.35, 25.0), (0.28, 0.65, 43.0), "Mat_SteelCharcoal")
        # Framed rooftop solar PV array
        for sy in (-3.2, 1.8):
            b.box((wx + 6.5, sy, 48.8), (11.5, 3.8, 0.22), "Mat_SolarDark", rot=(14.0, 0, 0))
    return b


def make_oval_cafe_realistic(mats):
    b = v3.make_oval_cafe_v3(mats)
    # Precast elliptical stone base plinth trim
    b.ellipse_ring((0, 0, 0.0), 27.6, 17.6, 26.8, 16.8, 1.25, 24, "Mat_PrecastFacade")
    # Vertical brushed-metal architectural sun-louver fins ringing the 3-floor facade
    for i in range(28):
        a = i * (2.0 * math.pi / 28.0)
        fx = 27.3 * math.cos(a)
        fy = 17.3 * math.sin(a)
        deg = math.degrees(a)
        b.box((fx, fy, 8.2), (0.95, 0.22, 12.6), "Mat_BrushedMetal", rot=(0, 0, deg))
    # Rooftop mechanical louver screen
    b.ellipse_ring((0, 0, 15.8), 11.2, 7.6, 10.6, 7.0, 1.6, 18, "Mat_SteelCharcoal")
    return b


def make_library_vgc_realistic(mats):
    b = v3.make_library_vgc_v3(mats)
    # Precast architectural stone corner piers & extended steel roof eaves
    for sx in (-1, 1):
        for sy in (-1, 1):
            b.box((sx * 39.2, sy * 19.2, 10.4), (5.6, 5.6, 18.8), "Mat_PrecastFacade")
    b.box((0, -24.1, 19.45), (89.0, 0.55, 2.0), "Mat_SteelCharcoal")
    b.box((0,  24.1, 19.45), (89.0, 0.55, 2.0), "Mat_SteelCharcoal")
    b.box((0, -22.8, 4.9), (20.0, 0.35, 0.22), "Mat_EmissiveWarm")
    return b


def main():
    base.reset_scene()
    mats = base.build_materials()
    col = bpy.data.collections.new("Woxsen_Hero_Realistic")
    bpy.context.scene.collection.children.link(col)

    builders = [
        make_main_gate_realistic(mats),
        make_admin_block_realistic(mats),
        make_hostel_tower_15f_realistic(mats),
        make_oval_cafe_realistic(mats),
        make_library_vgc_realistic(mats),
    ]
    for b in builders:
        obj = b.finalize_and_export(col, export_fbx=True)
        tris = sum(max(0, len(p.vertices) - 2) for p in obj.data.polygons)
        print(f"[EXPORTED] {b.name}.fbx | {tris} tris")


if __name__ == "__main__":
    main()
