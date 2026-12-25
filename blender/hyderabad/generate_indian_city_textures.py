"""
Generates crisp, bold, readable Indian city billboard & glowing neon sign textures
for Hyderabad City using Pillow & NumPy.

Outputs into /Users/imadmac/projects/f1_game/F1IndiaUnity/Assets/_Project/Art/Textures/Realistic/:
  4 Indian Roadside Billboards (1024x512 RGB PNG):
    - Tex_HydBillboard_Biryani.png
    - Tex_HydBillboard_TechPark.png
    - Tex_HydBillboard_Cinema.png
    - Tex_HydBillboard_Chai.png
  4 Glowing Neon Signs (512x256 horizontal & 256x512 vertical RGB PNG):
    - Tex_HydNeon_Cyan.png     (512x256 horizontal)
    - Tex_HydNeon_Magenta.png  (512x256 horizontal)
    - Tex_HydNeon_Gold.png     (256x512 vertical blade)
    - Tex_HydNeon_Green.png    (256x512 vertical blade)
"""

import math
import os
import numpy as np
from PIL import Image, ImageDraw, ImageFilter, ImageFont

OUT_DIR = "/Users/imadmac/projects/f1_game/F1IndiaUnity/Assets/_Project/Art/Textures/Realistic"
os.makedirs(OUT_DIR, exist_ok=True)


def load_font(size, bold=True):
    candidates = [
        "/System/Library/Fonts/Supplemental/Impact.ttf",
        "/System/Library/Fonts/Supplemental/Arial Bold.ttf",
        "/System/Library/Fonts/HelveticaNeue.ttc",
        "/System/Library/Fonts/Supplemental/Trebuchet MS Bold.ttf",
        "/Library/Fonts/Arial Bold.ttf",
    ] if bold else [
        "/System/Library/Fonts/Supplemental/Arial.ttf",
        "/System/Library/Fonts/HelveticaNeue.ttc",
        "/System/Library/Fonts/Supplemental/Trebuchet MS.ttf",
    ]
    for path in candidates:
        if os.path.exists(path):
            try:
                return ImageFont.truetype(path, size)
            except Exception:
                continue
    return ImageFont.load_default()


def linear_gradient(w, h, top_rgb, bot_rgb, horiz=False):
    if horiz:
        t = np.linspace(0.0, 1.0, w, dtype=np.float32)[None, :, None]
    else:
        t = np.linspace(0.0, 1.0, h, dtype=np.float32)[:, None, None]
    a = np.array(top_rgb, dtype=np.float32)[None, None, :]
    b = np.array(bot_rgb, dtype=np.float32)[None, None, :]
    arr = np.clip(a * (1.0 - t) + b * t, 0, 255).astype(np.uint8)
    if horiz:
        arr = np.repeat(arr, h, axis=0)
    else:
        arr = np.repeat(arr, w, axis=1)
    return Image.fromarray(arr, mode="RGB")


def draw_centered(draw, y, text, font, fill, cx, shadow=None, stroke_w=0, stroke_fill=(0, 0, 0)):
    bbox = draw.textbbox((0, 0), text, font=font, stroke_width=stroke_w)
    tw = bbox[2] - bbox[0]
    x = cx - tw // 2
    if shadow is not None:
        sx, sy, sc = shadow
        draw.text((x + sx, y + sy), text, font=font, fill=sc)
    draw.text((x, y), text, font=font, fill=fill, stroke_width=stroke_w, stroke_fill=stroke_fill)


def add_glow_layer(base_img, draw_fn, blur_radius=12, gain=1.6):
    glow = Image.new("RGB", base_img.size, (0, 0, 0))
    gd = ImageDraw.Draw(glow)
    draw_fn(gd)
    blurred = glow.filter(ImageFilter.GaussianBlur(radius=blur_radius))
    b_arr = np.array(base_img, dtype=np.float32)
    g_arr = np.array(blurred, dtype=np.float32) * gain
    c_arr = np.array(glow, dtype=np.float32)
    out = np.clip(b_arr + g_arr + c_arr, 0, 255).astype(np.uint8)
    return Image.fromarray(out, mode="RGB")


def make_billboard_biryani():
    w, h = 1024, 512
    img = linear_gradient(w, h, (118, 12, 18), (48, 4, 8))
    d = ImageDraw.Draw(img)

    # Subtle radial warm sunburst behind handi
    cx, cy = 835, 256
    for i in range(18):
        a0 = math.radians(i * 20)
        a1 = math.radians(i * 20 + 9)
        pts = [(cx, cy), (cx + math.cos(a0) * 560, cy + math.sin(a0) * 560),
               (cx + math.cos(a1) * 560, cy + math.sin(a1) * 560)]
        d.polygon(pts, fill=(142, 24, 18))

    # Outer ornate saffron/gold border
    d.rectangle([10, 10, w - 10, h - 10], outline=(255, 198, 52), width=12)
    d.rectangle([28, 28, w - 28, h - 28], outline=(255, 130, 24), width=4)

    # Handi pot illustration on right side
    # Steam curls
    for sx in (785, 835, 885):
        pts = [(sx + math.sin(t * 0.5) * 14, 195 - t * 18) for t in range(7)]
        d.line(pts, fill=(255, 232, 180), width=10)
    # Pot body
    d.ellipse([715, 210, 955, 415], fill=(196, 102, 24), outline=(255, 206, 84), width=7)
    d.ellipse([740, 202, 930, 260], fill=(242, 178, 46), outline=(120, 48, 12), width=6)
    d.ellipse([755, 212, 915, 248], fill=(255, 216, 88))
    # Saffron grains inside
    for gx, gy in [(785, 228), (815, 222), (850, 232), (880, 225), (830, 238)]:
        d.ellipse([gx - 10, gy - 4, gx + 10, gy + 4], fill=(214, 72, 16))
    # Base shadow band
    d.rounded_rectangle([745, 392, 925, 424], radius=12, fill=(92, 34, 12))

    # Left-side bold billboard copy
    d.rounded_rectangle([54, 54, 340, 108], radius=10, fill=(255, 182, 28))
    d.text((80, 63), "SINCE 1953 · HYD", font=load_font(30), fill=(76, 10, 12))

    d.text((54, 122), "PARADISE", font=load_font(124), fill=(255, 218, 66), stroke_width=6, stroke_fill=(45, 6, 8))
    d.text((58, 250), "HYDERABADI BIRYANI", font=load_font(60), fill=(255, 248, 224), stroke_width=4, stroke_fill=(65, 10, 12))

    # Ribbon banner
    d.rounded_rectangle([54, 342, 682, 412], radius=8, fill=(255, 118, 20), outline=(255, 224, 96), width=4)
    d.text((78, 355), "WORLD FAMOUS DUM · OPEN 24/7", font=load_font(38), fill=(255, 255, 245))

    d.text((62, 426), "SECUNDERABAD · HITEC CITY · BANJARA HILLS", font=load_font(26), fill=(255, 214, 120))

    path = os.path.join(OUT_DIR, "Tex_HydBillboard_Biryani.png")
    img.save(path)
    print(f"[SAVED] {path}")


def make_billboard_techpark():
    w, h = 1024, 512
    img = linear_gradient(w, h, (8, 22, 58), (6, 52, 92), horiz=True)
    d = ImageDraw.Draw(img)

    # Perspective tech grid at bottom
    for gx in range(0, w + 40, 64):
        d.line([(gx, 360), (gx + (gx - 512) * 0.65, h)], fill=(18, 120, 168), width=2)
    for gy in (370, 398, 434, 476):
        d.line([(0, gy), (w, gy)], fill=(18, 120, 168), width=2)

    # Futuristic skyline silhouette on right
    towers = [(680, 190, 738, 460), (748, 110, 818, 460), (828, 155, 892, 460), (902, 78, 976, 460)]
    for x0, y0, x1, y1 in towers:
        d.rectangle([x0, y0, x1, y1], fill=(10, 38, 76), outline=(0, 228, 255), width=3)
        for wy in range(y0 + 18, y1 - 30, 22):
            for wx in range(x0 + 10, x1 - 12, 16):
                col = (0, 226, 255) if (wx + wy) % 3 == 0 else (28, 128, 185)
                d.rectangle([wx, wy, wx + 9, wy + 10], fill=col)

    # Electric frame
    d.rectangle([10, 10, w - 10, h - 10], outline=(0, 232, 255), width=10)
    d.rectangle([26, 26, w - 26, h - 26], outline=(80, 180, 255), width=3)

    d.rounded_rectangle([54, 52, 368, 102], radius=6, fill=(0, 212, 255))
    d.text((76, 61), "GRADE-A IT CORRIDOR", font=load_font(28), fill=(8, 24, 58))

    d.text((52, 122), "CYBERABAD", font=load_font(118), fill=(255, 255, 255), stroke_width=5, stroke_fill=(0, 62, 112))
    d.text((56, 248), "TECH TOWERS", font=load_font(86), fill=(0, 238, 255), stroke_width=4, stroke_fill=(6, 24, 62))

    d.rounded_rectangle([54, 356, 650, 418], radius=6, fill=(14, 72, 128), outline=(0, 234, 255), width=3)
    d.text((74, 368), "HITEC CITY PHASE IV · GRADE-A OFFICES", font=load_font(31), fill=(224, 248, 255))

    d.text((60, 434), "LEASING NOW  ·  100% GREEN CAMPUS  ·  METRO LINKED", font=load_font(22), fill=(138, 224, 255))

    path = os.path.join(OUT_DIR, "Tex_HydBillboard_TechPark.png")
    img.save(path)
    print(f"[SAVED] {path}")


def make_billboard_cinema():
    w, h = 1024, 512
    img = linear_gradient(w, h, (255, 206, 22), (235, 112, 12))
    d = ImageDraw.Draw(img)

    # Dynamic Tollywood diagonal speed wedges
    d.polygon([(560, 0), (1024, 0), (1024, 512), (420, 512)], fill=(182, 16, 38))
    d.polygon([(640, 0), (1024, 0), (1024, 512), (510, 512)], fill=(20, 32, 118))
    # Starburst flashes
    for i in range(12):
        ang = math.radians(i * 30)
        cx, cy = 835, 255
        r_out = 210 if i % 2 == 0 else 110
        x1, y1 = cx + math.cos(ang) * r_out, cy + math.sin(ang) * r_out
        d.line([(cx, cy), (x1, y1)], fill=(255, 224, 42), width=8)
    # Stylish sports car silhouette graphic inside right starburst
    d.polygon([(660, 315), (710, 260), (805, 225), (920, 232), (978, 275), (988, 325), (652, 325)],
              fill=(255, 212, 48), outline=(255, 255, 255), width=5)
    d.polygon([(745, 265), (812, 238), (890, 240), (920, 268)], fill=(18, 42, 92))
    for wx in (735, 922):
        d.ellipse([wx - 36, 290, wx + 36, 362], fill=(24, 24, 28), outline=(255, 255, 255), width=5)
        d.ellipse([wx - 16, 310, wx + 16, 342], fill=(224, 224, 230))
    # Headlight beam
    d.polygon([(978, 282), (1024, 262), (1024, 318), (978, 304)], fill=(255, 250, 180))

    # Crisp border
    d.rectangle([10, 10, w - 10, h - 10], outline=(24, 18, 62), width=12)
    d.rectangle([24, 24, w - 24, h - 24], outline=(255, 242, 120), width=4)

    d.rounded_rectangle([46, 46, 420, 102], radius=8, fill=(192, 14, 36))
    d.text((66, 56), "BLOCKBUSTER RELEASE", font=load_font(32), fill=(255, 244, 190))

    d.text((44, 118), "MEGA STAR", font=load_font(104), fill=(20, 22, 88), stroke_width=6, stroke_fill=(255, 255, 255))
    d.text((48, 220), "ACTION", font=load_font(94), fill=(198, 12, 32), stroke_width=5, stroke_fill=(255, 248, 220))

    d.rounded_rectangle([44, 336, 616, 412], radius=8, fill=(20, 28, 106), outline=(255, 228, 56), width=5)
    d.text((68, 351), "HYDERABAD DRIFT", font=load_font(48), fill=(255, 232, 48))

    d.rounded_rectangle([44, 426, 488, 474], radius=6, fill=(255, 250, 232))
    d.text((66, 434), "IN CINEMAS NOW · IMAX & 4DX", font=load_font(28), fill=(192, 14, 36))

    path = os.path.join(OUT_DIR, "Tex_HydBillboard_Cinema.png")
    img.save(path)
    print(f"[SAVED] {path}")


def make_billboard_chai():
    w, h = 1024, 512
    img = linear_gradient(w, h, (8, 86, 82), (4, 44, 46))
    d = ImageDraw.Draw(img)

    # Warm decorative arch motifs like Charminar heritage
    d.rounded_rectangle([670, 56, 974, 456], radius=140, fill=(14, 108, 98), outline=(248, 196, 68), width=6)
    d.rounded_rectangle([692, 78, 952, 434], radius=120, fill=(18, 66, 62), outline=(255, 214, 102), width=3)

    # Irani chai cup & saucer illustration
    for sx in (790, 822, 854):
        pts = [(sx + math.sin(t * 0.6) * 10, 210 - t * 18) for t in range(6)]
        d.line(pts, fill=(255, 238, 196), width=8)
    # Saucer
    d.ellipse([726, 336, 918, 384], fill=(246, 238, 216), outline=(212, 142, 42), width=5)
    # Cup
    d.rounded_rectangle([752, 224, 892, 354], radius=24, fill=(250, 244, 226), outline=(212, 142, 42), width=5)
    # Tea surface
    d.ellipse([762, 222, 882, 256], fill=(186, 96, 28))
    # Handle
    d.arc([874, 248, 932, 326], start=270, end=90, fill=(250, 244, 226), width=14)
    # Osmania biscuits
    d.ellipse([746, 360, 818, 396], fill=(224, 166, 68), outline=(146, 88, 22), width=3)
    d.ellipse([828, 362, 900, 398], fill=(232, 178, 78), outline=(146, 88, 22), width=3)

    # Ornate gold border
    d.rectangle([10, 10, w - 10, h - 10], outline=(248, 196, 68), width=12)
    d.rectangle([28, 28, w - 28, h - 28], outline=(255, 230, 150), width=3)

    d.rounded_rectangle([54, 54, 382, 104], radius=8, fill=(248, 178, 42))
    d.text((76, 62), "CHARMINAR SPECIAL", font=load_font(30), fill=(12, 46, 44))

    d.text((54, 122), "NIMRAH", font=load_font(122), fill=(255, 218, 86), stroke_width=5, stroke_fill=(6, 32, 32))
    d.text((58, 250), "IRANI CHAI", font=load_font(76), fill=(255, 248, 228), stroke_width=4, stroke_fill=(6, 32, 32))

    d.rounded_rectangle([54, 348, 636, 412], radius=8, fill=(208, 108, 24), outline=(255, 224, 112), width=3)
    d.text((76, 362), "& FRESH OSMANIA BISCUITS", font=load_font(36), fill=(255, 252, 238))

    d.text((62, 426), "HOT & FRESH ALL DAY · 4:00 AM TO 11:30 PM", font=load_font(26), fill=(248, 212, 128))

    path = os.path.join(OUT_DIR, "Tex_HydBillboard_Chai.png")
    img.save(path)
    print(f"[SAVED] {path}")


def make_neon_horizontal(filename, bg_rgb, neon_rgb, line1, line2, line3):
    w, h = 512, 256
    base = Image.new("RGB", (w, h), bg_rgb)

    def draw_tubes(gd):
        # Double outer neon frame
        gd.rounded_rectangle([12, 12, w - 12, h - 12], radius=22, outline=neon_rgb, width=8)
        gd.rounded_rectangle([26, 26, w - 26, h - 26], radius=14, outline=tuple(min(255, c + 70) for c in neon_rgb), width=3)
        # Main glowing text
        draw_centered(gd, 44, line1, load_font(66), tuple(min(255, c + 120) for c in neon_rgb), w // 2)
        gd.line([(56, 130), (w - 56, 130)], fill=neon_rgb, width=5)
        draw_centered(gd, 144, line2, load_font(34), (255, 255, 255), w // 2)
        draw_centered(gd, 192, line3, load_font(26), neon_rgb, w // 2)

    img = add_glow_layer(base, draw_tubes, blur_radius=11, gain=1.45)
    path = os.path.join(OUT_DIR, filename)
    img.save(path)
    print(f"[SAVED] {path}")


def make_neon_vertical(filename, bg_rgb, neon_rgb, lines, accent_rgb):
    w, h = 256, 512
    base = Image.new("RGB", (w, h), bg_rgb)

    def draw_tubes(gd):
        gd.rounded_rectangle([12, 12, w - 12, h - 12], radius=20, outline=neon_rgb, width=8)
        gd.rounded_rectangle([26, 26, w - 26, h - 26], radius=12, outline=accent_rgb, width=3)
        y = 50
        for txt, sz, col in lines:
            draw_centered(gd, y, txt, load_font(sz), col, w // 2)
            y += int(sz * 1.32)
        gd.line([(46, h - 98), (w - 46, h - 98)], fill=neon_rgb, width=4)
        draw_centered(gd, h - 82, "OPEN 24/7", load_font(30), accent_rgb, w // 2)

    img = add_glow_layer(base, draw_tubes, blur_radius=10, gain=1.45)
    path = os.path.join(OUT_DIR, filename)
    img.save(path)
    print(f"[SAVED] {path}")


def main():
    make_billboard_biryani()
    make_billboard_techpark()
    make_billboard_cinema()
    make_billboard_chai()

    make_neon_horizontal(
        "Tex_HydNeon_Cyan.png",
        bg_rgb=(6, 14, 28),
        neon_rgb=(0, 232, 255),
        line1="CYBER CAFE",
        line2="24 HRS · HIGH SPEED",
        line3="MOBILES & XEROX",
    )
    make_neon_horizontal(
        "Tex_HydNeon_Magenta.png",
        bg_rgb=(26, 6, 24),
        neon_rgb=(255, 36, 178),
        line1="GRAND HOTEL",
        line2="HYDERABAD · AC LODGE",
        line3="FAMILY RESTAURANT",
    )
    make_neon_vertical(
        "Tex_HydNeon_Gold.png",
        bg_rgb=(28, 16, 4),
        neon_rgb=(255, 192, 32),
        accent_rgb=(255, 240, 165),
        lines=[
            ("ROYAL", 56, (255, 224, 96)),
            ("JEWELLERS", 36, (255, 252, 230)),
            ("& SILKS", 44, (255, 196, 48)),
            ("BANJARA", 40, (255, 252, 230)),
            ("HILLS", 48, (255, 212, 72)),
        ],
    )
    make_neon_vertical(
        "Tex_HydNeon_Green.png",
        bg_rgb=(4, 24, 14),
        neon_rgb=(32, 255, 118),
        accent_rgb=(205, 255, 224),
        lines=[
            ("APOLLO", 54, (220, 255, 232)),
            ("MEDICALS", 38, (48, 255, 132)),
            ("+", 76, (255, 62, 62)),
            ("PHARMACY", 36, (220, 255, 232)),
            ("BIRYANI", 40, (255, 212, 64)),
        ],
    )


if __name__ == "__main__":
    main()
