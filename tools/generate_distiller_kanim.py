#!/usr/bin/env python3
"""
Generate animated KAnim package (oniutils_distiller) for the 2x3 Distiller (蒸馏器).

Inputs:
  - /tmp/otl/gemini_generated_video_2_frames/frame_000001.png .. frame_000240.png
      * Pure blue chroma background (~RGB 11, 121, 239)
      * Frames 1..75   -> working_pre (startup: coil heats up, bubbles ramp, steam appears)
      * Frames 76..240 -> working_loop (steady-state distillation)
      * Reverse 75..1 (step 2) -> working_pst (cool-down back to idle 'on')
  - /tmp/distiller_place_src.jpg (white lineart on black background -> 'place' silhouette)

Output:
  - anim/assets/oniutils_distiller/oniutils_distiller_0.png (4096x4096 RGBA)
  - anim/assets/oniutils_distiller/oniutils_distiller_build.bytes (BILD v10)
  - anim/assets/oniutils_distiller/oniutils_distiller_anim.bytes (ANIM v5)
  - /tmp/distiller_kanim_preview.png (dark-checker tile-grid preview)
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
FRAMES_DIR = Path("/tmp/otl/gemini_generated_video_2_frames")
PLACE_SRC_PATH = Path("/tmp/distiller_place_src.jpg")
OUT_NAME = "oniutils_distiller"
OUT_DIR = REPO_ROOT / "anim" / "assets" / OUT_NAME
PREVIEW_PATH = Path("/tmp/distiller_kanim_preview.png")

PIXELS_PER_TILE = 100
BBOX_PER_PIXEL = 2.0

NUM_FRAMES = 240
PRE_END = 75  # 1-based frames 1..75 are working_pre; 76..240 are working_loop

# Crop covering all 240 frames with padding for steam puff and AA edges
CROP_BOX = (62, 98, 672, 1188)  # 610 x 1090
CROP_W = CROP_BOX[2] - CROP_BOX[0]
CROP_H = CROP_BOX[3] - CROP_BOX[1]

# Chassis reference box inside original 720x1280 frames
CHASSIS_LEFT = 71
CHASSIS_TOP = 108
CHASSIS_RIGHT = 660
CHASSIS_BOT = 1176
CHASSIS_W = CHASSIS_RIGHT - CHASSIS_LEFT  # 589
CHASSIS_H = CHASSIS_BOT - CHASSIS_TOP     # 1068
CHASSIS_CX = (CHASSIS_LEFT + CHASSIS_RIGHT) * 0.5  # 365.5

# Target 2x3 world size (matches 98% of 300px height -> 294px tall, ~162px wide)
WORLD_CHASSIS_H = 294.0
WORLD_SCALE_PX = WORLD_CHASSIS_H / float(CHASSIS_H)
WORLD_CHASSIS_W = CHASSIS_W * WORLD_SCALE_PX  # ~162.1 px

SCALE = WORLD_SCALE_PX * BBOX_PER_PIXEL
VIRT_FULL_W = CROP_W * SCALE
VIRT_FULL_H = CROP_H * SCALE

CROP_CX = (CROP_BOX[0] + CROP_BOX[2]) * 0.5  # 367.0
CROP_CY = (CROP_BOX[1] + CROP_BOX[3]) * 0.5  # 643.0
TX_BASE = (CROP_CX - CHASSIS_CX) * SCALE     # keeps chassis centered at x=0
TY_BASE = -(CHASSIS_BOT - CROP_CY) * SCALE   # pins chassis feet at y=0

# Atlas packing in 4096x4096: 22 cols x 11 rows = 242 slots (>= 240)
# 22 * (184 + 2) = 4092 <= 4096; 11 * (329 + 2) = 3641; leaves 455px at bottom for place + ui
FRAME_DST_W = 184
FRAME_DST_H = 329
ATLAS_W = 4096
ATLAS_H = 4096
GUTTER = 2

BG_COLOR_FALLBACK = np.array([11.2, 120.7, 239.1], dtype=np.float32)


def sdbm_lower(s: str) -> int:
    h = 0
    for ch in s.lower().encode("utf-8"):
        h = (ch + ((h << 6) & 0xFFFFFFFF) + ((h << 16) & 0xFFFFFFFF) - h) & 0xFFFFFFFF
    if h >= 0x80000000:
        h -= 0x100000000
    return h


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
    assert blob[:4] == b"BILD"
    pos += 4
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
        if ver > 9:
            pos += 4
        _, _, nf = struct.unpack_from("<iii", blob, pos)
        pos += 12
        frames = []
        for _ in range(nf):
            vals = struct.unpack_from("<iiiffffffff", blob, pos)
            pos += 44
            frames.append({"u1": vals[7], "v1": vals[8], "u2": vals[9], "v2": vals[10]})
        symbols.append({"hash": sym_hash, "frames": frames})
    nh = struct.unpack_from("<i", blob, pos)[0]
    pos += 4
    for _ in range(nh):
        _, kl = struct.unpack_from("<ii", blob, pos)
        pos += 8 + kl
    assert pos == len(blob), f"BILD trailing bytes: {pos}/{len(blob)}"
    return {"ver": ver, "name": bname, "symbols": symbols, "nframes": nframes}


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
    assert blob[:4] == b"ANIM"
    pos += 4
    ver, nelem, nframes, nanims = struct.unpack_from("<Iiii", blob, pos)
    pos += 16
    names = set()
    for _ in range(nanims):
        sl = struct.unpack_from("<i", blob, pos)[0]
        pos += 4
        names.add(blob[pos : pos + sl].decode("utf-8"))
        pos += sl
        _, _, nf = struct.unpack_from("<ifi", blob, pos)
        pos += 12
        for _ in range(nf):
            _, _, _, _, ne = struct.unpack_from("<ffffi", blob, pos)
            pos += 20 + ne * 60
    max_vis, nh = struct.unpack_from("<ii", blob, pos)
    pos += 8
    for _ in range(nh):
        _, kl = struct.unpack_from("<ii", blob, pos)
        pos += 8 + kl
    assert pos == len(blob), f"ANIM trailing bytes: {pos}/{len(blob)}"
    return {"ver": ver, "nelem": nelem, "nframes": nframes, "names": names, "max_vis": max_vis}


def dilate4(mask: np.ndarray, steps: int = 1) -> np.ndarray:
    out = mask.copy()
    for _ in range(steps):
        d = out.copy()
        d[1:, :] |= out[:-1, :]
        d[:-1, :] |= out[1:, :]
        d[:, 1:] |= out[:, :-1]
        d[:, :-1] |= out[:, 1:]
        out = d
    return out


def remove_blue_bg(rgb_img: Image.Image) -> Image.Image:
    """
    Closed-form blue-screen matting against per-frame sampled blue background (~11, 121, 239):
      - Pure background (including enclosed gaps between pipes/cables/legs) -> alpha 0
      - Translucent steam puffs & anti-aliased edges -> exact neutral alpha + color decontamination
      - Opaque building materials (olive, brass, rust, grey, orange glow, black ink) -> alpha 255
    """
    arr = np.array(rgb_img.convert("RGB"), dtype=np.float32)
    h, w, _ = arr.shape

    # Sample background color robustly from the 4 border strips of the crop
    border_samples = np.concatenate([
        arr[:4, :, :].reshape(-1, 3),
        arr[-4:, :, :].reshape(-1, 3),
        arr[:, :4, :].reshape(-1, 3),
        arr[:, -4:, :].reshape(-1, 3),
    ], axis=0)
    b_dom = border_samples[:, 2] - np.maximum(border_samples[:, 0], border_samples[:, 1])
    pure_samples = border_samples[b_dom > 80.0]
    bg = np.median(pure_samples, axis=0) if len(pure_samples) > 100 else BG_COLOR_FALLBACK

    r, g, b = arr[:, :, 0], arr[:, :, 1], arr[:, :, 2]
    max_rg = np.maximum(r, g)
    b_excess = b - max_rg
    dist = np.sqrt((r - bg[0]) ** 2 + (g - bg[1]) ** 2 + (b - bg[2]) ** 2)

    # Pure background pixels anywhere (also catches interior gaps between cables/pipes/legs)
    is_pure_bg = (dist <= 20.0) | ((b_excess >= 95.0) & (r <= bg[0] + 22.0) & (g <= bg[1] + 20.0))

    # Any pixel with meaningful blue dominance is a matte/transition candidate
    # Lower blue floor (49.0) catches dark AA blue slivers between crossed black cables
    bg_br = max(1.0, float(bg[2] - bg[0]))
    soft_alpha = np.clip(1.0 - (b - r) / bg_br, 0.0, 1.0)
    # Dark blue bleed (black ink blended over blue screen) matches ratio g/b ~= bg_g/bg_b
    is_dark_blue_edge = (b_excess > 14.0) & (r < 42.0) & (b > 45.0)
    dark_alpha = np.clip(1.0 - (b - max_rg) / max(1.0, float(bg[2] - max(bg[0], bg[1]))), 0.0, 1.0)

    is_blue_mix = (b_excess > 14.0) & (b > 49.0)
    fringe = dilate4(is_pure_bg, steps=2) & (~is_pure_bg)
    use_matte = is_blue_mix | (fringe & (b_excess > 4.0))

    alpha = np.ones((h, w), dtype=np.float32)
    alpha = np.where(use_matte, soft_alpha, alpha)
    alpha = np.where(is_dark_blue_edge, np.minimum(alpha, dark_alpha), alpha)
    alpha = np.where(is_pure_bg, 0.0, alpha)

    # Crush tiny video compression ghosts around pure blue
    alpha = np.where(alpha < 0.045, 0.0, alpha)
    alpha = np.where(alpha > 0.96, 1.0, alpha)

    # Closed-form background decontamination on semi-transparent pixels
    decontam_mask = (alpha > 0.0) & (alpha < 1.0)
    denom = np.maximum(alpha, 0.08)[:, :, None]
    fg_rgb = (arr - (1.0 - alpha[:, :, None]) * bg[None, None, :]) / denom
    out_rgb = np.where(decontam_mask[:, :, None], np.clip(fg_rgb, 0.0, 255.0), arr)

    # Translucent steam puffs over blue screen suffer magenta G-dip after decontamination;
    # lift them back to clean fluffy warm-white vapor without touching the orange pipe glow.
    is_steam_puff = decontam_mask & (b_excess > 14.0) & (b > 170.0) & (r > 48.0)
    steam_a = np.clip((r - bg[0]) / max(1.0, 232.0 - bg[0]), 0.0, 1.0)
    steam_a = np.where(steam_a < 0.045, 0.0, steam_a)
    alpha = np.where(is_steam_puff, steam_a, alpha)
    # Neutral fluffy white steam (tiny warm touch)
    out_rgb[:, :, 0] = np.where(is_steam_puff, 242.0, out_rgb[:, :, 0])
    out_rgb[:, :, 1] = np.where(is_steam_puff, 240.0, out_rgb[:, :, 1])
    out_rgb[:, :, 2] = np.where(is_steam_puff, 236.0, out_rgb[:, :, 2])

    # Final gentle blue despill strictly on foreground edge pixels touching transparency
    edge_fg = dilate4(alpha == 0.0, steps=2) & (alpha > 0.0)
    out_b = out_rgb[:, :, 2]
    out_max_rg = np.maximum(out_rgb[:, :, 0], out_rgb[:, :, 1])
    out_rgb[:, :, 2] = np.where(edge_fg & (out_b > out_max_rg + 6.0), out_max_rg + 6.0, out_b)

    # Zero RGB where fully transparent for clean PNG compression & bilinear filtering
    out_rgb = np.where((alpha > 0.0)[:, :, None], out_rgb, 0.0)

    rgba = np.empty((h, w, 4), dtype=np.uint8)
    rgba[:, :, :3] = np.round(np.clip(out_rgb, 0.0, 255.0)).astype(np.uint8)
    rgba[:, :, 3] = np.round(np.clip(alpha * 255.0, 0.0, 255.0)).astype(np.uint8)
    return Image.fromarray(rgba, mode="RGBA")


def remove_black_bg_silhouette(src_path: Path, dst_h: int) -> Tuple[Image.Image, float, float]:
    """
    Convert black-background white lineart into a clean white-on-transparent 'place' sprite
    matching oniutils_germfilter's blueprint style (ONT tints it cyan/red dynamically).
    """
    src = Image.open(src_path).convert("RGB")
    arr = np.array(src, dtype=np.float32)
    lum = 0.299 * arr[:, :, 0] + 0.587 * arr[:, :, 1] + 0.114 * arr[:, :, 2]

    # Tight crop to visible lines
    ys, xs = np.where(lum > 35.0)
    pad = 6
    y0 = max(0, int(ys.min()) - pad)
    y1 = min(arr.shape[0], int(ys.max()) + 1 + pad)
    x0 = max(0, int(xs.min()) - pad)
    x1 = min(arr.shape[1], int(xs.max()) + 1 + pad)
    lum_crop = lum[y0:y1, x0:x1]

    # Map luminance smoothly to alpha (0 below 14, 1 above 190, slight gamma boost for thin hatching)
    alpha_f = np.clip((lum_crop - 14.0) / (190.0 - 14.0), 0.0, 1.0)
    alpha_f = np.where(alpha_f > 0.0, np.power(alpha_f, 0.85), 0.0)
    alpha_u8 = np.round(alpha_f * 255.0).astype(np.uint8)

    rgba = np.zeros((lum_crop.shape[0], lum_crop.shape[1], 4), dtype=np.uint8)
    nz = alpha_u8 > 0
    rgba[nz, 0] = 255
    rgba[nz, 1] = 255
    rgba[nz, 2] = 255
    rgba[:, :, 3] = alpha_u8

    img = Image.fromarray(rgba, mode="RGBA")
    # Preserve aspect ratio, pin virtual height to WORLD_CHASSIS_H (294.0 px)
    world_h = WORLD_CHASSIS_H
    world_w = world_h * (img.width / float(img.height))
    dst_w = max(1, int(round(dst_h * (img.width / float(img.height)))))
    return img.resize((dst_w, dst_h), Image.Resampling.LANCZOS), world_w, world_h


def process_one_frame(idx: int) -> Tuple[int, bytes]:
    fp = FRAMES_DIR / f"frame_{idx + 1:06d}.png"
    img = Image.open(fp).crop(CROP_BOX)
    keyed = remove_blue_bg(img)
    resized = keyed.resize((FRAME_DST_W, FRAME_DST_H), Image.Resampling.LANCZOS)
    return idx, resized.tobytes()


def make_checker(w: int, h: int, sq: int = 16) -> Image.Image:
    yy, xx = np.indices((h, w))
    c = ((xx // sq) + (yy // sq)) % 2
    img = np.zeros((h, w, 4), dtype=np.uint8)
    img[c == 0] = (34, 40, 48, 255)
    img[c == 1] = (48, 56, 66, 255)
    return Image.fromarray(img, mode="RGBA")


def draw_panel(sheet: Image.Image, draw: ImageDraw.ImageDraw, ox: int, floor_y: int, sprite: Image.Image, is_place: bool, place_w: float, place_h: float, label: str):
    gw = 2 * PIXELS_PER_TILE
    gh = 3 * PIXELS_PER_TILE
    cx = ox + gw // 2

    if is_place:
        scaled = sprite.resize((max(1, int(round(place_w))), max(1, int(round(place_h)))), Image.Resampling.LANCZOS)
        # Tint light cyan like ONI placement ghost
        tint = Image.new("RGBA", scaled.size, (120, 220, 255, 255))
        tinted = Image.composite(tint, Image.new("RGBA", scaled.size, (0, 0, 0, 0)), scaled.split()[3])
        px = cx - scaled.width // 2
        py = floor_y - scaled.height
        sheet.alpha_composite(tinted, (px, py))
    else:
        vw = int(round(VIRT_FULL_W * 0.5))
        vh = int(round(VIRT_FULL_H * 0.5))
        scaled = sprite.resize((vw, vh), Image.Resampling.LANCZOS)
        tx_px = int(round(TX_BASE * 0.5))
        ty_px = int(round(TY_BASE * 0.5))
        px = cx + tx_px - vw // 2
        py = floor_y + ty_px - vh // 2
        sheet.alpha_composite(scaled, (px, py))

    # Draw 2x3 tile grid
    for i in range(3):
        x = ox + i * PIXELS_PER_TILE
        draw.line([(x, floor_y - gh), (x, floor_y)], fill=(120, 210, 255, 140), width=1)
    for j in range(4):
        y = floor_y - j * PIXELS_PER_TILE
        draw.line([(ox, y), (ox + gw, y)], fill=(120, 210, 255, 140), width=1)

    draw.text((ox, floor_y + 10), label, fill=(240, 235, 200, 255))


def main() -> int:
    if not FRAMES_DIR.exists():
        print(f"ERROR: Frames directory missing: {FRAMES_DIR}", file=sys.stderr)
        return 1
    if not PLACE_SRC_PATH.exists():
        print(f"ERROR: Place silhouette missing: {PLACE_SRC_PATH}", file=sys.stderr)
        return 1

    print(f"Processing {NUM_FRAMES} frames ({FRAME_DST_W}x{FRAME_DST_H}) from {FRAMES_DIR}...")
    workers = min(20, max(1, (os.cpu_count() or 4) - 2))
    frame_images = [None] * NUM_FRAMES
    with ProcessPoolExecutor(max_workers=workers) as pool:
        for idx, raw in pool.map(process_one_frame, range(NUM_FRAMES), chunksize=8):
            frame_images[idx] = Image.frombytes("RGBA", (FRAME_DST_W, FRAME_DST_H), raw)

    # Build 'place' silhouette (stored at ~430px tall -> ~1.46x world res inside remaining 455px strip)
    place_img, place_world_w, place_world_h = remove_black_bg_silhouette(PLACE_SRC_PATH, dst_h=430)

    # Build crisp 'ui' icon from frame 0 keyed cutout (full color)
    ui_full = remove_blue_bg(Image.open(FRAMES_DIR / "frame_000001.png").crop(CROP_BOX))
    ui_bbox = ui_full.split()[3].getbbox()
    ui_tight = ui_full.crop(ui_bbox)
    ui_scale = min(140.0 / ui_tight.width, 140.0 / ui_tight.height)
    ui_img = ui_tight.resize(
        (max(1, int(round(ui_tight.width * ui_scale))), max(1, int(round(ui_tight.height * ui_scale)))),
        Image.Resampling.LANCZOS,
    )

    cell_w = FRAME_DST_W + GUTTER  # 186
    cell_h = FRAME_DST_H + GUTTER  # 331
    cols = ATLAS_W // cell_w       # 22
    rows = (NUM_FRAMES + cols - 1) // cols  # 11
    assert cols * rows >= NUM_FRAMES

    atlas = Image.new("RGBA", (ATLAS_W, ATLAS_H), (0, 0, 0, 0))
    body_frames_meta = []
    for i, fimg in enumerate(frame_images):
        col = i % cols
        row = i // cols
        px = col * cell_w
        py = row * cell_h
        assert px + FRAME_DST_W <= ATLAS_W and py + FRAME_DST_H <= ATLAS_H
        atlas.paste(fimg, (px, py))
        body_frames_meta.append({
            "sourceFrameNum": i,
            "duration": 1,
            "buildImageIdx": 0,
            "cx": 0.0,
            "cy": 0.0,
            "w": VIRT_FULL_W,
            "h": VIRT_FULL_H,
            "u1": px / float(ATLAS_W),
            "v1": py / float(ATLAS_H),
            "u2": (px + FRAME_DST_W) / float(ATLAS_W),
            "v2": (py + FRAME_DST_H) / float(ATLAS_H),
        })

    extra_y = rows * cell_h + GUTTER
    place_x, place_y = 0, extra_y
    ui_x, ui_y = place_img.width + 8, extra_y
    assert place_y + place_img.height <= ATLAS_H, f"place overflows atlas: {place_y + place_img.height}"
    assert ui_x + ui_img.width <= ATLAS_W and ui_y + ui_img.height <= ATLAS_H
    atlas.paste(place_img, (place_x, place_y))
    atlas.paste(ui_img, (ui_x, ui_y))

    body_hash = sdbm_lower("body")
    place_hash = sdbm_lower("place")
    ui_hash = sdbm_lower("ui")
    root_hash = sdbm_lower(OUT_NAME)
    folder_hash = sdbm_lower("line")

    def make_single_meta(px: int, py: int, img_w: int, img_h: int, virt_w: float, virt_h: float) -> dict:
        return {
            "sourceFrameNum": 0,
            "duration": 1,
            "buildImageIdx": 0,
            "cx": 0.0,
            "cy": 0.0,
            "w": virt_w * BBOX_PER_PIXEL,
            "h": virt_h * BBOX_PER_PIXEL,
            "u1": px / float(ATLAS_W),
            "v1": py / float(ATLAS_H),
            "u2": (px + img_w) / float(ATLAS_W),
            "v2": (py + img_h) / float(ATLAS_H),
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
                "frames": [make_single_meta(place_x, place_y, place_img.width, place_img.height, place_world_w, place_world_h)],
            },
            {
                "hash": ui_hash,
                "path": ui_hash,
                "colourChannel": 0,
                "flags": 0,
                "frames": [make_single_meta(ui_x, ui_y, ui_img.width, ui_img.height, float(ui_img.width), float(ui_img.height))],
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
        seq is list of (frame_idx, dy_scale).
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

    def make_static_clip(name: str, sym_hash: int, virt_w: float, virt_h: float) -> dict:
        ty = -float(virt_h)
        bw = float(virt_w) * BBOX_PER_PIXEL
        bh = float(virt_h) * BBOX_PER_PIXEL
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

    pre_indices = list(range(0, PRE_END))                 # frames 1..75 (75 frames)
    loop_indices = list(range(PRE_END, NUM_FRAMES))       # frames 76..240 (165 frames)
    pst_indices = list(range(PRE_END - 1, -1, -2))        # reverse 75..1 step 2 (38 frames)

    # Floor-pinned Y-axis breathing matching oniutils_germfilter (+-3.2%, 4 cycles/loop)
    pre_seq = []
    for k, fi in enumerate(pre_indices):
        env = k / float(max(1, len(pre_indices) - 1))
        dy_scale = 0.024 * env * math.sin(2.0 * math.pi * 1.5 * env)
        pre_seq.append((fi, dy_scale))

    loop_seq = []
    for k, fi in enumerate(loop_indices):
        phase = k / float(len(loop_indices))
        dy_scale = 0.032 * math.sin(2.0 * math.pi * 4.0 * phase)
        loop_seq.append((fi, dy_scale))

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
        make_static_clip("place", place_hash, place_world_w, place_world_h),
        make_static_clip("ui", ui_hash, float(ui_img.width), float(ui_img.height)),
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
    assert len(vb["symbols"][0]["frames"]) == NUM_FRAMES
    for s in vb["symbols"]:
        for fr in s["frames"]:
            assert 0.0 <= fr["u1"] < fr["u2"] <= 1.0
            assert 0.0 <= fr["v1"] < fr["v2"] <= 1.0

    va = parse_anim(anim_bytes)
    assert va["max_vis"] == 1
    assert va["nelem"] == total_frames
    assert va["nframes"] == total_frames
    assert va["names"] == {"off", "on", "working_pre", "working_loop", "working_pst", "place", "ui"}

    OUT_DIR.mkdir(parents=True, exist_ok=True)
    atlas.save(OUT_DIR / f"{OUT_NAME}_0.png", optimize=True)
    (OUT_DIR / f"{OUT_NAME}_build.bytes").write_bytes(build_bytes)
    (OUT_DIR / f"{OUT_NAME}_anim.bytes").write_bytes(anim_bytes)

    # Render contact-sheet preview
    pad = 24
    panel_w = 200
    floor_y = 330
    cw = pad + (panel_w + pad) * 5 + 160 + pad
    ch = floor_y + 42
    sheet = make_checker(cw, ch, sq=16)
    draw = ImageDraw.Draw(sheet)

    draw_panel(sheet, draw, pad + (panel_w + pad) * 0, floor_y, frame_images[0], False, 0, 0, "frame 1 (off/on)")
    draw_panel(sheet, draw, pad + (panel_w + pad) * 1, floor_y, frame_images[74], False, 0, 0, "frame 75 (pre end)")
    draw_panel(sheet, draw, pad + (panel_w + pad) * 2, floor_y, frame_images[149], False, 0, 0, "frame 150 (loop)")
    draw_panel(sheet, draw, pad + (panel_w + pad) * 3, floor_y, frame_images[239], False, 0, 0, "frame 240 (end)")
    draw_panel(sheet, draw, pad + (panel_w + pad) * 4, floor_y, place_img, True, place_world_w, place_world_h, "place (cyan tint)")

    ux = pad + (panel_w + pad) * 5 + (160 - ui_img.width) // 2
    uy = floor_y - 150 - ui_img.height // 2
    sheet.alpha_composite(ui_img, (ux, uy))
    draw.rectangle([ux - 1, uy - 1, ux + ui_img.width, uy + ui_img.height], outline=(180, 180, 180, 120), width=1)
    draw.text((pad + (panel_w + pad) * 5, floor_y + 10), f"ui {ui_img.width}x{ui_img.height}", fill=(240, 235, 200, 255))

    sheet.save(PREVIEW_PATH)
    print(f"[OK] {OUT_NAME}: atlas={ATLAS_W}x{ATLAS_H}, body={NUM_FRAMES}x({FRAME_DST_W}x{FRAME_DST_H}), place={place_img.size} (world {place_world_w:.1f}x{place_world_h:.1f}), ui={ui_img.size}")
    print(f"[OK] Clips: pre={len(pre_indices)}, loop={len(loop_indices)}, pst={len(pst_indices)}, total_frames={total_frames}")
    print(f"[OK] Preview saved to {PREVIEW_PATH}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
