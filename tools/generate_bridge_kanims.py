#!/usr/bin/env python3
"""
Generate native-quality spliced KAnim packages for Oni-Utils extended conduit bridges
(span 2/3/4/5 middle tiles = total width 4/5/6/7 tiles).

Reads vanilla utilityliquidbridge and utilitygasbridge assets read-only from ONI's
sharedassets0.assets / sharedassets0.assets.resS, splices unstretched horizontal
pipe/duct segments with subtle Klei-style bolted seams, bakes crisp anti-aliased
number badges onto the UI icons, writes exact BILD (v10) + ANIM (v5) + PNG atlases
into anim/assets/<name>/, self-verifies every binary blob, and renders a dark-checker
preview contact sheet at /tmp/extended_bridges_preview.png.
"""

import os
import struct
import sys
from pathlib import Path
from typing import Dict, List, Optional, Tuple

import numpy as np
from PIL import Image, ImageDraw, ImageFont

ASSETS_PATH = Path(
    "/home/acite/.local/share/Steam/steamapps/common/OxygenNotIncluded/"
    "OxygenNotIncluded_Data/sharedassets0.assets"
)
RESS_PATH = Path(str(ASSETS_PATH) + ".resS")

REPO_ROOT = Path("/home/acite/projects/Oni-Utils")
ANIM_OUT_ROOT = REPO_ROOT / "anim" / "assets"
PREVIEW_PATH = Path("/tmp/extended_bridges_preview.png")

SPANS = (2, 3, 4, 5)
PIXELS_PER_TILE = 100
BBOX_PER_PIXEL = 2.0


def find_texture_streaming_info(data: bytes, tex_name: str, fallback_offset: int) -> Tuple[int, int, int, int]:
    """Locate Texture2D width, height, resS offset, and byte size."""
    needle = tex_name.encode("ascii")
    idx = data.find(needle)
    if idx < 0:
        return 512, 256, fallback_offset, 512 * 256

    pos = idx + ((len(needle) + 3) & ~3)
    ints = struct.unpack_from("<10i", data, pos)
    width = ints[1]
    height = ints[2]

    ridx = data.find(b"sharedassets0.assets.resS", pos, pos + 200)
    if ridx >= 0:
        off64, sz = struct.unpack_from("<QI", data, ridx - 16)
        if width > 0 and height > 0 and sz >= width * height:
            return width, height, off64, sz

    return 512, 256, fallback_offset, 512 * 256


def extract_vanilla_texture(data: bytes, tex_name: str, fallback_offset: int) -> Image.Image:
    width, height, off64, _ = find_texture_streaming_info(data, tex_name, fallback_offset)
    with open(RESS_PATH, "rb") as f:
        f.seek(off64)
        raw = f.read(width * height)  # DXT5 mip0 = 1 byte/px
    img = Image.frombytes("RGBA", (width, height), raw, "bcn", 3)
    return img.transpose(Image.FLIP_TOP_BOTTOM)


def extract_blob(data: bytes, asset_name: str, magic: bytes) -> bytes:
    idx = data.find(asset_name.encode("ascii"))
    if idx < 0:
        raise RuntimeError(f"Asset '{asset_name}' not found in {ASSETS_PATH}")
    bidx = data.find(magic, idx, idx + 128)
    if bidx < 0:
        raise RuntimeError(f"Magic {magic!r} not found near '{asset_name}'")
    byte_len = struct.unpack_from("<i", data, bidx - 4)[0]
    if byte_len <= 0 or bidx + byte_len > len(data):
        raise RuntimeError(f"Invalid byte length {byte_len} for '{asset_name}'")
    return data[bidx : bidx + byte_len]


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
                "sourceFrameNum": sf,
                "duration": dur,
                "buildImageIdx": img_idx,
                "cx": cx,
                "cy": cy,
                "w": bw,
                "h": bh,
                "u1": u1,
                "v1": v1,
                "u2": u2,
                "v2": v2,
            })
        symbols.append({
            "hash": sym_hash,
            "path": path_hash,
            "colourChannel": col_hash,
            "flags": flags,
            "frames": frames,
        })

    nh = struct.unpack_from("<i", blob, pos)[0]
    pos += 4
    hash_table = []
    hash_map = {}
    for _ in range(nh):
        kh, kl = struct.unpack_from("<ii", blob, pos)
        pos += 8
        ks = blob[pos : pos + kl].decode("utf-8")
        pos += kl
        hash_table.append((kh, ks))
        hash_map[kh] = ks

    if pos != len(blob):
        raise ValueError(f"BILD trailing bytes: parsed {pos} / {len(blob)}")

    return {
        "ver": ver,
        "nframes": nframes,
        "name": bname,
        "symbols": symbols,
        "hash_table": hash_table,
        "hash_map": hash_map,
    }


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
            frames.append({
                "x": fx,
                "y": fy,
                "w": fw,
                "h": fh,
                "num_elems": ne,
                "raw_elems": raw_elems,
            })
        anims.append({
            "name": aname,
            "root_hash": root_h,
            "fps": fps,
            "frames": frames,
        })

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
        raise ValueError(f"ANIM trailing bytes: parsed {pos} / {len(blob)}")

    return {
        "ver": ver,
        "nelem": nelem,
        "nframes": nframes,
        "anims": anims,
        "max_vis": max_vis,
        "hash_table": hash_table,
    }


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


def crop_symbol_image(tex: Image.Image, frame: dict) -> Image.Image:
    tw, th = tex.size
    x0 = int(round(frame["u1"] * tw))
    y0 = int(round(frame["v1"] * th))
    x1 = int(round(frame["u2"] * tw))
    y1 = int(round(frame["v2"] * th))
    return tex.crop((x0, y0, x1, y1)).convert("RGBA")


def build_clean_pipe_slice(
    arr: np.ndarray,
    col_start: int,
    col_end: int,
    width: int,
    fade_target: Optional[np.ndarray] = None,
) -> np.ndarray:
    """
    Create a seamlessly tiled horizontal segment of length `width` from `arr[:, col_start:col_end]`.
    Uses ping-pong tiling to eliminate edge jumps between adjacent columns.
    """
    strip = arr[:, col_start:col_end].copy()
    sw = strip.shape[1]
    if sw <= 0 or width <= 0:
        return np.zeros((arr.shape[0], max(0, width), 4), dtype=np.uint8)
    if sw == 1:
        out = np.repeat(strip, width, axis=1)
    else:
        period = np.concatenate([strip, strip[:, -2:0:-1]], axis=1)
        pw = period.shape[1]
        reps = (width + pw - 1) // pw
        out = np.tile(period, (1, reps, 1))[:, :width]

    # Blend last few pixels into target boundary if provided
    if fade_target is not None and width >= 4:
        blend_w = min(6, width)
        for i in range(blend_w):
            t = (i + 1) / float(blend_w + 1)
            idx = width - blend_w + i
            out[:, idx] = np.clip(
                out[:, idx].astype(np.float32) * (1.0 - t) + fade_target.astype(np.float32) * t,
                0,
                255,
            ).astype(np.uint8)
    return out


def interpolate_pipe_span(
    left_strip: np.ndarray,
    right_strip: np.ndarray,
    width: int,
    is_place: bool,
    seam_step: int = 96,
    is_gas: bool = False,
) -> np.ndarray:
    """
    Fill an extension span of `width` pixels by linearly morphing the clean cross-section
    from left_strip[:, -1] to right_strip[:, 0] (handles slight vertical slope on gas duct!)
    with subtle periodic grain from the source strips and crisp Klei-style bolted joint seams.
    """
    h = left_strip.shape[0]
    out = np.zeros((h, width, 4), dtype=np.uint8)
    if width <= 0:
        return out

    left_col = left_strip[:, -1].astype(np.float32)
    right_col = right_strip[:, 0].astype(np.float32)

    # Smoothly shift clean single-column vertically from left edge height to right edge height
    # if they differ by a few pixels, keeping borders razor sharp and uniform across the whole bridge!
    def clean_y_bounds(col_arr: np.ndarray) -> Tuple[int, int]:
        ys = np.where(col_arr[:, 3] > 180)[0]
        if len(ys) == 0:
            return 0, 0
        return int(ys[0]), int(ys[-1])

    def resample_col_to_bounds(src_col: np.ndarray, dst_top: int, dst_bot: int) -> np.ndarray:
        st, sb = clean_y_bounds(src_col)
        res = np.zeros_like(src_col)
        sh = sb - st + 1
        dh = dst_bot - dst_top + 1
        if sh <= 1 or dh <= 1:
            return res
        for dy in range(dh):
            sy = st + (dy * (sh - 1)) / float(max(1, dh - 1))
            y0 = int(np.floor(sy))
            y1 = min(sb, y0 + 1)
            frac = sy - y0
            res[dst_top + dy] = src_col[y0] * (1.0 - frac) + src_col[y1] * frac
        return res

    # Keep the outer top/bottom border thickness uniform across the entire span
    l_src = left_strip[:, left_strip.shape[1] // 2].astype(np.float32)
    r_src = right_strip[:, right_strip.shape[1] // 2].astype(np.float32)
    lt, lb = clean_y_bounds(l_src)
    rt, rb = clean_y_bounds(r_src)

    rng = np.random.default_rng(1337 if is_gas else 4201)

    for x in range(width):
        t = x / float(max(1, width - 1))
        dt = int(round(lt * (1.0 - t) + rt * t))
        db = int(round(lb * (1.0 - t) + rb * t))
        col_l = resample_col_to_bounds(l_src, dt, db)
        col_r = resample_col_to_bounds(r_src, dt, db)
        col = col_l * (1.0 - t) + col_r * t

        # Subtle hand-drawn metallic brush variation strictly on opaque interior pixels
        if not is_place and width >= 16:
            grain = rng.uniform(-2.6, 2.6, size=h).astype(np.float32)
            lum = 0.299 * col[:, 0] + 0.587 * col[:, 1] + 0.114 * col[:, 2]
            interior = (col[:, 3] > 230) & (lum > 38.0)
            col[interior, 0] += grain[interior]
            col[interior, 1] += grain[interior]
            col[interior, 2] += grain[interior]
        out[:, x] = np.clip(col, 0, 255).astype(np.uint8)

    # Draw subtle Klei-style joint seams only if extension is long enough
    if width >= 38:
        num_seams = max(1, int(round(width / float(seam_step))))
        if width < 70:
            seam_positions = [width // 2]
        else:
            step = width / float(num_seams + 1)
            seam_positions = [int(round(step * (i + 1))) for i in range(num_seams)]

        for sx in seam_positions:
            draw_joint_seam(out, sx, is_place=is_place, is_gas=is_gas)

    return out


def draw_joint_seam(arr: np.ndarray, sx: int, is_place: bool, is_gas: bool) -> None:
    """Stamp a crisp Klei-style vertical flange/rivet joint seam strictly inside opaque pipe pixels."""
    h, w, _ = arr.shape
    if sx < 3 or sx >= w - 4:
        return

    opaque_ys = np.where(arr[:, sx, 3] > 180)[0]
    if len(opaque_ys) < 10:
        return

    y_top = int(opaque_ys[0])
    y_bot = int(opaque_ys[-1])
    interior_top = y_top + 3
    interior_bot = y_bot - 3
    if interior_bot <= interior_top + 4:
        return

    if is_place:
        # Clean hand-drawn blueprint seam: bright white double line inside the silhouette
        for y in range(interior_top, interior_bot + 1):
            if arr[y, sx, 3] > 120:
                arr[y, sx] = (255, 255, 255, 255)
            if y % 2 == 0 and arr[y, sx - 1, 3] > 120:
                arr[y, sx - 1] = (238, 244, 248, 255)
        return

    # Find top & bottom outer dark outlines for clean seam termination
    seam_dark = np.array([10, 11, 13, 255], dtype=np.uint8)
    seam_shadow = np.array([28, 33, 38, 255], dtype=np.uint8)
    rivet_dark = np.array([14, 15, 18, 255], dtype=np.uint8)

    # Dark 2px joint line slightly slanted for Klei's hand-inked character
    for y in range(interior_top - 1, interior_bot + 2):
        # Slight 1px diagonal character
        ox = sx + (0 if y < (y_top + y_bot) // 2 else (1 if is_gas else 0))
        if 1 <= ox < w - 2 and arr[y, ox, 3] > 180:
            arr[y, ox] = seam_dark
            if arr[y, ox + 1, 3] > 180:
                arr[y, ox + 1] = np.clip(
                    arr[y, ox + 1].astype(np.float32) * 0.55 + seam_shadow.astype(np.float32) * 0.45,
                    0,
                    255,
                ).astype(np.uint8)
            if arr[y, ox - 1, 3] > 180:
                # Subtle warm metallic rim highlight on left side of seam
                arr[y, ox - 1, :3] = np.clip(arr[y, ox - 1, :3].astype(np.int32) + 22, 0, 255).astype(np.uint8)

    # Subtle rivets near top and bottom of seam (just like Klei's steel/iron plates)
    rivet_ys = [interior_top + 5, interior_bot - 5]
    rivet_dx = -4 if not is_gas else 5
    for ry in rivet_ys:
        rx = sx + rivet_dx
        if 1 <= rx < w - 2 and interior_top + 1 <= ry <= interior_bot - 1:
            if arr[ry, rx, 3] > 200 and arr[ry, rx + 1, 3] > 200:
                arr[ry, rx] = rivet_dark
                arr[ry, rx + 1] = rivet_dark
                if ry + 1 < h and arr[ry + 1, rx, 3] > 200:
                    arr[ry + 1, rx] = seam_shadow


def splice_bridge_sprite(
    src_img: Image.Image,
    left_cut: int,
    right_cut: int,
    left_sample: Tuple[int, int],
    right_sample: Tuple[int, int],
    extra_px: int,
    is_place: bool,
    is_gas: bool,
) -> Image.Image:
    """
    Preserve original left cap, center arrow plate, and right cap untouched.
    Splice clean horizontal pipe/duct extensions on both sides of the center arrow
    matching exact boundary heights with zero outline blobs.
    """
    arr = np.array(src_img.convert("RGBA"), dtype=np.uint8)
    h, w, _ = arr.shape

    extra_left = extra_px // 2
    extra_right = extra_px - extra_left

    out = np.zeros((h, w + extra_px, 4), dtype=np.uint8)

    # 1. Left end cap + rising elbow (untouched)
    out[:, :left_cut] = arr[:, :left_cut]

    # 2. Center arrow section (untouched)
    center_w = right_cut - left_cut
    out[:, left_cut + extra_left : left_cut + extra_left + center_w] = arr[:, left_cut:right_cut]

    # 3. Right falling elbow + right end cap (untouched)
    right_w = w - right_cut
    out[:, right_cut + extra_px : right_cut + extra_px + right_w] = arr[:, right_cut:w]

    # 4. Left extension (clean cross-section matched to left_cut height)
    ls = arr[:, left_sample[0] : left_sample[1]].copy()
    if not is_gas:
        # Match left pipe top/bottom cleanly to x=122 without thick collar shadow
        def shift_to_row(col2d: np.ndarray, target_top: int, target_bot: int) -> np.ndarray:
            c = col2d[:, 0].astype(np.float32)
            ys = np.where(c[:, 3] > 180)[0]
            if len(ys) == 0:
                return col2d
            st, sb = int(ys[0]), int(ys[-1])
            sh = sb - st + 1
            dh = target_bot - target_top + 1
            res = np.zeros_like(col2d, dtype=np.float32)
            for dy in range(dh):
                sy = st + (dy * (sh - 1)) / float(max(1, dh - 1))
                y0 = int(np.floor(sy))
                y1 = min(sb, y0 + 1)
                frac = sy - y0
                res[target_top + dy, 0] = c[y0] * (1.0 - frac) + c[y1] * frac
            return np.clip(res, 0, 255).astype(np.uint8)

        ls_left = shift_to_row(ls, 13, 44)
        ls_right = shift_to_row(ls, 12, 43)
    else:
        ls_left = ls
        ls_right = ls

    out[:, left_cut : left_cut + extra_left] = interpolate_pipe_span(
        ls_left,
        ls_right,
        extra_left,
        is_place=is_place,
        seam_step=96,
        is_gas=is_gas,
    )

    # 5. Right extension (between center arrow and right_cut)
    rs = arr[:, right_sample[0] : right_sample[1]].copy()
    if is_gas:
        # Match clean left duct cross-section to right duct height (y=10..58)
        def shift_gas(col2d: np.ndarray, target_top: int, target_bot: int) -> np.ndarray:
            c = col2d[:, 0].astype(np.float32)
            ys = np.where(c[:, 3] > 180)[0]
            if len(ys) == 0:
                return col2d
            st, sb = int(ys[0]), int(ys[-1])
            sh = sb - st + 1
            dh = target_bot - target_top + 1
            res = np.zeros_like(col2d, dtype=np.float32)
            for dy in range(dh):
                sy = st + (dy * (sh - 1)) / float(max(1, dh - 1))
                y0 = int(np.floor(sy))
                y1 = min(sb, y0 + 1)
                frac = sy - y0
                res[target_top + dy, 0] = c[y0] * (1.0 - frac) + c[y1] * frac
            return np.clip(res, 0, 255).astype(np.uint8)

        rs_clean = shift_gas(rs, 10, 58)
    else:
        rs_clean = rs

    r_dst = left_cut + extra_left + center_w
    out[:, r_dst : r_dst + extra_right] = interpolate_pipe_span(
        rs_clean,
        rs_clean,
        extra_right,
        is_place=is_place,
        seam_step=96,
        is_gas=is_gas,
    )

    return Image.fromarray(out, mode="RGBA")


def find_bold_font(size: int) -> Optional[ImageFont.FreeTypeFont]:
    candidates = [
        "/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf",
        "/usr/share/fonts/TTF/DejaVuSans-Bold.ttf",
        "/usr/share/fonts/truetype/liberation/LiberationSans-Bold.ttf",
        "/usr/share/fonts/truetype/noto/NotoSans-Bold.ttf",
        "/usr/share/fonts/noto/NotoSans-Bold.ttf",
        "/usr/share/fonts/truetype/freefont/FreeSansBold.ttf",
    ]
    for path in candidates:
        if os.path.exists(path):
            try:
                return ImageFont.truetype(path, size=size)
            except OSError:
                continue
    return None


def make_badged_ui_icon(vanilla_ui: Image.Image, span: int, is_liquid: bool) -> Image.Image:
    """Stamp a crisp 2x-supersampled rounded pill badge with the span digit onto the UI icon."""
    base = vanilla_ui.convert("RGBA")
    w, h = base.size

    scale = 2
    ow, oh = w * scale, h * scale
    overlay = Image.new("RGBA", (ow, oh), (0, 0, 0, 0))
    draw = ImageDraw.Draw(overlay)

    badge_w = int(round(46 * scale))
    badge_h = int(round(44 * scale))
    margin = int(round(4 * scale))
    x1 = ow - margin
    y1 = oh - margin
    x0 = x1 - badge_w
    y0 = y1 - badge_h
    radius = int(round(11 * scale))

    fill = (16, 82, 114, 245) if is_liquid else (120, 72, 14, 245)
    accent = (96, 224, 255, 255) if is_liquid else (255, 210, 92, 255)
    outer = (10, 13, 18, 255)

    # Outer dark border
    draw.rounded_rectangle([x0, y0, x1, y1], radius=radius, fill=outer)
    # Accent ring
    b1 = int(round(2.5 * scale))
    draw.rounded_rectangle([x0 + b1, y0 + b1, x1 - b1, y1 - b1], radius=max(2, radius - b1), fill=accent)
    # Inner fill
    b2 = int(round(5.0 * scale))
    draw.rounded_rectangle([x0 + b2, y0 + b2, x1 - b2, y1 - b2], radius=max(2, radius - b2), fill=fill)

    text = str(span)
    font = find_bold_font(int(round(30 * scale)))
    cx = (x0 + x1) * 0.5
    cy = (y0 + y1) * 0.5
    if font is not None:
        bbox = draw.textbbox((0, 0), text, font=font)
        tw = bbox[2] - bbox[0]
        th = bbox[3] - bbox[1]
        tx = cx - tw * 0.5 - bbox[0]
        ty = cy - th * 0.5 - bbox[1]
        # Subtle dark text shadow for pop
        draw.text((tx + 1 * scale, ty + 1.5 * scale), text, font=font, fill=(8, 12, 18, 210))
        draw.text((tx, ty), text, font=font, fill=(255, 255, 255, 255))
    else:
        default_font = ImageFont.load_default()
        draw.text((cx - 6 * scale, cy - 6 * scale), text, font=default_font, fill=(255, 255, 255, 255))

    badge = overlay.resize((w, h), Image.Resampling.LANCZOS)
    return Image.alpha_composite(base, badge)


def next_pow2(v: int) -> int:
    p = 1
    while p < v:
        p *= 2
    return p


def build_one_variant(
    kind: str,
    span: int,
    vanilla_tex: Image.Image,
    vanilla_build: dict,
    vanilla_anim: dict,
    splice_cfg: dict,
) -> Tuple[Path, Image.Image, Image.Image, Image.Image]:
    is_liquid = kind == "liquid"
    name = f"oniutils_{kind}bridge_span{span}"
    out_dir = ANIM_OUT_ROOT / name
    out_dir.mkdir(parents=True, exist_ok=True)

    sym_by_name = {
        vanilla_build["hash_map"][s["hash"]]: s for s in vanilla_build["symbols"]
    }

    bridge_src = crop_symbol_image(vanilla_tex, sym_by_name["bridge"]["frames"][0])
    place_src = crop_symbol_image(vanilla_tex, sym_by_name["bridge_place"]["frames"][0])
    ui_src = crop_symbol_image(vanilla_tex, sym_by_name["ui"]["frames"][0])

    extra_px = (span - 1) * PIXELS_PER_TILE

    bridge_ext = splice_bridge_sprite(
        bridge_src,
        left_cut=splice_cfg["left_cut"],
        right_cut=splice_cfg["right_cut"],
        left_sample=splice_cfg["left_sample"],
        right_sample=splice_cfg["right_sample"],
        extra_px=extra_px,
        is_place=False,
        is_gas=not is_liquid,
    )
    place_ext = splice_bridge_sprite(
        place_src,
        left_cut=splice_cfg["place_left_cut"],
        right_cut=splice_cfg["place_right_cut"],
        left_sample=splice_cfg["place_left_sample"],
        right_sample=splice_cfg["place_right_sample"],
        extra_px=extra_px,
        is_place=True,
        is_gas=not is_liquid,
    )
    ui_badged = make_badged_ui_icon(ui_src, span, is_liquid=is_liquid)

    # Pack into power-of-two atlas with 4px gutter so symbols never bleed
    gutter = 4
    placements = {
        "bridge": (0, 0, bridge_ext),
        "bridge_place": (0, bridge_ext.height + gutter, place_ext),
        "ui": (0, bridge_ext.height + gutter + place_ext.height + gutter, ui_badged),
    }

    req_w = max(x + img.width for x, _, img in placements.values())
    req_h = max(y + img.height for _, y, img in placements.values())
    atlas_w = next_pow2(max(512, req_w))
    atlas_h = next_pow2(max(256, req_h))

    atlas = Image.new("RGBA", (atlas_w, atlas_h), (0, 0, 0, 0))
    for _, (px, py, img) in placements.items():
        atlas.paste(img, (px, py), img)

    # Clone BILD v10 and update UVs + bbox widths (keep bbox_cx / bbox_cy untouched!)
    new_symbols = []
    for s in vanilla_build["symbols"]:
        sname = vanilla_build["hash_map"][s["hash"]]
        px, py, img = placements[sname]
        new_frames = []
        for fr in s["frames"]:
            nf = dict(fr)
            nf["u1"] = px / float(atlas_w)
            nf["v1"] = py / float(atlas_h)
            nf["u2"] = (px + img.width) / float(atlas_w)
            nf["v2"] = (py + img.height) / float(atlas_h)
            if sname in ("bridge", "bridge_place"):
                nf["w"] = fr["w"] + extra_px * BBOX_PER_PIXEL
            new_frames.append(nf)
        new_symbols.append({
            "hash": s["hash"],
            "path": s["path"],
            "colourChannel": s["colourChannel"],
            "flags": s["flags"],
            "frames": new_frames,
        })

    new_build = {
        "ver": vanilla_build["ver"],
        "nframes": vanilla_build["nframes"],
        "name": name,
        "symbols": new_symbols,
        "hash_table": list(vanilla_build["hash_table"]),
    }

    # Clone ANIM v5 and widen bounding boxes for off/place
    new_anims = []
    for a in vanilla_anim["anims"]:
        new_frames = []
        for fr in a["frames"]:
            nf = dict(fr)
            if a["name"] in ("off", "place"):
                nf["w"] = fr["w"] + extra_px * BBOX_PER_PIXEL
            new_frames.append(nf)
        new_anims.append({
            "name": a["name"],
            "root_hash": a["root_hash"],
            "fps": a["fps"],
            "frames": new_frames,
        })

    new_anim = {
        "ver": vanilla_anim["ver"],
        "nelem": vanilla_anim["nelem"],
        "nframes": vanilla_anim["nframes"],
        "anims": new_anims,
        "max_vis": vanilla_anim["max_vis"],
        "hash_table": list(vanilla_anim["hash_table"]),
    }

    build_bytes = write_build(new_build)
    anim_bytes = write_anim(new_anim)

    # Self-verify round-trip parsing and UVs
    vb = parse_build(build_bytes)
    for s in vb["symbols"]:
        for fr in s["frames"]:
            assert 0.0 <= fr["u1"] < fr["u2"] <= 1.0, f"Invalid U range in {name}: {fr}"
            assert 0.0 <= fr["v1"] < fr["v2"] <= 1.0, f"Invalid V range in {name}: {fr}"
    parse_anim(anim_bytes)

    # Write KAnim files
    atlas.save(out_dir / f"{name}_0.png")
    (out_dir / f"{name}_build.bytes").write_bytes(build_bytes)
    (out_dir / f"{name}_anim.bytes").write_bytes(anim_bytes)

    print(f"[OK] {name}: atlas={atlas_w}x{atlas_h}, bridge={bridge_ext.width}x{bridge_ext.height}, ui={ui_badged.width}x{ui_badged.height}")
    return out_dir, bridge_ext, place_ext, ui_badged


def make_checker(w: int, h: int, tile: int = 16) -> Image.Image:
    bg = Image.new("RGBA", (w, h), (30, 34, 42, 255))
    draw = ImageDraw.Draw(bg)
    for y in range(0, h, tile):
        for x in range(0, w, tile):
            if ((x // tile) + (y // tile)) % 2 == 0:
                draw.rectangle([x, y, x + tile - 1, y + tile - 1], fill=(42, 47, 57, 255))
    return bg


def render_preview(rows: List[Tuple[str, Image.Image, Image.Image, Image.Image]]) -> None:
    max_w = max(b.width for _, b, _, _ in rows)
    row_h = 128
    pad = 16
    ui_col_w = 170
    canvas_w = pad + max_w + pad + max_w + pad + ui_col_w + pad
    canvas_h = pad + len(rows) * (row_h + 10) + pad

    sheet = make_checker(canvas_w, canvas_h, tile=20)
    draw = ImageDraw.Draw(sheet)
    font = find_bold_font(15) or ImageFont.load_default()

    for idx, (label, built, place, ui_img) in enumerate(rows):
        y0 = pad + idx * (row_h + 10)
        draw.text((pad, y0 + 2), label, font=font, fill=(245, 232, 180, 255))
        cy = y0 + 22 + (row_h - 22 - built.height) // 2
        sheet.alpha_composite(built, (pad, max(y0 + 18, cy)))
        sheet.alpha_composite(place, (pad + max_w + pad, max(y0 + 18, cy)))

        uy = y0 + 22 + (row_h - 22 - ui_img.height) // 2
        sheet.alpha_composite(ui_img, (pad + max_w + pad + max_w + pad, max(y0 + 18, uy)))

    sheet.save(PREVIEW_PATH)
    print(f"[OK] Preview saved to {PREVIEW_PATH} ({canvas_w}x{canvas_h})")


def main() -> int:
    if not ASSETS_PATH.exists() or not RESS_PATH.exists():
        print(f"ERROR: ONI asset files not found at {ASSETS_PATH}", file=sys.stderr)
        return 1

    print(f"Reading {ASSETS_PATH} ...")
    data = ASSETS_PATH.read_bytes()

    liquid_tex = extract_vanilla_texture(data, "utilityliquidbridge_0", 520727216)
    gas_tex = extract_vanilla_texture(data, "utilitygasbridge_0", 202644800)

    liquid_build = parse_build(extract_blob(data, "utilityliquidbridge_build", b"BILD"))
    liquid_anim = parse_anim(extract_blob(data, "utilityliquidbridge_anim", b"ANIM"))
    gas_build = parse_build(extract_blob(data, "utilitygasbridge_build", b"BILD"))
    gas_anim = parse_anim(extract_blob(data, "utilitygasbridge_anim", b"ANIM"))

    # Keep Liquid's bottom border crisp (trim the stray collar-shadow rows below y=42 at x=121..122)
    liquid_cfg = {
        "left_cut": 122,
        "right_cut": 166,
        "left_sample": (165, 166),
        "right_sample": (165, 166),
        "left_y_shift": 0,
        "place_left_cut": 122,
        "place_right_cut": 166,
        "place_left_sample": (165, 166),
        "place_right_sample": (165, 166),
        "anchor_to_right_col": True,
    }

    # Gas: left riveted plate ends x=110, spotless duct x=111..112,
    #      arrow x=113..156, spotless duct x=158..159, right slanted bend starts x=161.
    gas_cfg = {
        "left_cut": 112,
        "right_cut": 159,
        "left_sample": (111, 112),
        "right_sample": (111, 112),
        "place_left_cut": 112,
        "place_right_cut": 159,
        "place_left_sample": (111, 112),
        "place_right_sample": (111, 112),
        "anchor_to_right_col": False,
    }

    preview_rows = []
    for span in SPANS:
        _, b_img, p_img, u_img = build_one_variant("liquid", span, liquid_tex, liquid_build, liquid_anim, liquid_cfg)
        preview_rows.append((f"Liquid Span {span} (width {span + 2})", b_img, p_img, u_img))
    for span in SPANS:
        _, b_img, p_img, u_img = build_one_variant("gas", span, gas_tex, gas_build, gas_anim, gas_cfg)
        preview_rows.append((f"Gas Span {span} (width {span + 2})", b_img, p_img, u_img))

    render_preview(preview_rows)
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
