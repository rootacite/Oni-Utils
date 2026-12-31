#!/usr/bin/env python3
"""
Generate animated KAnim package (oniutils_coldstorage) for the 3x3 Cold Storage (冷库).

Inputs:
  - /tmp/otl/7_frames/frame_000001.png .. frame_000130.png
      * 1280x720 landscape, azure chroma background (~RGB 12, 156, 243)
      * Closed vault (frames 1..55): x=[332..949], y=[52..639] (617 x 587)
      * Active door swing: frames 56..98 (43 frames)
      * Open vault (frames 99..130): x=[252..1027], y=[52..639] (775 x 587)
      * NOTE: Top-left cyan indicator tube (RGB ~95, 140, 146 .. 226, 248, 254)
        is protected via fringe-restricted matting touching pure azure bg only!
      * We sample frames 56..98 step 2 (22 frames) at 45 fps (~0.49 s brisk swing):
          - closed       : frame 1 (static)
          - open         : frame 130 (static)
          - opening      : 56..98 step 2 (22 frames, ~0.49 s)
          - closing      : reverse of opening (22 frames, ~0.49 s)
          - twitch_closed: 7 frames elastic Y/X pulse on closed frame (auto-sweeper)
          - twitch_open  : 7 frames elastic Y/X pulse on open frame (auto-sweeper)
          - place        : blueprint lineart from closed cutout
          - ui           : crisp icon from closed cutout

Output:
  - anim/assets/oniutils_coldstorage/oniutils_coldstorage_0.png (2048x2048 RGBA)
  - anim/assets/oniutils_coldstorage/oniutils_coldstorage_build.bytes (BILD v10)
  - anim/assets/oniutils_coldstorage/oniutils_coldstorage_anim.bytes (ANIM v5)
  - /tmp/coldstorage_kanim_preview.png (dark-checker 3x3 tile-grid preview)
"""

import math
from pathlib import Path
import struct
import sys
from typing import List, Tuple

import numpy as np
from PIL import Image, ImageDraw

REPO_ROOT = Path("/home/acite/projects/Oni-Utils")
FRAMES_DIR = Path("/tmp/otl/7_frames")
OUT_NAME = "oniutils_coldstorage"
OUT_DIR = REPO_ROOT / "anim" / "assets" / OUT_NAME
PREVIEW_PATH = Path("/tmp/coldstorage_kanim_preview.png")

PIXELS_PER_TILE = 100
BBOX_PER_PIXEL = 2.0

# Exact measured bounds across closed & open states:
#   Closed chassis: x=[332..949], y=[52..639] (617 x 587)
#   Open doors max: x=[252..1027], y=[52..639] (775 x 587)
CLOSED_H = 639 - 52  # 587
CENTER_X = (332 + 949) * 0.5  # 640.5
FLOOR_Y = 639.0

# Symmetric crop box capturing open doors with clean padding
CROP_BOX = (240, 42, 1040, 650)  # 800 x 608 (aspect 1.3158)
CROP_W = CROP_BOX[2] - CROP_BOX[0]
CROP_H = CROP_BOX[3] - CROP_BOX[1]

# World sizing: make closed vault body (~587 px tall, ~617 px wide) fill a crisp 3x3 footprint!
# Open doors swing naturally outside the 3x3 frame slightly (just like real vault doors).
WORLD_CHASSIS_H = 296.0
WORLD_SCALE_PX = WORLD_CHASSIS_H / float(CLOSED_H)
SCALE = WORLD_SCALE_PX * BBOX_PER_PIXEL

VIRT_FULL_W = CROP_W * SCALE
VIRT_FULL_H = CROP_H * SCALE

CROP_CX = (CROP_BOX[0] + CROP_BOX[2]) * 0.5  # 640.0
CROP_CY = (CROP_BOX[1] + CROP_BOX[3]) * 0.5  # 346.0
TX_BASE = (CROP_CX - CENTER_X) * SCALE
TY_BASE = -(FLOOR_Y - CROP_CY) * SCALE

# Selected frame indices (1-based) to pack:
#   slot 0: frame 1 (closed)
#   slots 1..22: frames 56..98 step 2 (22 brisk door-swing frames)
#   slot 23: frame 130 (open)
# Total = 24 unique body frames -> packs super crisply in 2048x2048!
SWING_FRAMES_1B = list(range(56, 99, 2))  # 56,58,...,98 -> 22 frames
FRAME_LIST_1B = [1] + SWING_FRAMES_1B + [130]  # 24 frames total
NUM_BODY = len(FRAME_LIST_1B)
CLOSED_SLOT = 0
OPEN_SLOT = NUM_BODY - 1

# Atlas layout: 2048x2048, 5 cols x 5 rows = 25 slots (>= 24)
# 5 * (396 + 4) = 2000 <= 2048; 5 * (301 + 4) = 1525; leaves 523px at bottom for place + ui!
FRAME_DST_W = 396
FRAME_DST_H = 301  # 396 / 301 = 1.3156 ~= 800 / 608
ATLAS_W = 2048
ATLAS_H = 2048
GUTTER = 4

BG_COLOR_FALLBACK = np.array([12.0, 156.0, 243.0], dtype=np.float32)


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


def remove_azure_bg(rgb_img: Image.Image) -> np.ndarray:
    """
    Fringe-restricted chroma key against pure azure bg (~12, 156, 243).
    Only pixels touching pure saturated azure bg are soft-matted/despilled so
    the interior cyan light bar and metallic panels stay 100% opaque.
    """
    arr = np.array(rgb_img.convert("RGB"), dtype=np.float32)
    h, w, _ = arr.shape

    border = np.concatenate([
        arr[:8, :8, :].reshape(-1, 3),
        arr[:8, -8:, :].reshape(-1, 3),
        arr[-8:, :8, :].reshape(-1, 3),
        arr[-8:, -8:, :].reshape(-1, 3),
        arr[:4, :, :].reshape(-1, 3),
    ], axis=0)
    sat = border[:, 2] - border[:, 0]
    pure = border[sat > 150.0]
    bg = np.median(pure, axis=0) if len(pure) > 100 else BG_COLOR_FALLBACK

    r, g, b = arr[:, :, 0], arr[:, :, 1], arr[:, :, 2]
    dist = np.sqrt((r - bg[0]) ** 2 + (g - bg[1]) ** 2 + (b - bg[2]) ** 2)
    b_minus_r = b - r

    # Pure azure background: bright blue, very low red (cyan light bar has R >= 95 -> immune!)
    is_pure_bg = (dist <= 34.0) | ((b_minus_r >= 170.0) & (r <= bg[0] + 32.0) & (g >= bg[1] - 40.0))

    fringe = dilate4(is_pure_bg, steps=3) & (~is_pure_bg)
    denom_br = max(1.0, float(bg[2] - bg[0]))
    soft_alpha = np.clip(1.0 - b_minus_r / denom_br, 0.0, 1.0)
    max_rg = np.maximum(r, g)
    is_dark_edge = fringe & ((b - max_rg) > 18.0) & (r < 45.0) & (b > 55.0)
    dark_alpha = np.clip(1.0 - (b - max_rg) / max(1.0, float(bg[2] - max(bg[0], bg[1]))), 0.0, 1.0)

    use_matte = fringe & (b_minus_r > 25.0)
    alpha = np.ones((h, w), dtype=np.float32)
    alpha = np.where(use_matte, soft_alpha, alpha)
    alpha = np.where(is_dark_edge, np.minimum(alpha, dark_alpha), alpha)
    alpha = np.where(is_pure_bg, 0.0, alpha)

    alpha = np.where(alpha < 0.05, 0.0, alpha)
    alpha = np.where(alpha > 0.96, 1.0, alpha)

    decontam = (alpha > 0.0) & (alpha < 1.0)
    denom = np.maximum(alpha, 0.08)[:, :, None]
    fg_rgb = (arr - (1.0 - alpha[:, :, None]) * bg[None, None, :]) / denom
    out_rgb = np.where(decontam[:, :, None], np.clip(fg_rgb, 0.0, 255.0), arr)

    # Despill strictly on foreground pixels touching transparency
    edge_fg = dilate4(alpha == 0.0, steps=2) & (alpha > 0.0)
    out_b = out_rgb[:, :, 2]
    out_max_rg = np.maximum(out_rgb[:, :, 0], out_rgb[:, :, 1])
    out_rgb[:, :, 2] = np.where(edge_fg & (out_b > out_max_rg + 8.0), out_max_rg + 8.0, out_b)
    out_rgb = np.where((alpha > 0.0)[:, :, None], out_rgb, 0.0)

    rgba = np.empty((h, w, 4), dtype=np.uint8)
    rgba[:, :, :3] = np.round(np.clip(out_rgb, 0.0, 255.0)).astype(np.uint8)
    rgba[:, :, 3] = np.round(np.clip(alpha * 255.0, 0.0, 255.0)).astype(np.uint8)
    return rgba


def generate_blueprint_place(ref_crop_rgba: np.ndarray, dst_h: int) -> Tuple[Image.Image, float, float]:
    rgb = ref_crop_rgba[:, :, :3].astype(np.float32)
    alpha = ref_crop_rgba[:, :, 3].astype(np.float32) / 255.0
    lum = 0.299 * rgb[:, :, 0] + 0.587 * rgb[:, :, 1] + 0.114 * rgb[:, :, 2]

    p = np.pad(lum, 1, mode="edge")
    gx = (p[:-2, 2:] + 2.0 * p[1:-1, 2:] + p[2:, 2:]) - (p[:-2, :-2] + 2.0 * p[1:-1, :-2] + p[2:, :-2])
    gy = (p[2:, :-2] + 2.0 * p[2:, 1:-1] + p[2:, 2:]) - (p[:-2, :-2] + 2.0 * p[:-2, 1:-1] + p[:-2, 2:])
    grad = np.hypot(gx, gy)

    ink = np.clip((75.0 - lum) / 55.0, 0.0, 1.0) * alpha

    ap = np.pad(alpha, 1, mode="constant")
    agx = (ap[:-2, 2:] + 2.0 * ap[1:-1, 2:] + ap[2:, 2:]) - (ap[:-2, :-2] + 2.0 * ap[1:-1, :-2] + ap[2:, :-2])
    agy = (ap[2:, :-2] + 2.0 * ap[2:, 1:-1] + ap[2:, 2:]) - (ap[:-2, :-2] + 2.0 * ap[:-2, 1:-1] + ap[:-2, 2:])
    outer = np.clip(np.hypot(agx, agy) * 0.6, 0.0, 1.0)

    edge_line = np.clip((grad - 42.0) / 140.0, 0.0, 1.0) * alpha
    line_a = np.maximum.reduce([edge_line * 0.95, ink * 0.85, outer * 1.0])
    line_a = np.maximum(line_a, alpha * 0.14)

    ys, xs = np.where(alpha > 0.1)
    pad = 4
    y0 = max(0, int(ys.min()) - pad)
    y1 = min(alpha.shape[0], int(ys.max()) + 1 + pad)
    x0 = max(0, int(xs.min()) - pad)
    x1 = min(alpha.shape[1], int(xs.max()) + 1 + pad)
    la = line_a[y0:y1, x0:x1]

    rgba = np.zeros((la.shape[0], la.shape[1], 4), dtype=np.uint8)
    alpha_u8 = np.round(np.clip(la * 255.0, 0.0, 255.0)).astype(np.uint8)
    nz = alpha_u8 > 0
    rgba[nz, 0] = 255
    rgba[nz, 1] = 255
    rgba[nz, 2] = 255
    rgba[:, :, 3] = alpha_u8

    img = Image.fromarray(rgba, mode="RGBA")
    world_h = WORLD_CHASSIS_H
    world_w = world_h * (img.width / float(img.height))
    dst_w = max(1, int(round(dst_h * (img.width / float(img.height)))))
    return img.resize((dst_w, dst_h), Image.Resampling.LANCZOS), world_w, world_h


def make_checker(w: int, h: int, sq: int = 16) -> Image.Image:
    yy, xx = np.indices((h, w))
    c = ((xx // sq) + (yy // sq)) % 2
    img = np.zeros((h, w, 4), dtype=np.uint8)
    img[c == 0] = (34, 40, 48, 255)
    img[c == 1] = (48, 56, 66, 255)
    return Image.fromarray(img, mode="RGBA")


def draw_panel(
    sheet: Image.Image,
    draw: ImageDraw.ImageDraw,
    ox: int,
    floor_y: int,
    sprite: Image.Image,
    is_place: bool,
    place_w: float,
    place_h: float,
    label: str,
) -> None:
    gw = 3 * PIXELS_PER_TILE
    gh = 3 * PIXELS_PER_TILE
    cx = ox + gw // 2

    if is_place:
        scaled = sprite.resize((max(1, int(round(place_w))), max(1, int(round(place_h)))), Image.Resampling.LANCZOS)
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

    for i in range(4):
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

    print(f"Keying & packing {NUM_BODY} selected frames ({FRAME_DST_W}x{FRAME_DST_H})...")
    frame_images: List[Image.Image] = []
    closed_crop_rgba = None

    for idx_in_list, fnum in enumerate(FRAME_LIST_1B):
        fp = FRAMES_DIR / f"frame_{fnum:06d}.png"
        keyed_u8 = remove_azure_bg(Image.open(fp))
        cropped = Image.fromarray(keyed_u8, mode="RGBA").crop(CROP_BOX)
        if idx_in_list == 0:
            closed_crop_rgba = np.array(cropped, dtype=np.uint8)
        resized = cropped.resize((FRAME_DST_W, FRAME_DST_H), Image.Resampling.LANCZOS)
        frame_images.append(resized)

    place_img, place_world_w, place_world_h = generate_blueprint_place(closed_crop_rgba, dst_h=400)

    ui_full = Image.fromarray(closed_crop_rgba, mode="RGBA")
    ui_bbox = ui_full.split()[3].getbbox()
    ui_tight = ui_full.crop(ui_bbox)
    ui_scale = min(140.0 / ui_tight.width, 140.0 / ui_tight.height)
    ui_img = ui_tight.resize(
        (max(1, int(round(ui_tight.width * ui_scale))), max(1, int(round(ui_tight.height * ui_scale)))),
        Image.Resampling.LANCZOS,
    )

    cell_w = FRAME_DST_W + GUTTER  # 400
    cell_h = FRAME_DST_H + GUTTER  # 305
    cols = ATLAS_W // cell_w       # 5
    rows = (NUM_BODY + cols - 1) // cols  # 5
    assert cols * rows >= NUM_BODY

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
    ui_x, ui_y = place_img.width + 12, extra_y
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

    def make_body_clip(name: str, seq: list, fps: float = 45.0) -> dict:
        frames = []
        for fi, dy_scale in seq:
            sy = 1.0 + dy_scale
            sx = 1.0 - 0.5 * dy_scale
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
            "fps": fps,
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

    open_seq = [(i, 0.0) for i in range(CLOSED_SLOT, OPEN_SLOT + 1)]    # 24 frames @ 45fps = 0.53s brisk open!
    close_seq = [(i, 0.0) for i in range(OPEN_SLOT, CLOSED_SLOT - 1, -1)]  # 24 frames @ 45fps = 0.53s brisk close!

    # Auto-sweeper "twitch" pulse (floor-pinned squash & stretch, ~0.23s @ 30fps)
    twitch_curve = [0.0, 0.045, -0.025, 0.018, -0.008, 0.003, 0.0]
    twitch_closed = [(CLOSED_SLOT, dy) for dy in twitch_curve]
    twitch_open = [(OPEN_SLOT, dy) for dy in twitch_curve]

    anims = [
        make_body_clip("closed", [(CLOSED_SLOT, 0.0)], fps=30.0),
        make_body_clip("open", [(OPEN_SLOT, 0.0)], fps=30.0),
        make_body_clip("opening", open_seq, fps=45.0),
        make_body_clip("closing", close_seq, fps=45.0),
        make_body_clip("twitch_closed", twitch_closed, fps=30.0),
        make_body_clip("twitch_open", twitch_open, fps=30.0),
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
    assert len(vb["symbols"][0]["frames"]) == NUM_BODY
    va = parse_anim(anim_bytes)
    assert va["max_vis"] == 1
    assert va["nelem"] == total_frames
    assert va["nframes"] == total_frames

    OUT_DIR.mkdir(parents=True, exist_ok=True)
    atlas.save(OUT_DIR / f"{OUT_NAME}_0.png", optimize=True)
    (OUT_DIR / f"{OUT_NAME}_build.bytes").write_bytes(build_bytes)
    (OUT_DIR / f"{OUT_NAME}_anim.bytes").write_bytes(anim_bytes)

    # Preview contact sheet (with extra side margin so open doors are fully visible!)
    pad = 54
    panel_w = 300
    floor_y = 330
    cw = pad + (panel_w + pad) * 3 + 170 + pad
    ch = (floor_y + 44) * 2
    sheet = make_checker(cw, ch, sq=16)
    draw = ImageDraw.Draw(sheet)

    draw_panel(sheet, draw, pad + (panel_w + pad) * 0, floor_y, frame_images[0], False, 0, 0, "closed (frame 1)")
    draw_panel(sheet, draw, pad + (panel_w + pad) * 1, floor_y, frame_images[NUM_BODY // 2], False, 0, 0, "mid swing")
    draw_panel(sheet, draw, pad + (panel_w + pad) * 2, floor_y, frame_images[-1], False, 0, 0, "open (frame 130)")

    fy2 = floor_y + floor_y + 44
    draw_panel(sheet, draw, pad + (panel_w + pad) * 0, fy2, place_img, True, place_world_w, place_world_h, "place (auto edge)")

    ux = pad + (panel_w + pad) * 3 + (170 - ui_img.width) // 2
    uy = floor_y - 150 - ui_img.height // 2
    sheet.alpha_composite(ui_img, (ux, uy))
    draw.rectangle([ux - 1, uy - 1, ux + ui_img.width, uy + ui_img.height], outline=(180, 180, 180, 120), width=1)
    draw.text((pad + (panel_w + pad) * 3, floor_y + 10), f"ui {ui_img.width}x{ui_img.height}", fill=(240, 235, 200, 255))

    sheet.save(PREVIEW_PATH)
    print(
        f"[OK] {OUT_NAME}: atlas={ATLAS_W}x{ATLAS_H}, body={NUM_BODY}x({FRAME_DST_W}x{FRAME_DST_H}), "
        f"place={place_img.size} (world {place_world_w:.1f}x{place_world_h:.1f}), ui={ui_img.size}"
    )
    print(f"[OK] Clips: opening={len(open_seq)}f@45fps ({len(open_seq)/45:.2f}s), closing={len(close_seq)}f@45fps, twitch={len(twitch_curve)}f")
    print(f"[OK] Preview saved to {PREVIEW_PATH}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
