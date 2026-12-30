#!/usr/bin/env python3
"""
Generate clean static KAnim packages (oniutils_distiller, oniutils_condenser)
from white-background concept art:
  - /tmp/distiller_src.jpg -> 2x3 building (OniUtils_Distiller)
  - /tmp/condenser_src.jpg -> 3x2 building (OniUtils_Condenser)

Writes BILD v10 + ANIM v5 + RGBA PNG atlas into anim/assets/<name>/,
self-verifies binary structure, and renders a dark-checker tile-grid preview
at /tmp/thermal_buildings_preview.png.
"""

from collections import deque
from pathlib import Path
import struct
import sys

import numpy as np
from PIL import Image, ImageDraw

REPO_ROOT = Path("/home/acite/projects/Oni-Utils")
ANIM_OUT_ROOT = REPO_ROOT / "anim" / "assets"
PREVIEW_PATH = Path("/tmp/thermal_buildings_preview.png")

PIXELS_PER_TILE = 100
BBOX_PER_PIXEL = 2.0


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


def parse_build(blob: bytes) -> dict:
    pos = 0
    assert blob[:4] == b"BILD"
    pos += 4
    ver, nsym, nframes = struct.unpack_from("<iii", blob, pos)
    pos += 12
    slen = struct.unpack_from("<i", blob, pos)[0]
    pos += 4
    bname = blob[pos:pos + slen].decode("utf-8")
    pos += slen
    symbols = []
    for _ in range(nsym):
        sym_hash = struct.unpack_from("<i", blob, pos)[0]
        pos += 4
        if ver > 9:
            pos += 4
        col_hash, flags, nf = struct.unpack_from("<iii", blob, pos)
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
        names.add(blob[pos:pos + sl].decode("utf-8"))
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


def remove_white_bg(rgb_img: Image.Image, extra_seeds=None, white_min=230, sat_max=28) -> Image.Image:
    """
    Flood-fill pure/near-white background starting from image borders (and optional
    normalized (fx, fy) interior pocket seeds), with soft alpha feathering & white-edge
    decontamination so zero white halo remains on dark ONI backgrounds.
    """
    arr = np.array(rgb_img.convert("RGB"), dtype=np.int16)
    h, w, _ = arr.shape
    cmin = arr.min(axis=2)
    cmax = arr.max(axis=2)
    is_bg_candidate = (cmin >= white_min) & ((cmax - cmin) <= sat_max)

    visited = np.zeros((h, w), dtype=bool)
    q = deque()

    def push(y: int, x: int):
        if 0 <= y < h and 0 <= x < w and not visited[y, x] and is_bg_candidate[y, x]:
            visited[y, x] = True
            q.append((y, x))

    for x in range(w):
        push(0, x)
        push(h - 1, x)
    for y in range(h):
        push(y, 0)
        push(y, w - 1)

    if extra_seeds:
        for fx, fy in extra_seeds:
            sx = int(round(fx * (w - 1)))
            sy = int(round(fy * (h - 1)))
            # Search small neighborhood for a white pixel seed
            found = False
            for dy in range(-6, 7):
                for dx in range(-6, 7):
                    ny, nx = sy + dy, sx + dx
                    if 0 <= ny < h and 0 <= nx < w and is_bg_candidate[ny, nx]:
                        push(ny, nx)
                        found = True
                        break
                if found:
                    break

    while q:
        y, x = q.popleft()
        if y > 0 and not visited[y - 1, x] and is_bg_candidate[y - 1, x]:
            visited[y - 1, x] = True
            q.append((y - 1, x))
        if y + 1 < h and not visited[y + 1, x] and is_bg_candidate[y + 1, x]:
            visited[y + 1, x] = True
            q.append((y + 1, x))
        if x > 0 and not visited[y, x - 1] and is_bg_candidate[y, x - 1]:
            visited[y, x - 1] = True
            q.append((y, x - 1))
        if x + 1 < w and not visited[y, x + 1] and is_bg_candidate[y, x + 1]:
            visited[y, x + 1] = True
            q.append((y, x + 1))

    # Build alpha channel
    alpha = np.where(visited, 0, 255).astype(np.float32)

    # Anti-alias 1-pixel fringe bordering background: convert near-white fringe pixels to smooth alpha
    border = np.zeros((h, w), dtype=bool)
    border[1:, :] |= visited[:-1, :]
    border[:-1, :] |= visited[1:, :]
    border[:, 1:] |= visited[:, :-1]
    border[:, :-1] |= visited[:, 1:]
    fringe = border & (~visited)

    # Softly remove bright white JPEG compression artifacts directly touching the background
    lum = (0.299 * arr[:, :, 0] + 0.587 * arr[:, :, 1] + 0.114 * arr[:, :, 2])
    sat = (cmax - cmin).astype(np.float32)
    bright_neutral = fringe & (lum > 180) & (sat < 40)
    # Ramp alpha smoothly from 0 (at lum=245) to 255 (at lum=150)
    fringe_alpha = np.clip((245.0 - lum) / 95.0 * 255.0, 0.0, 255.0)
    alpha = np.where(bright_neutral, fringe_alpha, alpha)

    # Also do one more pass on newly exposed pixels with very high luminance
    rgb_out = arr.astype(np.float32)
    # Color decontamination for semi-transparent edge pixels: C_fg = (C - (1-a)*255) / a
    a_norm = alpha / 255.0
    decontam = bright_neutral & (a_norm > 0.05) & (a_norm < 0.99)
    for ch in range(3):
        c = rgb_out[:, :, ch]
        c_new = np.clip((c - (1.0 - a_norm) * 255.0) / np.maximum(a_norm, 0.05), 0.0, 255.0)
        rgb_out[:, :, ch] = np.where(decontam, c_new, c)

    rgba = np.zeros((h, w, 4), dtype=np.uint8)
    rgba[:, :, :3] = np.clip(rgb_out, 0, 255).astype(np.uint8)
    rgba[:, :, 3] = np.clip(alpha, 0, 255).astype(np.uint8)

    # Tight crop to non-transparent bounding box
    ys, xs = np.where(rgba[:, :, 3] > 8)
    pad = 4
    y0 = max(0, int(ys.min()) - pad)
    y1 = min(h, int(ys.max()) + 1 + pad)
    x0 = max(0, int(xs.min()) - pad)
    x1 = min(w, int(xs.max()) + 1 + pad)
    return Image.fromarray(rgba[y0:y1, x0:x1], mode="RGBA")


def resize_fit(img: Image.Image, box_w: int, box_h: int) -> Image.Image:
    scale = min(box_w / float(img.width), box_h / float(img.height))
    nw = max(1, int(round(img.width * scale)))
    nh = max(1, int(round(img.height * scale)))
    return img.resize((nw, nh), Image.Resampling.LANCZOS)


def make_elem(sym_hash: int, frame_idx: int, folder_hash: int, sx: float, sy: float, tx: float, ty: float) -> bytes:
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


def build_static_kanim(out_name: str, src_path: Path, tiles_w: int, tiles_h: int, extra_seeds=None):
    src = Image.open(src_path)
    cutout = remove_white_bg(src, extra_seeds=extra_seeds)

    # Target in-game world dimensions (pixels at 100 px/tile)
    max_world_w = tiles_w * PIXELS_PER_TILE * 0.98
    max_world_h = tiles_h * PIXELS_PER_TILE * 0.98
    scale_world = min(max_world_w / float(cutout.width), max_world_h / float(cutout.height))
    world_w = cutout.width * scale_world
    world_h = cutout.height * scale_world

    # Store crisp 2x atlas resolution for body, 1x for place, ~140px max for UI icon
    body_img = resize_fit(cutout, int(round(world_w * 2.0)), int(round(world_h * 2.0)))
    place_img = resize_fit(cutout, int(round(world_w)), int(round(world_h)))
    ui_img = resize_fit(cutout, 140, 140)

    # Make place silhouette slightly translucent? No, keep original colors (ONI tints place automatically).
    # Pack 3 sprites horizontally into a power-of-two RGBA atlas with 8px padding
    pad = 8
    raw_w = body_img.width + place_img.width + ui_img.width + pad * 4
    raw_h = max(body_img.height, place_img.height, ui_img.height) + pad * 2
    atlas_w = 1
    while atlas_w < raw_w:
        atlas_w <<= 1
    atlas_h = 1
    while atlas_h < raw_h:
        atlas_h <<= 1

    atlas = Image.new("RGBA", (atlas_w, atlas_h), (0, 0, 0, 0))
    bx, by = pad, pad
    px, py = bx + body_img.width + pad, pad
    ux, uy = px + place_img.width + pad, pad
    atlas.paste(body_img, (bx, by))
    atlas.paste(place_img, (px, py))
    atlas.paste(ui_img, (ux, uy))

    body_hash = sdbm_lower("body")
    place_hash = sdbm_lower("place")
    ui_hash = sdbm_lower("ui")
    root_hash = sdbm_lower(out_name)
    folder_hash = sdbm_lower("line")

    def make_meta(x: int, y: int, img_w: int, img_h: int, virt_w: float, virt_h: float) -> dict:
        return {
            "sourceFrameNum": 0,
            "duration": 1,
            "buildImageIdx": 0,
            "cx": 0.0,
            "cy": 0.0,
            "w": virt_w * BBOX_PER_PIXEL,
            "h": virt_h * BBOX_PER_PIXEL,
            "u1": x / float(atlas_w),
            "v1": y / float(atlas_h),
            "u2": (x + img_w) / float(atlas_w),
            "v2": (y + img_h) / float(atlas_h),
        }

    build_data = {
        "ver": 10,
        "name": out_name,
        "symbols": [
            {
                "hash": body_hash,
                "path": body_hash,
                "colourChannel": 0,
                "flags": 0,
                "frames": [make_meta(bx, by, body_img.width, body_img.height, world_w, world_h)],
            },
            {
                "hash": place_hash,
                "path": place_hash,
                "colourChannel": 0,
                "flags": 0,
                "frames": [make_meta(px, py, place_img.width, place_img.height, world_w, world_h)],
            },
            {
                "hash": ui_hash,
                "path": ui_hash,
                "colourChannel": 0,
                "flags": 0,
                "frames": [make_meta(ux, uy, ui_img.width, ui_img.height, float(ui_img.width), float(ui_img.height))],
            },
        ],
        "hash_table": [
            (body_hash, "body"),
            (place_hash, "place"),
            (ui_hash, "ui"),
        ],
    }

    def make_clip(name: str, sym_hash: int, virt_w: float, virt_h: float) -> dict:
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
                "raw_elems": make_elem(sym_hash, 0, folder_hash, 1.0, 1.0, 0.0, ty),
            }],
        }

    anims = [
        make_clip("off", body_hash, world_w, world_h),
        make_clip("on", body_hash, world_w, world_h),
        make_clip("working_pre", body_hash, world_w, world_h),
        make_clip("working_loop", body_hash, world_w, world_h),
        make_clip("working_pst", body_hash, world_w, world_h),
        make_clip("place", place_hash, world_w, world_h),
        make_clip("ui", ui_hash, float(ui_img.width), float(ui_img.height)),
    ]

    anim_data = {
        "ver": 5,
        "nelem": len(anims),
        "nframes": len(anims),
        "anims": anims,
        "max_vis": 1,
        "hash_table": [
            (body_hash, "body"),
            (place_hash, "place"),
            (ui_hash, "ui"),
            (root_hash, out_name),
            (folder_hash, "line"),
        ],
    }

    build_bytes = write_build(build_data)
    anim_bytes = write_anim(anim_data)

    vb = parse_build(build_bytes)
    assert vb["name"] == out_name
    for s in vb["symbols"]:
        for fr in s["frames"]:
            assert 0.0 <= fr["u1"] < fr["u2"] <= 1.0
            assert 0.0 <= fr["v1"] < fr["v2"] <= 1.0
    va = parse_anim(anim_bytes)
    assert va["max_vis"] == 1
    assert va["nelem"] == len(anims)
    assert va["names"] == {"off", "on", "working_pre", "working_loop", "working_pst", "place", "ui"}

    out_dir = ANIM_OUT_ROOT / out_name
    out_dir.mkdir(parents=True, exist_ok=True)
    atlas.save(out_dir / f"{out_name}_0.png", optimize=True)
    (out_dir / f"{out_name}_build.bytes").write_bytes(build_bytes)
    (out_dir / f"{out_name}_anim.bytes").write_bytes(anim_bytes)

    print(f"[OK] {out_name}: cutout={cutout.size}, world=({world_w:.1f}x{world_h:.1f}), atlas={atlas_w}x{atlas_h}, body={body_img.size}, ui={ui_img.size}")
    return cutout, world_w, world_h, tiles_w, tiles_h


def make_checker(w: int, h: int, sq: int = 16) -> Image.Image:
    yy, xx = np.indices((h, w))
    c = ((xx // sq) + (yy // sq)) % 2
    img = np.zeros((h, w, 4), dtype=np.uint8)
    img[c == 0] = (42, 48, 56, 255)
    img[c == 1] = (58, 66, 76, 255)
    return Image.fromarray(img, mode="RGBA")


def main():
    # Normalized interior pure-white pocket seeds (fx, fy) in original JPEG coords
    # (will refine after inspecting preview if any white gaps remain)
    distiller_seeds = [
        (0.766, 0.487),
        (0.755, 0.515),
        (0.783, 0.530),
        (0.765, 0.545),
        (0.766, 0.447),
        (0.765, 0.460),
    ]
    condenser_seeds = [
        (0.604, 0.707),
        (0.279, 0.710),
        (0.502, 0.708),
        (0.267, 0.817),
        (0.689, 0.707),
        (0.692, 0.835),
        (0.508, 0.289),
        (0.301, 0.789),
    ]

    d = build_static_kanim("oniutils_distiller", Path("/tmp/distiller_src.jpg"), 2, 3, distiller_seeds)
    c = build_static_kanim("oniutils_condenser", Path("/tmp/condenser_src.jpg"), 3, 2, condenser_seeds)

    # Render preview contact sheet with tile grid
    canvas = make_checker(760, 400)
    draw = ImageDraw.Draw(canvas)
    for label, (cutout, ww, wh, tw, th), ox, oy in [
        ("Distiller (2x3)", d, 60, 50),
        ("Condenser (3x2)", c, 360, 100),
    ]:
        gw, gh = tw * PIXELS_PER_TILE, th * PIXELS_PER_TILE
        for ix in range(tw + 1):
            draw.line([(ox + ix * PIXELS_PER_TILE, oy), (ox + ix * PIXELS_PER_TILE, oy + gh)], fill=(120, 200, 255, 160), width=1)
        for iy in range(th + 1):
            draw.line([(ox, oy + iy * PIXELS_PER_TILE), (ox + gw, oy + iy * PIXELS_PER_TILE)], fill=(120, 200, 255, 160), width=1)
        resized = resize_fit(cutout, int(round(ww)), int(round(wh)))
        px = ox + (gw - resized.width) // 2
        py = oy + gh - resized.height
        canvas.alpha_composite(resized, (px, py))
        draw.text((ox, oy - 22), label, fill=(255, 255, 255, 255))

    canvas.save(PREVIEW_PATH)
    print(f"[OK] Preview saved to {PREVIEW_PATH}")


if __name__ == "__main__":
    main()
