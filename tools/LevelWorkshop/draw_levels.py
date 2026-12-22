"""Draws each level the workshop simulated: a big map and a strip with the phases of its cycle.

python tools/LevelWorkshop/draw_levels.py <folder with one subfolder per level> <output folder>
"""
import json, math, sys
from pathlib import Path
import numpy as np
from PIL import Image, ImageDraw, ImageFont

BIG, SMALL = 11, 4  # pixels per metre
SS = 2
INK, PAPER = (232, 234, 236), (24, 27, 31)


def font(size):
    try:
        return ImageFont.truetype("segoeui.ttf", size)
    except OSError:
        return ImageFont.load_default()


def upscale(field, k):
    n = field.shape[0]
    return np.asarray(Image.fromarray(field.astype(np.float32), mode="F").resize((n * k, n * k), Image.BICUBIC))


def base(level, k):
    g = upscale(level["ground"], k)
    f = np.clip(upscale(level["forest"], k), 0, 1)
    dz, dx = np.gradient(g, 1.0 / k)
    light = np.clip(0.72 + 0.5 * (dx * 0.7 + dz * 0.5) / np.sqrt(1 + dx * dx + dz * dz), 0.3, 1.15)
    h = np.clip((g - 2) / 11, 0, 1)
    open_ground = np.stack([96 + 70 * h, 92 + 58 * h, 66 + 52 * h], -1)
    wood = np.stack([44 + 40 * h, 66 + 36 * h, 44 + 26 * h], -1)
    rgb = (open_ground * (1 - f[..., None]) + wood * f[..., None]) * light[..., None]
    contour = np.abs((g % 1.0) - 0.5) > 0.5 - 0.02 * k / 11
    rgb[contour] *= 0.86
    return rgb


def fog(rgb, density, k):
    d = np.clip(upscale(density, k), 0, None)
    a = np.clip(d / 0.5, 0, 1) * 0.35 + np.clip((d - 0.4) / 2.2, 0, 1) * 0.6
    a[d < 0.05] = 0
    thick = np.clip((d - 0.3) / 2.5, 0, 1)[..., None]
    colour = (1 - thick) * np.array([176, 205, 224]) + thick * np.array([246, 246, 255])
    out = rgb * (1 - a[..., None]) + colour * a[..., None]
    for limit, line in ((0.3, (120, 200, 255)), (1.5, (225, 120, 255))):  # harmful from here; heart from here
        inside = d > limit
        edge = inside ^ np.roll(inside, 1, 0) | inside ^ np.roll(inside, 1, 1)
        edge[0, :] = edge[:, 0] = False
        out[edge] = line
    return out


def arrow(draw, a, b, colour, width):
    draw.line([a, b], fill=colour, width=width)
    t = math.atan2(b[1] - a[1], b[0] - a[0])
    s = 4 * width
    draw.polygon([b, (b[0] - s * math.cos(t - 0.45), b[1] - s * math.sin(t - 0.45)), (b[0] - s * math.cos(t + 0.45), b[1] - s * math.sin(t + 0.45))], fill=colour)


def things(img, m, k, big):
    d = ImageDraw.Draw(img, "RGBA")
    P = lambda p: (p[0] * k, p[1] * k)
    for x, z, r in m["trees"]:
        r = max(r, 0.25)
        d.ellipse([(x - r) * k, (z - r) * k, (x + r) * k, (z + r) * k], fill=(28, 40, 26, 255))
    for rock in m["rocks"]:
        (cx, cz), (sx, sy, sz), yaw = rock["at"], rock["size"], math.radians(rock["Yaw"])
        c, s = math.cos(yaw), math.sin(yaw)
        pts = [((cx + x * c + z * s) * k, (cz - x * s + z * c) * k) for x, z in ((-sx / 2, -sz / 2), (sx / 2, -sz / 2), (sx / 2, sz / 2), (-sx / 2, sz / 2))]
        shade = int(120 + 22 * min(sy, 4))
        d.polygon(pts, fill=(shade, shade - 6, shade - 14, 255), outline=(30, 30, 30, 255))
        if big:
            d.text(P((cx, cz)), f"{sy:.1f}", font=font(int(1.3 * k)), fill=(20, 20, 20, 255), anchor="mm")
    for s in m["steps"]:
        d.line([P(s["from"]), P(s["to"])], fill=(176, 168, 148, 255), width=max(2, int(s["Width"] * k)))
        if big:
            arrow(d, P(s["from"]), P(s["to"]), (70, 60, 50, 255), 3)
    for log in m["logs"]:
        d.line([P(log["from"]), P(log["to"])], fill=(134, 88, 48, 255), width=max(2, int(2 * log["Radius"] * k)))
    for name, colour in (("entrance", (255, 176, 60)), ("exit", (120, 230, 120))):
        x, z = m[name]
        r = m["exitRadius"] if name == "exit" else 3
        d.ellipse([(x - r) * k, (z - r) * k, (x + r) * k, (z + r) * k], outline=colour + (255,), width=max(2, k // 4))
    if m["errand"]:
        x, z = m["errand"]
        d.ellipse([(x - 1) * k, (z - 1) * k, (x + 1) * k, (z + 1) * k], fill=(255, 214, 90, 255), outline=(60, 40, 0, 255))
    if not big:
        return
    for refuge in m["refuges"]:
        x, z = refuge["at"]
        r = refuge["Radius"]
        d.ellipse([(x - r) * k, (z - r) * k, (x + r) * k, (z + r) * k], outline=(120, 235, 255, 255) if refuge["Lookout"] else (255, 226, 150, 230), width=4 if refuge["Lookout"] else 2)
    for s in m["springs"]:
        x, z = s["at"]
        r = s["Radius"]
        d.ellipse([(x - r) * k, (z - r) * k, (x + r) * k, (z + r) * k], outline=(255, 90, 90, 200), width=3)
    for s in m["sinks"]:
        x, z = s["at"]
        r = s["Radius"]
        d.ellipse([(x - r) * k, (z - r) * k, (x + r) * k, (z + r) * k], outline=(90, 60, 200, 230) if s["Rises"] else (20, 20, 20, 230), width=4)
    wind = (255, 140, 40, 235)
    for w in m["winds"]:
        x, z = w["at"]
        r = w["Radius"]
        if w["to"]:
            arrow(d, P(w["at"]), P(w["to"]), wind, 5)
            continue
        d.ellipse([(x - r) * k, (z - r) * k, (x + r) * k, (z + r) * k], outline=(255, 140, 40, 120), width=2)
        if w["kind"] in ("Tide", "Gust"):
            t = w["Direction"]
            arrow(d, P((x - math.cos(t) * r * 0.5, z - math.sin(t) * r * 0.5)), P((x + math.cos(t) * r * 0.5, z + math.sin(t) * r * 0.5)), wind, 5)
        elif w["kind"] == "Swirl":
            sign = 1 if w["Direction"] >= 0 else -1
            q = r * 0.55
            for a0 in (0, 120, 240):
                a = [math.radians(a0 + sign * i * 8) for i in range(10)]
                pts = [P((x + q * math.cos(v), z + q * math.sin(v))) for v in a]
                d.line(pts[:-1], fill=wind, width=5)
                arrow(d, pts[-2], pts[-1], wind, 5)
        else:
            out = w["kind"] != "Chimney"
            for a0 in range(0, 360, 60):
                a = math.radians(a0)
                p, q = (r * 0.25, r * 0.6) if out else (r * 0.6, r * 0.25)
                arrow(d, P((x + p * math.cos(a), z + p * math.sin(a))), P((x + q * math.cos(a), z + q * math.sin(a))), wind, 4)


ROUTES = {"wait": (255, 214, 90), "force": (255, 120, 120), "cut": (120, 220, 255), "climb": (170, 255, 150), "run": (255, 150, 230)}


def routes(img, m, k):
    d = ImageDraw.Draw(img, "RGBA")
    for r in (m.get("report") or {}).get("routes", []):
        pts = [(x * k, z * k) for x, z in r["path"]]
        if len(pts) > 1:
            d.line(pts, fill=ROUTES.get(r["kind"], (255, 255, 255)) + (255,), width=4, joint="curve")


def draw(folder, out):
    m = json.loads((folder / "map.json").read_text(encoding="utf-8"))
    n = m["size"]
    level = {name: np.fromfile(folder / f"{name}.f32", np.float32).reshape(n, n) for name in ("ground", "forest", "determination")}
    frames = np.fromfile(folder / "frames.f32", np.float32).reshape(m["frames"], n, n)
    per_cycle = max(1, int(round(m["cycle"] / m["frameSeconds"])))
    cycle = frames[-per_cycle:] if len(frames) > per_cycle else frames
    big = Image.fromarray(np.clip(fog(base(level, BIG), cycle[0], BIG), 0, 255).astype(np.uint8))
    # Where the miasma reaches at some time in the cycle.
    worst = upscale(cycle.max(0), BIG) > 0.3
    edge = worst ^ np.roll(worst, 1, 0) | worst ^ np.roll(worst, 1, 1)
    pixels = np.asarray(big).copy()
    yy, xx = np.indices(edge.shape)
    pixels[edge & ((xx + yy) // 6 % 2 == 0)] = (255, 70, 70)
    big = Image.fromarray(pixels)
    things(big, m, BIG, True)
    routes(big, m, BIG)
    cells = []
    small_base = base(level, SMALL)
    for i in range(8):
        at = i * len(cycle) // 8
        img = Image.fromarray(np.clip(fog(small_base, cycle[at], SMALL), 0, 255).astype(np.uint8))
        things(img, m, SMALL, False)
        cells.append((at * m["frameSeconds"], img))
    side, pad, head = n * BIG, 16, 44
    cw = n * SMALL
    sheet = Image.new("RGB", (pad * 3 + side + 2 * (cw + pad), max(pad * 2 + head + side, head + pad + 4 * (cw + 24 + 6))), PAPER)
    d = ImageDraw.Draw(sheet)
    d.text((pad, 10), f"{m['Name']}   {n} × {n} m   cycle {m['cycle']:.0f} s", font=font(24), fill=INK)
    sheet.paste(big, (pad, head + pad))
    for i, (t, img) in enumerate(cells):
        x, y = pad * 2 + side + (i % 2) * (cw + pad), head + (i // 2) * (cw + 30)
        d.text((x, y), f"{t:.0f} s", font=font(16), fill=INK)
        sheet.paste(img, (x, y + 22))
    out.mkdir(parents=True, exist_ok=True)
    sheet.save(out / f"{m['id']}.png")


if __name__ == "__main__":
    source, target = Path(sys.argv[1]), Path(sys.argv[2])
    only = set(sys.argv[3:])
    for folder in sorted(source.iterdir()):
        if (folder / "map.json").exists() and (not only or folder.name in only):
            draw(folder, target)
