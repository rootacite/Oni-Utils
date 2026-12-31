#!/usr/bin/env python3
"""
Slice, matte, remove ground shadows, and package 20 custom solid element KAnims
from /home/acite/Games/AVG/SS.jpeg (13 solids) and /home/acite/Games/AVG/SS2.jpeg (7 ices).

Each element receives:
  anim/assets/oniutils_solid_<key>/
    oniutils_solid_<key>_0.png         (256x256 RGBA atlas)
    oniutils_solid_<key>_build.bytes   (BILD v10)
    oniutils_solid_<key>_anim.bytes    (ANIM v5: idle1, idle2, idle3, object, ui)

Also renders a dark-checkerboard contact sheet at /tmp/solid_kanims_preview.png
for visual verification of every cutout.
"""

import collections
import struct
from pathlib import Path
from typing import List, Tuple

import numpy as np
from PIL import Image, ImageDraw

REPO_ROOT = Path("/home/acite/projects/Oni-Utils")
ANIM_OUT_ROOT = REPO_ROOT / "anim" / "assets"
PREVIEW_PATH = Path("/tmp/solid_kanims_preview.png")

SS1_PATH = Path("/home/acite/Games/AVG/SS.jpeg")
SS2_PATH = Path("/home/acite/Games/AVG/SS2.jpeg")

ATLAS_SIZE = 256
ICON_SIZE = 180          # high-detail cutout inside 256x256 atlas
BBOX_PER_PIXEL = 2.0

# (source_path, crop_box (x0,y0,x1,y1), key, label, has_black_outline, shadow_cut_ratio)
ITEMS = [
    # --- SS.jpeg (13) ---
    (SS1_PATH, (35,  22,  428,  446), "solidsulfurdioxide",     "Solid SO2",     True,  0.0),
    (SS1_PATH, (495, 22,  888,  446), "solidsulfurtrioxide",    "Solid SO3",     True,  0.0),
    (SS1_PATH, (956, 22,  1349, 446), "solidhydrogenchloride",  "Solid HCl",     True,  0.0),
    (SS1_PATH, (1417, 22, 1809, 446), "sodiumhydroxide",        "NaOH",          False, 0.878),
    (SS1_PATH, (1878, 22, 2270, 446), "sodiumsulfate",          "Na2SO4",        True,  0.0),

    (SS1_PATH, (35,  598, 427,  1022), "sodiumsulfite",         "Na2SO3",        True,  0.0),
    (SS1_PATH, (495, 598, 888,  1022), "calciumhydroxide",      "Ca(OH)2",       True,  0.0),
    (SS1_PATH, (956, 598, 1349, 1022), "sodiumcarbonate",       "Na2CO3",        True,  0.0),
    (SS1_PATH, (1417, 598, 1809, 1022), "calciumchloride",      "CaCl2",         False, 0.882),
    (SS1_PATH, (1878, 598, 2270, 1022), "solidammonia",         "Solid NH3",     True,  0.0),

    (SS1_PATH, (495, 1174, 887,  1598), "urea",                 "Urea",          True,  0.0),
    (SS1_PATH, (956, 1174, 1349, 1598), "ammoniumsulfate",      "(NH4)2SO4",     True,  0.0),
    (SS1_PATH, (1417, 1174, 1809, 1598), "ammoniumchloride",    "NH4Cl",         True,  0.0),

    # --- SS2.jpeg (7) ---
    (SS2_PATH, (282, 100,  750,  600), "sulfurousacidice",      "H2SO3 Ice",     True,  0.0),
    (SS2_PATH, (836, 100,  1304, 600), "sulfuricacidice",       "H2SO4 Ice",     True,  0.0),
    (SS2_PATH, (1384, 100, 1852, 600), "chlorineice",           "ClWater Ice",   True,  0.0),
    (SS2_PATH, (1938, 100, 2406, 600), "hydrochloricacidice",   "HCl Ice",       True,  0.0),

    (SS2_PATH, (562, 814,  1030, 1315), "sodiumhydroxideice",   "NaOHaq Ice",    False, 0.880),
    (SS2_PATH, (1110, 814, 1578, 1315), "sodiumcarbonateice",   "Na2CO3aq Ice",  True,  0.0),
    (SS2_PATH, (1658, 814, 2126, 1315), "ammoniaice",           "NH3 Ice",       True,  0.0),
]


def sdbm_lower(s: str) -> int:
    h = 0
    for ch in s.lower().encode("utf-8"):
        h = (ch + ((h << 6) & 0xFFFFFFFF) + ((h << 16) & 0xFFFFFFFF) - h) & 0xFFFFFFFF
    if h >= 0x80000000:
        h -= 0x100000000
    return h


def flood_exterior(passable: np.ndarray) -> np.ndarray:
    """4-connected flood fill starting from image border over passable cells."""
    h, w = passable.shape
    vis = np.zeros((h, w), dtype=bool)
    q = collections.deque()
    for x in range(w):
        if passable[0, x] and not vis[0, x]:
            vis[0, x] = True
            q.append((0, x))
        if passable[h - 1, x] and not vis[h - 1, x]:
            vis[h - 1, x] = True
            q.append((h - 1, x))
    for y in range(h):
        if passable[y, 0] and not vis[y, 0]:
            vis[y, 0] = True
            q.append((y, 0))
        if passable[y, w - 1] and not vis[y, w - 1]:
            vis[y, w - 1] = True
            q.append((y, w - 1))
    while q:
        y, x = q.popleft()
        if y > 0 and passable[y - 1, x] and not vis[y - 1, x]:
            vis[y - 1, x] = True; q.append((y - 1, x))
        if y + 1 < h and passable[y + 1, x] and not vis[y + 1, x]:
            vis[y + 1, x] = True; q.append((y + 1, x))
        if x > 0 and passable[y, x - 1] and not vis[y, x - 1]:
            vis[y, x - 1] = True; q.append((y, x - 1))
        if x + 1 < w and passable[y, x + 1] and not vis[y, x + 1]:
            vis[y, x + 1] = True; q.append((y, x + 1))
    return vis


def dilate4(mask: np.ndarray, steps: int = 1) -> np.ndarray:
    out = mask.copy()
    for _ in range(steps):
        nxt = out.copy()
        nxt[1:, :] |= out[:-1, :]
        nxt[:-1, :] |= out[1:, :]
        nxt[:, 1:] |= out[:, :-1]
        nxt[:, :-1] |= out[:, 1:]
        out = nxt
    return out


def erode4(mask: np.ndarray, steps: int = 1) -> np.ndarray:
    out = mask.copy()
    for _ in range(steps):
        nxt = out.copy()
        nxt[1:, :] &= out[:-1, :]
        nxt[:-1, :] &= out[1:, :]
        nxt[:, 1:] &= out[:, :-1]
        nxt[:, :-1] &= out[:, 1:]
        out = nxt
    return out


def matte_outlined(rgb: np.ndarray) -> np.ndarray:
    """
    Cut out an icon enclosed by a thick dark ink outline, removing BOTH the white background
    AND the flat grey elliptical drop shadow sitting outside/under the ink outline.
    """
    h, w, _ = rgb.shape
    f = rgb.astype(np.float32)
    lum = 0.299 * f[:, :, 0] + 0.587 * f[:, :, 1] + 0.114 * f[:, :, 2]
    # Thick black outline pixels
    dark_ink = lum < 95.0
    # Close tiny 1px AA cracks in the ink border before flood-filling exterior
    barrier = dilate4(dark_ink, steps=1)
    ext = flood_exterior(~barrier)
    # Interior enclosed by the ink outline + the ink outline itself (plus outer AA halo)
    fg_core = (~ext) | dark_ink

    # Keep only the largest connected component (drops any stray speck)
    # Recover soft AA edge strictly within 2px outside fg_core where pixel is darker than pure white
    alpha = fg_core.astype(np.float32)
    halo = dilate4(fg_core, steps=2) & (~fg_core)
    # Smoothly fade AA halo against pure white background (255 -> 0, 95 -> 1)
    # Avoid pulling in the flat grey shadow (~185..215) far from ink edge
    halo_near = dilate4(dark_ink, steps=2) & (~fg_core)
    aa_val = np.clip((242.0 - lum) / 145.0, 0.0, 1.0)
    # Restrict AA outside ink edge to thin 1px ring only on top/sides, none in bottom shadow zone
    aa_zone = dilate4(dark_ink, steps=1) & (~fg_core)
    alpha[aa_zone] = np.maximum(alpha[aa_zone], aa_val[aa_zone] * 0.85)
    # Decontaminate white fringe on AA pixels (premultiplied inversion against 255)
    out_rgb = f.copy()
    fringe = halo_near & (alpha > 0.05) & (alpha < 0.99)
    a_safe = np.maximum(alpha[fringe], 0.15)[:, None]
    out_rgb[fringe] = np.clip((f[fringe] - (1.0 - alpha[fringe])[:, None] * 255.0) / a_safe, 0.0, 255.0)

    # Zero out any isolated bottom shadow pixels that sneaked below the ink bottom curve
    ys = np.where(dark_ink.any(axis=1))[0]
    if len(ys) > 0:
        max_ink_y = int(ys[-1])
        alpha[max_ink_y + 2 :, :] = 0.0

    # Suppress remaining halo pixels that sit right inside the grey shadow ellipse
    shadow_like = (f.max(axis=2) - f.min(axis=2) < 18.0) & (lum > 155.0) & (lum < 235.0)
    shadow_outer = shadow_like & (~fg_core)
    alpha[shadow_outer] = 0.0

    rgba = np.zeros((h, w, 4), dtype=np.uint8)
    rgba[:, :, :3] = np.clip(out_rgb, 0, 255).astype(np.uint8)
    rgba[:, :, 3] = np.clip(alpha * 255.0, 0, 255).astype(np.uint8)
    return rgba


def matte_borderless(rgb: np.ndarray, shadow_cut_ratio: float) -> np.ndarray:
    """
    Cut out pale/borderless solids (NaOH, NaOHaq Ice, CaCl2) by flood-filling pure white
    exterior AND cleanly removing the flat grey elliptical drop shadow sticking out under the curve.
    """
    h, w, _ = rgb.shape
    f = rgb.astype(np.float32)
    lum = 0.299 * f[:, :, 0] + 0.587 * f[:, :, 1] + 0.114 * f[:, :, 2]
    sat = f.max(axis=2) - f.min(axis=2)

    # Pure white background (strict enough to protect pale white crystals)
    is_bg = (f.min(axis=2) >= 246.0) & (sat <= 12.0)
    ext_bg = flood_exterior(is_bg)
    fg = ~ext_bg

    # Remove the flat grey ground shadow ellipse sitting under the curved crystal bottom.
    # For each row in the lower 24%, the real crystal is convex and stays bounded by its
    # dark/grey contour pixel, while the ground shadow forms flat neutral grey wings outside
    # (lum ~ 165..235, sat < 14, low local gradient).
    gy = np.abs(np.diff(lum, axis=0, prepend=lum[:1, :]))
    gx = np.abs(np.diff(lum, axis=1, prepend=lum[:, :1]))
    grad = gy + gx
    flat_grey_shadow = (sat < 14.0) & (lum > 158.0) & (lum < 245.0) & (grad < 10.0)

    # Restrict flat shadow removal to the bottom zone (y >= 74% of crop height)
    yy = np.arange(h)[:, None]
    bottom_zone = yy >= int(round(h * 0.74))
    # Also detect the solid bottom contour barrier (the thin dark grey base edge, lum < 145)
    # Anything reachable from image bottom/sides in bottom_zone without crossing the contour edge is shadow.
    contour_barrier = lum < 145.0
    passable_shadow = (~fg) | (bottom_zone & flat_grey_shadow & (~contour_barrier))
    ext_shadow = flood_exterior(passable_shadow)
    fg = ~ext_shadow

    # Clean final 2px horizontal wing residuals below the lowest contour point
    ys_c = np.where(contour_barrier.any(axis=1))[0]
    cut_y = int(ys_c[-1]) if len(ys_c) > 0 else int(round(h * shadow_cut_ratio))
    fg[cut_y + 2 :, :] = False

    # Also shave tiny flat neutral grey corner pixels immediately outside the bottom contour
    for y in range(int(round(h * 0.76)), min(h, cut_y + 2)):
        row_c = np.where(contour_barrier[y])[0]
        if len(row_c) >= 2:
            # Everything left of leftmost contour pixel or right of rightmost contour pixel that is grey is shadow
            lx, rx = int(row_c[0]), int(row_c[-1])
            fg[y, :lx] &= ~((sat[y, :lx] < 18.0) & (lum[y, :lx] > 145.0))
            fg[y, rx + 1 :] &= ~((sat[y, rx + 1 :] < 18.0) & (lum[y, rx + 1 :] > 145.0))

    alpha = fg.astype(np.float32)
    edge = fg & (~erode4(fg, 1))
    edge_soft = np.clip((252.0 - f.min(axis=2)) / 24.0, 0.25, 1.0)
    alpha[edge] = np.where(sat[edge] < 12.0, edge_soft[edge], 1.0)

    rgba = np.zeros((h, w, 4), dtype=np.uint8)
    rgba[:, :, :3] = rgb
    rgba[:, :, 3] = np.clip(alpha * 255.0, 0, 255).astype(np.uint8)
    return rgba


def crop_and_fit(rgba: np.ndarray, size: int = ICON_SIZE, pad: int = 8) -> Tuple[Image.Image, Tuple[int, int, int]]:
    ys, xs = np.where(rgba[:, :, 3] > 24)
    if len(xs) == 0:
        raise RuntimeError("Empty cutout mask!")
    x0, x1 = int(xs.min()), int(xs.max()) + 1
    y0, y1 = int(ys.min()), int(ys.max()) + 1
    crop = Image.fromarray(rgba[y0:y1, x0:x1], "RGBA")

    # Compute representative mean color of inner opaque pixels (skip black outline)
    sub = rgba[y0:y1, x0:x1]
    lum = 0.299 * sub[:, :, 0] + 0.587 * sub[:, :, 1] + 0.114 * sub[:, :, 2]
    inner = (sub[:, :, 3] > 220) & (lum > 95)
    if inner.any():
        mc = sub[inner][:, :3].mean(axis=0)
        mean_rgb = (int(round(mc[0])), int(round(mc[1])), int(round(mc[2])))
    else:
        mean_rgb = (220, 220, 220)

    max_dim = size - pad * 2
    cw, ch = crop.size
    scale = max_dim / float(max(cw, ch))
    nw = max(1, int(round(cw * scale)))
    nh = max(1, int(round(ch * scale)))

    # Premultiplied resize prevents dark halo bleeding
    arr = np.array(crop, dtype=np.float32)
    a = arr[:, :, 3:4] / 255.0
    pm = np.concatenate([arr[:, :, :3] * a, arr[:, :, 3:4]], axis=2)
    pm_img = Image.fromarray(np.clip(pm, 0, 255).astype(np.uint8), "RGBA").resize((nw, nh), Image.Resampling.LANCZOS)
    pm_r = np.array(pm_img, dtype=np.float32)
    ar = np.maximum(pm_r[:, :, 3:4] / 255.0, 1e-4)
    out_r = np.zeros_like(pm_r)
    out_r[:, :, :3] = np.clip(pm_r[:, :, :3] / ar, 0, 255)
    out_r[:, :, 3] = pm_r[:, :, 3]
    resized = Image.fromarray(out_r.astype(np.uint8), "RGBA")

    canvas = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    canvas.paste(resized, ((size - nw) // 2, (size - nh) // 2), resized)
    return canvas, mean_rgb


def write_build(bld: dict) -> bytes:
    parts = [b"BILD"]
    total_frames = sum(len(s["frames"]) for s in bld["symbols"])
    parts.append(struct.pack("<iii", bld["ver"], len(bld["symbols"]), total_frames))
    name_bytes = bld["name"].encode("utf-8")
    parts.append(struct.pack("<i", len(name_bytes)) + name_bytes)
    for s in bld["symbols"]:
        parts.append(struct.pack("<i", s["hash"]))
        if bld["ver"] > 9:
            parts.append(struct.pack("<i", s["path"]))
        parts.append(struct.pack("<iii", s["colourChannel"], s["flags"], len(s["frames"])))
        for fr in s["frames"]:
            parts.append(struct.pack(
                "<iiiffffffff",
                fr["sourceFrameNum"], fr["duration"], fr["buildImageIdx"],
                fr["cx"], fr["cy"], fr["w"], fr["h"],
                fr["u1"], fr["v1"], fr["u2"], fr["v2"],
            ))
    parts.append(struct.pack("<i", len(bld["hash_table"])))
    for kh, ks in bld["hash_table"]:
        sb = ks.encode("utf-8")
        parts.append(struct.pack("<ii", kh, len(sb)) + sb)
    return b"".join(parts)


def write_anim(anim_data: dict) -> bytes:
    parts = [b"ANIM"]
    parts.append(struct.pack("<Iiii", anim_data["ver"], anim_data["nelem"], anim_data["nframes"], len(anim_data["anims"])))
    for a in anim_data["anims"]:
        nb = a["name"].encode("utf-8")
        parts.append(struct.pack("<i", len(nb)) + nb)
        parts.append(struct.pack("<ifi", a["root_hash"], a["fps"], len(a["frames"])))
        for fr in a["frames"]:
            parts.append(struct.pack("<ffffi", fr["x"], fr["y"], fr["w"], fr["h"], fr["num_elems"]))
            parts.append(fr["raw_elems"])
    parts.append(struct.pack("<ii", anim_data["max_vis"], len(anim_data["hash_table"])))
    for kh, ks in anim_data["hash_table"]:
        sb = ks.encode("utf-8")
        parts.append(struct.pack("<ii", kh, len(sb)) + sb)
    return b"".join(parts)


def export_solid_kanim(icon_img: Image.Image, key: str) -> None:
    name = f"oniutils_solid_{key}"
    out_dir = ANIM_OUT_ROOT / name
    out_dir.mkdir(parents=True, exist_ok=True)

    atlas = Image.new("RGBA", (ATLAS_SIZE, ATLAS_SIZE), (0, 0, 0, 0))
    px = (ATLAS_SIZE - icon_img.width) // 2
    py = (ATLAS_SIZE - icon_img.height) // 2
    atlas.paste(icon_img, (px, py), icon_img)
    atlas.save(out_dir / f"{name}_0.png")

    icon_hash = sdbm_lower("icon")
    ui_hash = sdbm_lower("ui")
    folder_hash = sdbm_lower(name)

    def frame_meta(cx: float, cy: float, w_px: int, h_px: int) -> dict:
        return {
            "sourceFrameNum": 0,
            "duration": 1,
            "buildImageIdx": 0,
            "cx": cx,
            "cy": cy,
            "w": float(w_px) * BBOX_PER_PIXEL,
            "h": float(h_px) * BBOX_PER_PIXEL,
            "u1": px / float(ATLAS_SIZE),
            "v1": py / float(ATLAS_SIZE),
            "u2": (px + w_px) / float(ATLAS_SIZE),
            "v2": (py + h_px) / float(ATLAS_SIZE),
        }

    # Build v10: 'icon' (world ore chunk) and 'ui' (inventory/menu sprite) share the crisp 180x180 cutout
    bld = {
        "ver": 10,
        "name": name,
        "symbols": [
            {"hash": icon_hash, "path": icon_hash, "colourChannel": 0, "flags": 0, "frames": [frame_meta(0.0, 0.0, icon_img.width, icon_img.height)]},
            {"hash": ui_hash,   "path": ui_hash,   "colourChannel": 0, "flags": 0, "frames": [frame_meta(0.0, 0.0, icon_img.width, icon_img.height)]},
        ],
        "hash_table": [
            (icon_hash, "icon"),
            (ui_hash, "ui"),
        ],
    }

    def make_clip(clip_name: str, sym_hash: int, scale: float, ty: float) -> dict:
        w = icon_img.width * BBOX_PER_PIXEL * scale
        h = icon_img.height * BBOX_PER_PIXEL * scale
        raw = struct.pack(
            "<iiii11f",
            sym_hash, 0, folder_hash, 0,
            1.0, 1.0, 1.0, 1.0,
            scale, 0.0, 0.0, scale,
            0.0, ty, 0.0,
        )
        return {
            "name": clip_name,
            "root_hash": sdbm_lower("root"),
            "fps": 30.0,
            "frames": [{"x": -w * 0.5, "y": ty - h * 0.5, "w": w, "h": h, "num_elems": 1, "raw_elems": raw}],
        }

    # World ore chunk sits gently on the ground; 'ui' is strictly centered at (0, 0)
    # Match ONI typical chunk visual size (~0.30..0.46 tile)
    base_scale = 0.25
    clips = [
        make_clip("idle1",  icon_hash, base_scale * 0.72, -16.0),
        make_clip("idle2",  icon_hash, base_scale * 0.90, -20.0),
        make_clip("idle3",  icon_hash, base_scale * 1.12, -25.0),
        make_clip("object", icon_hash, base_scale * 0.95, -21.0),
        make_clip("ui",     ui_hash,   0.52,               0.0),
    ]

    anim = {
        "ver": 5,
        "nelem": len(clips),
        "nframes": len(clips),
        "anims": clips,
        "max_vis": 1,
        "hash_table": [
            (sdbm_lower("root"), "root"),
            (folder_hash, name),
            (icon_hash, "icon"),
            (ui_hash, "ui"),
        ],
    }

    (out_dir / f"{name}_build.bytes").write_bytes(write_build(bld))
    (out_dir / f"{name}_anim.bytes").write_bytes(write_anim(anim))


def make_checker(w: int, h: int, sq: int = 16) -> Image.Image:
    yy, xx = np.indices((h, w))
    c = ((xx // sq) + (yy // sq)) % 2
    arr = np.where(c[:, :, None] == 0, 48, 72).astype(np.uint8)
    rgb = np.repeat(arr, 3, axis=2)
    return Image.fromarray(rgb, "RGB")


def main() -> None:
    ss1 = Image.open(SS1_PATH).convert("RGB")
    ss2 = Image.open(SS2_PATH).convert("RGB")
    src_map = {SS1_PATH: ss1, SS2_PATH: ss2}

    cols = 5
    rows = (len(ITEMS) + cols - 1) // cols
    cell_w, cell_h = 220, 230
    sheet = make_checker(cols * cell_w, rows * cell_h)
    draw = ImageDraw.Draw(sheet)

    print("=== Generated solid KAnims ===")
    for idx, (src_path, box, key, label, outlined, cut_ratio) in enumerate(ITEMS):
        rgb = np.array(src_map[src_path].crop(box), dtype=np.uint8)
        if outlined:
            rgba = matte_outlined(rgb)
        else:
            rgba = matte_borderless(rgb, cut_ratio)
        icon_img, mean_rgb = crop_and_fit(rgba)
        export_solid_kanim(icon_img, key)
        print(f"  {key:24s} | {label:14s} | outlined={str(outlined):5s} | meanRGB={mean_rgb}")

        r, c = divmod(idx, cols)
        ox = c * cell_w + (cell_w - icon_img.width) // 2
        oy = r * cell_h + 10
        sheet.paste(icon_img, (ox, oy), icon_img)
        draw.text((c * cell_w + 10, r * cell_h + cell_h - 32), f"{label} ({key[:12]})", fill=(240, 240, 240))
        draw.rectangle([c * cell_w, r * cell_h, (c + 1) * cell_w - 1, (r + 1) * cell_h - 1], outline=(90, 90, 90))

    sheet.save(PREVIEW_PATH)
    print(f"Preview saved -> {PREVIEW_PATH}")


if __name__ == "__main__":
    main()
