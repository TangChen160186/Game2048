"""Generates the "2048 POP!" sticker icon: Assets/icon.png and Assets/app.ico (256x256, pure standard library).

The icon mirrors the in-game look: warm paper card with an ink border, halftone dots and peeking
colour circles, and a tilted ink 2048 tile with a white ring, corner sparkles and a hard offset shadow.
"""
import math
import struct
import zlib
from pathlib import Path

SIZE = 256
ROOT = Path(__file__).resolve().parent.parent
ASSETS = ROOT / "Assets"

# Palette (kept in sync with UI/Theme.cs)
INK = (20, 18, 31)
PAPER = (255, 243, 216)
PAPER_DOT = (240, 223, 187)
WHITE = (255, 253, 246)
ACID = (255, 225, 77)
PINK = (255, 79, 154)
COBALT = (59, 91, 255)


def clamp(v, lo=0.0, hi=1.0):
    return lo if v < lo else hi if v > hi else v


def rounded_box_sdf(x, y, cx, cy, hx, hy, r):
    qx = abs(x - cx) - (hx - r)
    qy = abs(y - cy) - (hy - r)
    return math.hypot(max(qx, 0.0), max(qy, 0.0)) + min(max(qx, qy), 0.0) - r


def segment_distance(px, py, ax, ay, bx, by):
    vx, vy = bx - ax, by - ay
    wx, wy = px - ax, py - ay
    denom = vx * vx + vy * vy
    t = clamp((wx * vx + wy * vy) / denom) if denom else 0.0
    return math.hypot(px - (ax + vx * t), py - (ay + vy * t))


def arc_points(cx, cy, r, start_deg, end_deg, steps=28):
    return [
        (cx + r * math.cos(math.radians(start_deg + (end_deg - start_deg) * i / steps)),
         cy + r * math.sin(math.radians(start_deg + (end_deg - start_deg) * i / steps)))
        for i in range(steps + 1)
    ]


def polyline_distance(px, py, pts):
    return min(segment_distance(px, py, *pts[i], *pts[i + 1]) for i in range(len(pts) - 1))


# Each digit is a list of stroke polylines in a 34 x 72 local box.
DIGITS = {
    "2": [arc_points(17, 19, 15, 200, 380, 30) + [(17 + 15 * math.cos(math.radians(20)), 19 + 15 * math.sin(math.radians(20))), (3, 68), (33, 68)]],
    "0": "ring:0,0,34,72,17",
    "4": [[(25, 2), (25, 70)], [(25, 2), (3, 48), (34, 48)]],
    "8": "ring:2,2,32,36,17|ring:1,36,33,70,15",
}
TEXT = "2048"
STROKE = 10.5

# Tile geometry
TILE_CX, TILE_CY = 128.0, 120.0
TILE_HALF = 86.0
TILE_RADIUS = 25.0
TILE_ROT = math.radians(-6.0)  # counter-clockwise tilt, like a slapped-on sticker
SHADOW_DY = 10.0
BORDER = 6.0
RING = 6.0

# Text geometry (scaled digit boxes)
TEXT_SCALE = 0.80
DIGIT_W, DIGIT_H = 34.0 * TEXT_SCALE, 72.0 * TEXT_SCALE
GAP = 8.6
TEXT_W = 4 * DIGIT_W + 3 * GAP
TEXT_X = -TEXT_W / 2.0
TEXT_Y = -DIGIT_H / 2.0 - 0.5


def digit_alpha(lx, ly, digit, ox, oy):
    gx, gy = (lx - ox) / TEXT_SCALE, (ly - oy) / TEXT_SCALE
    if gx < -8 or gx > 34 + 8 or gy < -8 or gy > 72 + 8:
        return 0.0
    spec = DIGITS[digit]
    if isinstance(spec, str):
        dists = []
        for part in spec.split("|"):
            vals = part.split(":")[1] if ":" in part else part
            x0, y0, x1, y1, r = [float(v) for v in vals.split(",")]
            cx, cy = (x0 + x1) / 2, (y0 + y1) / 2
            hx, hy = (x1 - x0) / 2, (y1 - y0) / 2
            dists.append(abs(rounded_box_sdf(gx, gy, cx, cy, hx, hy, r)))
        d = min(dists)
    else:
        d = min(polyline_distance(gx, gy, pts) for pts in spec)
    return clamp(STROKE / 2 + 0.55 - d)


def star_inside(x, y, r):
    """Concave four-point sparkle: |x|^p + |y|^p <= r^p."""
    p = 0.62
    return (abs(x) ** p + abs(y) ** p) <= (r ** p)


def over(dst, color, alpha):
    if alpha <= 0.0:
        return dst
    a = clamp(alpha)
    out_a = a + dst[3] * (1.0 - a)
    if out_a <= 1e-6:
        return (0.0, 0.0, 0.0, 0.0)
    return (
        (color[0] * a + dst[0] * dst[3] * (1.0 - a)) / out_a,
        (color[1] * a + dst[1] * dst[3] * (1.0 - a)) / out_a,
        (color[2] * a + dst[2] * dst[3] * (1.0 - a)) / out_a,
        out_a,
    )


def to_local(px, py, cx, cy, rot):
    dx, dy = px - cx, py - cy
    c, s = math.cos(rot), math.sin(rot)
    return dx * c + dy * s, -dx * s + dy * c


def sample(px, py):
    out = (0.0, 0.0, 0.0, 0.0)

    # Paper card with thick ink border
    sd_bg = rounded_box_sdf(px, py, SIZE / 2, SIZE / 2, 119.0, 119.0, 50.0)
    cov_bg = clamp(0.55 - sd_bg)
    if cov_bg <= 0.0:
        return out
    cov_inner = clamp(0.55 - (sd_bg + 9.0))

    out = over(out, PAPER, cov_bg)

    # Halftone dot grid on the paper
    if cov_inner > 0.0:
        gx = (px - 16.0) % 26.0 - 13.0
        gy = (py - 16.0) % 26.0 - 13.0
        dot = clamp(2.5 - math.hypot(gx, gy))
        out = over(out, PAPER_DOT, dot * cov_inner)

        # Peeking colour circles (top-right pink, bottom-left cobalt)
        out = over(out, PINK, clamp(46.0 - math.hypot(px - 228.0, py - 38.0)) * cov_inner)
        out = over(out, COBALT, clamp(40.0 - math.hypot(px - 22.0, py - 236.0)) * cov_inner)

    # Ink border on top of the paper content
    out = over(out, INK, cov_bg - cov_inner)

    # Tilted tile: hard shadow, ink border, white ring, ink fill
    lx, ly = to_local(px, py, TILE_CX, TILE_CY, TILE_ROT)
    sd_tile = rounded_box_sdf(lx, ly, 0.0, 0.0, TILE_HALF, TILE_HALF, TILE_RADIUS)

    sd_shadow = rounded_box_sdf(lx, ly - SHADOW_DY, 0.0, 0.0, TILE_HALF, TILE_HALF, TILE_RADIUS)
    out = over(out, INK, clamp(0.55 - sd_shadow) * cov_inner)

    cov_outer = clamp(0.55 - sd_tile)
    cov_ring = clamp(0.55 - (sd_tile + BORDER))
    cov_fill = clamp(0.55 - (sd_tile + BORDER + RING))
    out = over(out, INK, cov_outer)
    out = over(out, WHITE, cov_ring)
    out = over(out, INK, cov_fill)

    # "2048" in white, inside the fill
    if cov_fill > 0.0:
        text = 0.0
        for i, ch in enumerate(TEXT):
            text = max(text, digit_alpha(lx, ly, ch, TEXT_X + i * (DIGIT_W + GAP), TEXT_Y))
        out = over(out, WHITE, text * cov_fill)

        # Corner sparkles
        corner = TILE_HALF - 25.0
        for sx in (-1.0, 1.0):
            for sy in (-1.0, 1.0):
                if star_inside(lx - sx * corner, ly - sy * corner, 15.5):
                    out = over(out, ACID, 1.0)

    return out


def render_pixel(x, y):
    # 2x2 supersampling for crisp edges at small icon sizes
    acc = [0.0, 0.0, 0.0, 0.0]
    offsets = ((-0.25, -0.25), (0.25, -0.25), (-0.25, 0.25), (0.25, 0.25))
    for ox, oy in offsets:
        r, g, b, a = sample(x + ox, y + oy)
        acc[0] += r * a
        acc[1] += g * a
        acc[2] += b * a
        acc[3] += a
    a = acc[3] / 4.0
    if a <= 1e-6:
        return (0, 0, 0, 0)
    return (
        int(round(clamp(acc[0] / acc[3] / 255.0) * 255)),
        int(round(clamp(acc[1] / acc[3] / 255.0) * 255)),
        int(round(clamp(acc[2] / acc[3] / 255.0) * 255)),
        int(round(a * 255)),
    )


def build_png():
    rows = []
    for y in range(SIZE):
        row = bytearray([0])
        for x in range(SIZE):
            row.extend(render_pixel(x + 0.5, y + 0.5))
        rows.append(bytes(row))
    raw = b"".join(rows)

    def chunk(tag, data):
        return struct.pack(">I", len(data)) + tag + data + struct.pack(">I", zlib.crc32(tag + data) & 0xFFFFFFFF)

    return (b"\x89PNG\r\n\x1a\n"
            + chunk(b"IHDR", struct.pack(">IIBBBBB", SIZE, SIZE, 8, 6, 0, 0, 0))
            + chunk(b"IDAT", zlib.compress(raw, 9))
            + chunk(b"IEND", b""))


def main():
    png = build_png()
    ASSETS.mkdir(exist_ok=True)
    (ASSETS / "icon.png").write_bytes(png)
    # PNG-compressed 256x256 ICO (supported by Windows Vista+ and the .NET SDK).
    ico = struct.pack("<HHH", 0, 1, 1) + struct.pack("<BBBBHHII", 0, 0, 0, 0, 1, 32, len(png), 22) + png
    (ASSETS / "app.ico").write_bytes(ico)
    print(f"icon.png: {len(png)} bytes, app.ico: {len(ico)} bytes")


if __name__ == "__main__":
    main()
