#!/usr/bin/env python3
"""
Generate animated KAnim package (oniutils_germfilter_kanim) for the 3x3 Germ Filter (滤菌器).

Uses:
  - /tmp/germfilter_frames/frame_000001.png .. frame_000220.png (1..65 working_pre, 65..220 working_loop)
  - Existing 'place' (300x279) and 'ui' (132x124) symbols preserved pixel-for-pixel from
    anim/assets/oniutils_germfilter/.

Key features:
  - Full-frame crop (76, 0, 1146, 720) preserves all white steam puffs, beacon glow, and slime splashes.
  - Static left/right diagram arrows (<- / ->) are cleanly masked out without clipping steam puffs.
  - Side steam clouds are alpha-matted as soft translucent white steam against dark backgrounds.
  - Subtle vertical Y-axis pumping stretch/squash (+-3% at 4 cycles/loop, feet pinned at y=0) during
    working_pre/working_loop/working_pst gives lively mechanical working feedback.
  - Packed into a single 4096x4096 RGBA PNG atlas (13x17 grid, 312x210 per frame + place + ui).
"""

from collections import deque
from concurrent.futures import ProcessPoolExecutor
import math
import os
from pathlib import Path
import struct
import sys
from typing import Tuple

import numpy as np
from PIL import Image, ImageDraw

REPO_ROOT = Path("/home/acite/projects/Oni-Utils")
FRAMES_DIR = Path("/tmp/germfilter_frames")
OUT_NAME = "oniutils_germfilter"
OUT_DIR = REPO_ROOT / "anim" / "assets" / OUT_NAME
PREVIEW_PATH = Path("/tmp/germfilter_preview.png")

PIXELS_PER_TILE = 100
BBOX_PER_PIXEL = 2.0

# Full union crop covering all 220 frames (steam puffs, top beacon, bottom drips)
CROP_BOX = (76, 0, 1146, 720)  # 1070 x 720
CROP_W = CROP_BOX[2] - CROP_BOX[0]
CROP_H = CROP_BOX[3] - CROP_BOX[1]

# Chassis reference box inside 1161x720 (aligned to existing 300x279 'place' outline)
CHASSIS_LEFT = 235
CHASSIS_TOP = 52
CHASSIS_RIGHT = 929
CHASSIS_BOT = 700
CHASSIS_W = CHASSIS_RIGHT - CHASSIS_LEFT  # 694
CHASSIS_H = CHASSIS_BOT - CHASSIS_TOP     # 648
CHASSIS_CX = (CHASSIS_LEFT + CHASSIS_RIGHT) * 0.5  # 582.0

WORLD_VIRTUAL_W = 300
WORLD_VIRTUAL_H = 279

SCALE_X = (WORLD_VIRTUAL_W * BBOX_PER_PIXEL) / float(CHASSIS_W)  # 600 / 694
SCALE_Y = (WORLD_VIRTUAL_H * BBOX_PER_PIXEL) / float(CHASSIS_H)  # 558 / 648

VIRT_FULL_W = CROP_W * SCALE_X  # ~925.07 KAnim bbox units
VIRT_FULL_H = CROP_H * SCALE_Y  # ~620.00 KAnim bbox units

# Floor-pinning & horizontal-centering offsets for CROP_BOX center relative to (CHASSIS_CX, CHASSIS_BOT)
CROP_CX = (CROP_BOX[0] + CROP_BOX[2]) * 0.5  # 611.0
CROP_CY = (CROP_BOX[1] + CROP_BOX[3]) * 0.5  # 360.0
TX_BASE = (CROP_CX - CHASSIS_CX) * SCALE_X   # +25.072 (keeps chassis center at x=0)
TY_BASE = -(CHASSIS_BOT - CROP_CY) * SCALE_Y # -292.778 (pins chassis feet at y=0)

FRAME_DST_W = 312
FRAME_DST_H = 210
NUM_FRAMES = 220

# Chassis horizontal bounds inside cropped 1070x720 image
INNER_X0 = CHASSIS_LEFT - CROP_BOX[0]   # 159
INNER_X1 = CHASSIS_RIGHT - CROP_BOX[0]  # 853
DX = INNER_X0
DY = CHASSIS_TOP - CROP_BOX[1]          # 52

# White-pocket search regions inside 1070x720 cropped frames
POCKET_REGIONS = (
    (360 + DX, 100 + DY, 505 + DX, 240 + DY),  # gap under curly hose
    (295 + DX, 505 + DY, 360 + DX, 570 + DY),  # crescent above bottom copper elbow
    (350 + DX, 290 + DY, 374 + DX, 435 + DY),  # vertical gap between glass tank and hopper
    (395 + DX, 525 + DY, 424 + DX, 562 + DY),  # gap between inner metal legs under hopper
    (471 + DX, 546 + DY, 480 + DX, 565 + DY),  # sliver between right legs above bottom pipe
    (446 + DX, 102 + DY, 474 + DX, 125 + DY),  # inner loop of upper-right curly hose
)

ARROW_MASK_CROPPED = None  # initialized per worker


def sdbm_lower(s: str) -> int:
    h = 0
    for ch in s.lower().encode("utf-8"):
        h = (ch + ((h << 6) & 0xFFFFFFFF) + ((h << 16) & 0xFFFFFFFF) - h) & 0xFFFFFFFF
    if h >= 0x80000000:
        h -= 0x100000000
    return h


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


def build_arrow_mask_cropped() -> np.ndarray:
    """Detect static <- and -> diagram arrows from frame 1 inside CROP_BOX."""
    f1 = np.array(Image.open(FRAMES_DIR / "frame_000001.png").crop(CROP_BOX).convert("RGB"), dtype=np.int32)
    h, w, _ = f1.shape
    mask = np.zeros((h, w), dtype=bool)
    # Arrow regions in original 1161x720: left (170..228, 616..660), right (934..992, 612..656)
    boxes = (
        (170 - CROP_BOX[0], 616, 228 - CROP_BOX[0], 660),
        (934 - CROP_BOX[0], 612, 992 - CROP_BOX[0], 656),
    )
    for (x0, y0, x1, y1) in boxes:
        sub = f1[y0:y1, x0:x1]
        dark = sub.min(axis=2) < 230
        mask[y0:y1, x0:x1] |= dark
    return dilate4(mask, steps=2)


def init_worker() -> None:
    global ARROW_MASK_CROPPED
    ARROW_MASK_CROPPED = build_arrow_mask_cropped()


def remove_white_bg_and_keep_puffs(img: Image.Image, arrow_mask: np.ndarray) -> Image.Image:
    """
    Remove pure-white background and side arrows cleanly while preserving:
      - Opaque chassis (including white left input port and inner highlights)
      - Translucent white/light-grey steam puffs outside the chassis
      - Crisp upper beacon rim without green halo artifacts
    """
    rgba = np.array(img.convert("RGBA"), dtype=np.uint8)
    h, w, _ = rgba.shape
    rgb = rgba[:, :, :3].astype(np.int32)

    # Erase static diagram arrows inside arrow_mask where pixels aren't bright steam puffs
    arrow_erase = arrow_mask & (rgb.max(axis=2) < 236)
    rgb[arrow_erase] = 255
    rgba[arrow_erase, :3] = 255

    r, g, b = rgb[:, :, 0], rgb[:, :, 1], rgb[:, :, 2]
    max_c = np.maximum(np.maximum(r, g), b)
    min_c = np.minimum(np.minimum(r, g), b)
    chroma = max_c - min_c
    lum = (r * 299 + g * 587 + b * 114) // 1000

    xx = np.arange(w)[None, :]
    yy = np.arange(h)[:, None]
    in_chassis = (xx >= INNER_X0) & (xx <= INNER_X1)

    # Exterior zones (sides holding steam puffs) use a strict pure-white threshold (245) so puffs survive!
    is_strict_white = (min_c >= 245) & (chroma <= 14)
    # Inside chassis: standard white + enclosed gap removal + beacon halo cleanup
    is_chassis_white = in_chassis & (min_c >= 230) & (chroma <= 24)
    is_pale_halo = (min_c >= 168) & (g >= 205) & (lum >= 196) & (g - r <= 95) & (g - b <= 95)
    # Restrict beacon halo threshold strictly above top of steel dome (yy < 167 in full crop)
    is_beacon_halo = (yy < 167) & (min_c >= 120) & (g >= 185) & (lum >= 170) & (g >= r) & (g >= b) & (g - b <= 135)

    bg_candidate = is_strict_white | is_chassis_white | is_pale_halo | is_beacon_halo
    pure_white = (min_c >= 242) & (chroma <= 16)

    visited = np.zeros((h, w), dtype=bool)
    q = deque()

    def try_seed(y: int, x: int) -> None:
        if 0 <= y < h and 0 <= x < w and not visited[y, x] and bg_candidate[y, x]:
            visited[y, x] = True
            q.append((y, x))

    for x in range(w):
        try_seed(0, x)
        try_seed(h - 1, x)
    for y in range(h):
        try_seed(y, 0)
        try_seed(y, w - 1)

    for (rx0, ry0, rx1, ry1) in POCKET_REGIONS:
        sub = pure_white[ry0:ry1, rx0:rx1]
        pys, pxs = np.where(sub)
        if len(pxs) > 0:
            mid = len(pxs) // 2
            try_seed(ry0 + int(pys[mid]), rx0 + int(pxs[mid]))

    while q:
        cy, cx = q.popleft()
        if cy > 0 and not visited[cy - 1, cx] and bg_candidate[cy - 1, cx]:
            visited[cy - 1, cx] = True
            q.append((cy - 1, cx))
        if cy + 1 < h and not visited[cy + 1, cx] and bg_candidate[cy + 1, cx]:
            visited[cy + 1, cx] = True
            q.append((cy + 1, cx))
        if cx > 0 and not visited[cy, cx - 1] and bg_candidate[cy, cx - 1]:
            visited[cy, cx - 1] = True
            q.append((cy, cx - 1))
        if cx + 1 < w and not visited[cy, cx + 1] and bg_candidate[cy, cx + 1]:
            visited[cy, cx + 1] = True
            q.append((cy, cx + 1))

    alpha = np.where(visited, 0, 255).astype(np.float32)

    ext_d1 = dilate4(visited, 1)
    ext_d2 = dilate4(ext_d1, 1)
    band1 = ext_d1 & (~visited)
    band2 = ext_d2 & (~ext_d1)

    rgbf = rgba[:, :, :3].astype(np.float32)
    lumf = lum.astype(np.float32)
    chromaf = chroma.astype(np.float32)

    # Edge feathering + decontamination strictly on chassis edges
    b1_light = in_chassis & band1 & (lumf >= 135.0) & (chromaf <= 65.0)
    if np.any(b1_light):
        t = np.clip((lumf - 135.0) / 120.0, 0.0, 1.0)
        alpha = np.where(b1_light, 235.0 * (1.0 - t) + 20.0 * t, alpha)

    b1_halo = in_chassis & band1 & (~b1_light) & (lumf >= 195.0) & (rgbf[:, :, 1] >= rgbf[:, :, 0]) & (rgbf[:, :, 1] - rgbf[:, :, 0] <= 55.0)
    if np.any(b1_halo):
        t = np.clip((lumf - 195.0) / 60.0, 0.0, 1.0)
        alpha = np.where(b1_halo, 220.0 * (1.0 - t) + 40.0 * t, alpha)

    b2_light = in_chassis & band2 & (lumf >= 195.0) & (chromaf <= 35.0)
    if np.any(b2_light):
        t = np.clip((lumf - 195.0) / 60.0, 0.0, 1.0)
        alpha = np.where(b2_light, 255.0 * (1.0 - t * 0.45), alpha)

    edge_soft = in_chassis & (band1 | band2) & (alpha > 0.0) & (alpha < 250.0)
    a_norm = np.clip(alpha / 255.0, 0.12, 1.0)[:, :, None]
    decontam = np.clip((rgbf - (1.0 - a_norm) * 255.0) / a_norm, 0.0, 255.0)
    out_rgb = np.where(edge_soft[:, :, None], decontam, rgbf)

    # Outside chassis (except opaque green slime splash on right chute which has high chroma / lower lum):
    # convert grey/white steam puffs smoothly into translucent soft white clouds!
    is_side_slime_or_ink = (~in_chassis) & (~visited) & ((chromaf > 28.0) | (lumf < 120.0))
    is_side_puff = (~in_chassis) & (~visited) & (~is_side_slime_or_ink)
    if np.any(is_side_puff):
        puff_a = np.clip((248.0 - lumf) / 62.0, 0.0, 0.86) * 255.0
        alpha = np.where(is_side_puff, puff_a, alpha)
        # Render steam puff in bright soft mist white/cool grey instead of flat dark plaster
        out_rgb[:, :, 0] = np.where(is_side_puff, 232.0, out_rgb[:, :, 0])
        out_rgb[:, :, 1] = np.where(is_side_puff, 238.0, out_rgb[:, :, 1])
        out_rgb[:, :, 2] = np.where(is_side_puff, 242.0, out_rgb[:, :, 2])

    out_rgb = np.where((alpha > 0.0)[:, :, None], out_rgb, 0.0)

    out = np.zeros_like(rgba)
    out[:, :, :3] = np.round(out_rgb).astype(np.uint8)
    out[:, :, 3] = np.round(np.clip(alpha, 0.0, 255.0)).astype(np.uint8)
    return Image.fromarray(out, mode="RGBA")


def process_one_frame(idx: int) -> Tuple[int, bytes]:
    path = FRAMES_DIR / f"frame_{idx + 1:06d}.png"
    cropped = Image.open(path).crop(CROP_BOX)
    cutout = remove_white_bg_and_keep_puffs(cropped, ARROW_MASK_CROPPED)
    resized = cutout.resize((FRAME_DST_W, FRAME_DST_H), Image.Resampling.LANCZOS)
    return idx, resized.tobytes()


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
                fr["sourceFrameNum"],
                fr["duration"],
                fr["buildImageIdx"],
                fr["cx"],
                fr["cy"],
                fr["w"],
                fr["h"],
                fr["u1"],
                fr["v1"],
                fr["u2"],
                fr["v2"],
            ))

    parts.append(struct.pack("<i", len(bld["hash_table"])))
    for kh, ks in bld["hash_table"]:
        sb = ks.encode("utf-8")
        parts.append(struct.pack("<ii", kh, len(sb)) + sb)

    return b"".join(parts)


def parse_build(blob: bytes) -> dict:
    pos = 0
    magic = blob[pos : pos + 4]
    pos += 4
    if magic != b"BILD":
        raise ValueError(f"Bad BILD magic: {magic!r}")
    ver, nsym, nframes = struct.unpack_from("<iii", blob, pos)
    pos += 12
    slen = struct.unpack_from("<i", blob, pos)[0]
    pos += 4
    bname = blob[pos : pos + slen].decode("utf-8")
    pos += slen
    symbols = []
    for _ in range(nsym):
        sym_hash = struct.unpack_from("<i", blob, pos)[0]
        pos += 4
        path_hash = 0
        if ver > 9:
            path_hash = struct.unpack_from("<i", blob, pos)[0]
            pos += 4
        col_hash, flags, nf = struct.unpack_from("<iii", blob, pos)
        pos += 12
        frames = []
        for _ in range(nf):
            sf, dur, img_idx, cx, cy, bw, bh, u1, v1, u2, v2 = struct.unpack_from("<iiiffffffff", blob, pos)
            pos += 44
            frames.append({
                "sourceFrameNum": sf, "duration": dur, "buildImageIdx": img_idx,
                "cx": cx, "cy": cy, "w": bw, "h": bh, "u1": u1, "v1": v1, "u2": u2, "v2": v2,
            })
        symbols.append({"hash": sym_hash, "path": path_hash, "colourChannel": col_hash, "flags": flags, "frames": frames})
    nh = struct.unpack_from("<i", blob, pos)[0]
    pos += 4
    hash_table = []
    for _ in range(nh):
        kh, kl = struct.unpack_from("<ii", blob, pos)
        pos += 8
        ks = blob[pos : pos + kl].decode("utf-8")
        pos += kl
        hash_table.append((kh, ks))
    if pos != len(blob):
        raise ValueError(f"BILD trailing bytes: {pos}/{len(blob)}")
    return {"ver": ver, "nframes": nframes, "name": bname, "symbols": symbols, "hash_table": hash_table}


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


def parse_anim(blob: bytes) -> dict:
    pos = 0
    magic = blob[pos : pos + 4]
    pos += 4
    if magic != b"ANIM":
        raise ValueError(f"Bad ANIM magic: {magic!r}")
    ver, nelem, nframes, nanims = struct.unpack_from("<Iiii", blob, pos)
    pos += 16
    anims = []
    for _ in range(nanims):
        sl = struct.unpack_from("<i", blob, pos)[0]
        pos += 4
        aname = blob[pos : pos + sl].decode("utf-8")
        pos += sl
        root_h, fps, nf = struct.unpack_from("<ifi", blob, pos)
        pos += 12
        frames = []
        for _ in range(nf):
            fx, fy, fw, fh, ne = struct.unpack_from("<ffffi", blob, pos)
            pos += 20
            raw_elems = blob[pos : pos + ne * 60]
            pos += ne * 60
            frames.append({"x": fx, "y": fy, "w": fw, "h": fh, "num_elems": ne, "raw_elems": raw_elems})
        anims.append({"name": aname, "root_hash": root_h, "fps": fps, "frames": frames})
    max_vis = struct.unpack_from("<i", blob, pos)[0]
    pos += 4
    nh = struct.unpack_from("<i", blob, pos)[0]
    pos += 4
    hash_table = []
    for _ in range(nh):
        kh, kl = struct.unpack_from("<ii", blob, pos)
        pos += 8
        ks = blob[pos : pos + kl].decode("utf-8")
        pos += kl
        hash_table.append((kh, ks))
    if pos != len(blob):
        raise ValueError(f"ANIM trailing bytes: {pos}/{len(blob)}")
    return {"ver": ver, "nelem": nelem, "nframes": nframes, "anims": anims, "max_vis": max_vis, "hash_table": hash_table}


def load_existing_place_and_ui() -> Tuple[Image.Image, Image.Image]:
    build_path = OUT_DIR / f"{OUT_NAME}_build.bytes"
    atlas_path = OUT_DIR / f"{OUT_NAME}_0.png"
    if not build_path.exists() or not atlas_path.exists():
        raise RuntimeError(f"Existing {build_path} / {atlas_path} required to preserve 'place' and 'ui'.")

    bld = parse_build(build_path.read_bytes())
    atlas = Image.open(atlas_path).convert("RGBA")
    tw, th = atlas.size
    hm = dict(bld["hash_table"])
    by_name = {hm[s["hash"]]: s["frames"][0] for s in bld["symbols"]}

    def crop_sym(name: str) -> Image.Image:
        fr = by_name[name]
        x0 = int(round(fr["u1"] * tw))
        y0 = int(round(fr["v1"] * th))
        x1 = int(round(fr["u2"] * tw))
        y1 = int(round(fr["v2"] * th))
        return atlas.crop((x0, y0, x1, y1)).copy()

    return crop_sym("place"), crop_sym("ui")


def make_checker(w: int, h: int, tile: int = 16) -> Image.Image:
    bg = Image.new("RGBA", (w, h), (30, 34, 42, 255))
    draw = ImageDraw.Draw(bg)
    for y in range(0, h, tile):
        for x in range(0, w, tile):
            if ((x // tile) + (y // tile)) % 2 == 0:
                draw.rectangle([x, y, x + tile - 1, y + tile - 1], fill=(46, 52, 64, 255))
    return bg


def draw_full_panel(sheet: Image.Image, draw: ImageDraw.ImageDraw, panel_x: int, floor_y: int, sprite: Image.Image, label: str) -> None:
    # Render full frame at true world proportions relative to the 3x3 grid (center at panel_x + 232)
    vw = int(round(VIRT_FULL_W * 0.5))
    vh = int(round(VIRT_FULL_H * 0.5))
    scaled = sprite.resize((vw, vh), Image.Resampling.LANCZOS)
    cx_panel = panel_x + 232
    tx_px = int(round(TX_BASE * 0.5))
    ty_px = int(round(TY_BASE * 0.5))
    sx = cx_panel + tx_px - vw // 2
    sy = floor_y + ty_px - vh // 2
    sheet.alpha_composite(scaled, (sx, sy))

    gx0 = cx_panel - 150
    gy_top = floor_y - 300
    for i in range(4):
        x = gx0 + i * PIXELS_PER_TILE
        draw.line([(x, gy_top), (x, floor_y)], fill=(120, 220, 255, 130), width=1)
        y = floor_y - i * PIXELS_PER_TILE
        draw.line([(gx0, y), (gx0 + 300, y)], fill=(120, 220, 255, 130), width=1)

    draw.rectangle([gx0 + 2, floor_y - 98, gx0 + 98, floor_y - 2], outline=(255, 255, 255, 170), width=2)
    draw.text((gx0 + 10, floor_y - 20), "IN (-1,0)", fill=(255, 255, 255, 230))
    draw.rectangle([gx0 + 202, floor_y - 98, gx0 + 298, floor_y - 2], outline=(100, 255, 120, 170), width=2)
    draw.text((gx0 + 210, floor_y - 20), "OUT (+1,0)", fill=(120, 255, 140, 230))
    draw.text((gx0, floor_y + 14), label, fill=(240, 230, 180, 255))


def render_preview(f1: Image.Image, f65: Image.Image, f150: Image.Image, place: Image.Image, ui: Image.Image) -> None:
    pad = 16
    panel_w = 464
    floor_y = 330
    canvas_w = pad + (panel_w + pad) * 3 + 320 + pad + ui.width + pad
    canvas_h = floor_y + 42
    sheet = make_checker(canvas_w, canvas_h, tile=16)
    draw = ImageDraw.Draw(sheet)

    draw_full_panel(sheet, draw, pad + (panel_w + pad) * 0, floor_y, f1, "frame 1 (off/on/pre)")
    draw_full_panel(sheet, draw, pad + (panel_w + pad) * 1, floor_y, f65, "frame 65 (loop start + puffs)")
    draw_full_panel(sheet, draw, pad + (panel_w + pad) * 2, floor_y, f150, "frame 150 (loop mid + splash)")

    px = pad + (panel_w + pad) * 3 + 10
    sheet.alpha_composite(place, (px, floor_y - place.height))
    for i in range(4):
        draw.line([(px + i * 100, floor_y - 300), (px + i * 100, floor_y)], fill=(120, 220, 255, 130), width=1)
        draw.line([(px, floor_y - i * 100), (px + 300, floor_y - i * 100)], fill=(120, 220, 255, 130), width=1)
    draw.text((px, floor_y + 14), f"place (kept): {place.width}x{place.height}", fill=(240, 230, 180, 255))

    ux = px + 320 + pad
    uy = floor_y - 150 - ui.height // 2
    draw.rectangle([ux - 1, uy - 1, ux + ui.width, uy + ui.height], outline=(180, 180, 180, 120), width=1)
    sheet.alpha_composite(ui, (ux, uy))
    draw.text((ux, floor_y + 14), f"ui (kept): {ui.width}x{ui.height}", fill=(240, 230, 180, 255))

    sheet.save(PREVIEW_PATH)
    print(f"[OK] Preview saved to {PREVIEW_PATH}")


def main() -> int:
    if not FRAMES_DIR.exists():
        print(f"ERROR: Frames directory missing: {FRAMES_DIR}", file=sys.stderr)
        return 1

    place_img, ui_img = load_existing_place_and_ui()
    print(f"Preserved place={place_img.size}, ui={ui_img.size}. Processing {NUM_FRAMES} frames ({FRAME_DST_W}x{FRAME_DST_H})...")

    workers = min(20, max(1, (os.cpu_count() or 4) - 2))
    frame_images = [None] * NUM_FRAMES
    with ProcessPoolExecutor(max_workers=workers, initializer=init_worker) as pool:
        for idx, raw_bytes in pool.map(process_one_frame, range(NUM_FRAMES), chunksize=8):
            frame_images[idx] = Image.frombytes("RGBA", (FRAME_DST_W, FRAME_DST_H), raw_bytes)

    atlas_w, atlas_h = 4096, 4096
    gutter = 2
    cell_w = FRAME_DST_W + gutter  # 314
    cell_h = FRAME_DST_H + gutter  # 212
    cols = atlas_w // cell_w       # 13 (13 * 17 = 221 slots >= 220)

    atlas = Image.new("RGBA", (atlas_w, atlas_h), (0, 0, 0, 0))
    body_frames_meta = []

    for i, fimg in enumerate(frame_images):
        col = i % cols
        row = i // cols
        px = col * cell_w
        py = row * cell_h
        assert px + FRAME_DST_W <= atlas_w and py + FRAME_DST_H <= atlas_h
        atlas.paste(fimg, (px, py))
        body_frames_meta.append({
            "sourceFrameNum": i,
            "duration": 1,
            "buildImageIdx": 0,
            "cx": 0.0,
            "cy": 0.0,
            "w": VIRT_FULL_W,
            "h": VIRT_FULL_H,
            "u1": px / float(atlas_w),
            "v1": py / float(atlas_h),
            "u2": (px + FRAME_DST_W) / float(atlas_w),
            "v2": (py + FRAME_DST_H) / float(atlas_h),
        })

    # Place 'place' (300x279) and 'ui' (132x124) below the 17 frame rows (y = 3604)
    extra_y = ((NUM_FRAMES + cols - 1) // cols) * cell_h  # 17 * 212 = 3604
    place_x, place_y = 0, extra_y
    ui_x, ui_y = place_img.width + 4, extra_y
    assert place_y + place_img.height <= atlas_h
    assert ui_x + ui_img.width <= atlas_w and ui_y + ui_img.height <= atlas_h

    atlas.paste(place_img, (place_x, place_y))
    atlas.paste(ui_img, (ui_x, ui_y))

    body_hash = sdbm_lower("body")
    place_hash = sdbm_lower("place")
    ui_hash = sdbm_lower("ui")
    root_hash = sdbm_lower(OUT_NAME)
    folder_hash = sdbm_lower("line")

    def make_single_frame_meta(px: int, py: int, w_px: int, h_px: int) -> dict:
        return {
            "sourceFrameNum": 0,
            "duration": 1,
            "buildImageIdx": 0,
            "cx": 0.0,
            "cy": 0.0,
            "w": float(w_px) * BBOX_PER_PIXEL,
            "h": float(h_px) * BBOX_PER_PIXEL,
            "u1": px / float(atlas_w),
            "v1": py / float(atlas_h),
            "u2": (px + w_px) / float(atlas_w),
            "v2": (py + h_px) / float(atlas_h),
        }

    build_data = {
        "ver": 10,
        "name": OUT_NAME,
        "symbols": [
            {
                "hash": body_hash,
                "path": body_hash,
                "colourChannel": 0,
                "flags": 0,
                "frames": body_frames_meta,
            },
            {
                "hash": place_hash,
                "path": place_hash,
                "colourChannel": 0,
                "flags": 0,
                "frames": [make_single_frame_meta(place_x, place_y, place_img.width, place_img.height)],
            },
            {
                "hash": ui_hash,
                "path": ui_hash,
                "colourChannel": 0,
                "flags": 0,
                "frames": [make_single_frame_meta(ui_x, ui_y, ui_img.width, ui_img.height)],
            },
        ],
        "hash_table": [
            (body_hash, "body"),
            (place_hash, "place"),
            (ui_hash, "ui"),
        ],
    }

    def make_elem(sym_hash: int, frame_idx: int, sx: float, sy: float, tx: float, ty: float) -> bytes:
        return struct.pack(
            "<iiii11f",
            sym_hash,
            frame_idx,
            folder_hash,
            0,
            1.0, 1.0, 1.0, 1.0,
            sx, 0.0, 0.0, sy,
            tx, ty, 0.0,
        )

    def make_body_clip(name: str, seq: list) -> dict:
        """
        Build a body animation clip with floor-pinned Y-axis squash & stretch:
        seq is list of (frame_idx, sy_offset).
        """
        frames = []
        for fi, dy_scale in seq:
            sy = 1.0 + dy_scale
            sx = 1.0 - 0.35 * dy_scale
            tx = TX_BASE * sx
            ty = TY_BASE * sy
            bw = VIRT_FULL_W * sx
            bh = VIRT_FULL_H * sy
            frames.append({
                "x": tx,
                "y": ty,
                "w": bw,
                "h": bh,
                "num_elems": 1,
                "raw_elems": make_elem(body_hash, fi, sx, sy, tx, ty),
            })
        return {
            "name": name,
            "root_hash": root_hash,
            "fps": 30.0,
            "frames": frames,
        }

    def make_static_clip(name: str, sym_hash: int, w_px: int, h_px: int) -> dict:
        ty = -float(h_px)
        bw = float(w_px) * BBOX_PER_PIXEL
        bh = float(h_px) * BBOX_PER_PIXEL
        return {
            "name": name,
            "root_hash": root_hash,
            "fps": 30.0,
            "frames": [{
                "x": 0.0,
                "y": ty,
                "w": bw,
                "h": bh,
                "num_elems": 1,
                "raw_elems": make_elem(sym_hash, 0, 1.0, 1.0, 0.0, ty),
            }],
        }

    # Subtle Y-stretch pumping effect (~ +-3.2% vertical breathing across 4 cycles per loop)
    pre_seq = []
    for k in range(65):
        env = k / 64.0
        dy_scale = 0.024 * env * math.sin(2.0 * math.pi * 1.5 * env)
        pre_seq.append((k, dy_scale))

    loop_indices = list(range(64, NUM_FRAMES))  # 156 frames (65..220)
    loop_seq = []
    for k, fi in enumerate(loop_indices):
        phase = k / float(len(loop_indices))
        dy_scale = 0.032 * math.sin(2.0 * math.pi * 4.0 * phase)
        loop_seq.append((fi, dy_scale))

    pst_indices = list(range(64, -1, -2))  # 33 frames reverse
    pst_seq = []
    for k, fi in enumerate(pst_indices):
        env = 1.0 - (k / float(max(1, len(pst_indices) - 1)))
        dy_scale = 0.020 * env * math.sin(2.0 * math.pi * (1.0 - env))
        pst_seq.append((fi, dy_scale))

    anims = [
        make_body_clip("off", [(0, 0.0)]),
        make_body_clip("on", [(0, 0.0)]),
        make_body_clip("working_pre", pre_seq),
        make_body_clip("working_loop", loop_seq),
        make_body_clip("working_pst", pst_seq),
        make_static_clip("place", place_hash, place_img.width, place_img.height),
        make_static_clip("ui", ui_hash, ui_img.width, ui_img.height),
    ]

    total_frames = sum(len(a["frames"]) for a in anims)
    total_elems = sum(fr["num_elems"] for a in anims for fr in a["frames"])

    anim_data = {
        "ver": 5,
        "nelem": total_elems,
        "nframes": total_frames,
        "anims": anims,
        "max_vis": 1,
        "hash_table": [
            (body_hash, "body"),
            (place_hash, "place"),
            (ui_hash, "ui"),
            (root_hash, OUT_NAME),
            (folder_hash, "line"),
        ],
    }

    build_bytes = write_build(build_data)
    anim_bytes = write_anim(anim_data)

    vb = parse_build(build_bytes)
    assert vb["name"] == OUT_NAME
    assert len(vb["symbols"]) == 3
    assert len(vb["symbols"][0]["frames"]) == NUM_FRAMES
    for s in vb["symbols"]:
        for fr in s["frames"]:
            assert 0.0 <= fr["u1"] < fr["u2"] <= 1.0, f"Bad U: {fr}"
            assert 0.0 <= fr["v1"] < fr["v2"] <= 1.0, f"Bad V: {fr}"

    va = parse_anim(anim_bytes)
    assert va["max_vis"] == 1
    assert va["nelem"] == total_frames
    assert va["nframes"] == total_frames
    assert {a["name"] for a in va["anims"]} == {
        "off", "on", "working_pre", "working_loop", "working_pst", "place", "ui"
    }

    OUT_DIR.mkdir(parents=True, exist_ok=True)
    atlas.save(OUT_DIR / f"{OUT_NAME}_0.png", optimize=True)
    (OUT_DIR / f"{OUT_NAME}_build.bytes").write_bytes(build_bytes)
    (OUT_DIR / f"{OUT_NAME}_anim.bytes").write_bytes(anim_bytes)

    render_preview(frame_images[0], frame_images[64], frame_images[149], place_img, ui_img)
    print(f"[OK] {OUT_NAME}: atlas={atlas_w}x{atlas_h}, body_frames={NUM_FRAMES} ({FRAME_DST_W}x{FRAME_DST_H}), place={place_img.size}, ui={ui_img.size}")
    print(f"[OK] Wrote {OUT_DIR}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
