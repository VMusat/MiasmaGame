"""Tile the raw PPM frames into labelled PNG contact sheets: one row per model, one column per time.

Usage: python -I sheets.py            (run from anywhere; paths are relative to this file)
"""
import os
import re
import sys
from PIL import Image, ImageDraw

HERE = os.path.dirname(os.path.abspath(__file__))
RAW = os.path.join(HERE, "images", "raw")
OUT = os.path.join(HERE, "images")
SCALE = 3
MODELS = ["pipes", "darcy", "automaton"]


def sheet(scenario):
    folder = os.path.join(RAW, scenario)
    frames = {}
    for name in os.listdir(folder):
        m = re.match(r"(\w+?)_(\d+)\.ppm$", name)
        if m:
            frames.setdefault(m.group(1), {})[int(m.group(2))] = os.path.join(folder, name)
    models = [m for m in MODELS if m in frames] + sorted(set(frames) - set(MODELS))
    times = sorted({t for f in frames.values() for t in f})
    first = Image.open(next(iter(frames[models[0]].values())))
    w, h = first.width * SCALE, first.height * SCALE
    left, top, pad = 90, 24, 4
    img = Image.new("RGB", (left + len(times) * (w + pad), top + len(models) * (h + pad)), (24, 24, 28))
    d = ImageDraw.Draw(img)
    for c, t in enumerate(times):
        d.text((left + c * (w + pad) + 4, 6), f"t = {t} s", fill=(230, 230, 230))
    for r, model in enumerate(models):
        d.text((6, top + r * (h + pad) + h // 2), model, fill=(230, 230, 230))
        for c, t in enumerate(times):
            path = frames[model].get(t)
            if path:
                tile = Image.open(path).convert("RGB").resize((w, h), Image.NEAREST)
                img.paste(tile, (left + c * (w + pad), top + r * (h + pad)))
    out = os.path.join(OUT, f"{scenario}.png")
    img.save(out)
    print(out)


if __name__ == "__main__":
    for s in sorted(os.listdir(RAW)) if len(sys.argv) < 2 else sys.argv[1:]:
        sheet(s)
