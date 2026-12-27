"""Draws the map of a region: python tools/LevelWorkshop/draw_region.py <folder written by the workshop> <image>"""
import json, math, sys
from pathlib import Path
import numpy as np
from PIL import Image, ImageDraw
from draw_levels import base, fog, font

K = 5  # pixels per metre
folder, target = Path(sys.argv[1]), Path(sys.argv[2])
m = json.loads((folder / "region.json").read_text(encoding="utf-8"))
n = m["size"]
field = {f: np.fromfile(folder / f"{f}.f32", np.float32).reshape(n, n) for f in ("ground", "forest", "density")}
img = Image.fromarray(np.clip(fog(base(field, K), field["density"], K), 0, 255).astype(np.uint8))
d = ImageDraw.Draw(img, "RGBA")


def ring(at, r, colour, width=3):
    d.ellipse([(at[0] - r) * K, (at[1] - r) * K, (at[0] + r) * K, (at[1] + r) * K], outline=colour, width=width)


def label(at, text, size, colour=(255, 255, 255)):
    d.text((at[0] * K, at[1] * K), text, font=font(size), fill=colour, anchor="mm", stroke_width=3, stroke_fill=(20, 22, 26))


for x, z, r in m["trees"]:
    r = max(r, 0.35)
    d.ellipse([(x - r) * K, (z - r) * K, (x + r) * K, (z + r) * K], fill=(28, 40, 26, 255))
for a, b, c, e, f, block in m["obstacles"]:
    if not block:
        d.line([a * K, b * K, c * K, e * K], fill=(150, 96, 52, 255), width=max(3, int(f * K)))
        continue
    co, s = math.cos(math.radians(f)), math.sin(math.radians(f))
    d.polygon([((a + x * co + z * s) * K, (b - x * s + z * co) * K) for x, z in ((-c / 2, -e / 2), (c / 2, -e / 2), (c / 2, e / 2), (-c / 2, e / 2))], fill=(190, 184, 172, 255), outline=(30, 30, 30, 255))
for p in m["passes"]:
    x, z = p["at"]
    d.rectangle([x * K, z * K, (x + p["size"]) * K, (z + p["size"]) * K], outline=(190, 165, 255, 255), width=3)
    ring(p["entrance"], 3, (255, 176, 60, 255))
    ring(p["exit"], 4, (120, 230, 120, 255))
    for r in p["refuges"]:
        ring(r, 2, (255, 226, 150, 255))
    label((x + p["size"] / 2, z + 6), p["Name"], 34, (225, 210, 255))
for p in m["places"]:
    ring(p["at"], p["Radius"], (255, 205, 90, 255), 5)
    label((p["at"][0], p["at"][1] - p["Radius"] - 5), p["Name"] + (f"  {p['seconds']:.0f} s" if p["seconds"] else ""), 28, (255, 225, 150))
d.line([(20, n * K - 24), (20 + 50 * K, n * K - 24)], fill=(255, 255, 255, 255), width=5)
label((4 + 25, n - 9), "50 m", 24)
target.parent.mkdir(parents=True, exist_ok=True)
img.save(target)
