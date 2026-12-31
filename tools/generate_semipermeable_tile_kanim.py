#!/usr/bin/env python3
"""
Generate a 16-state (4-bit N/E/S/W) auto-connecting KAnim for OniUtils_SemiPermeableTile
from /home/acite/Games/AVG/1z.jpeg (isolated frame) and /home/acite/Games/AVG/sc2.jpeg (cross junction).

Bitmask convention (matches SemiPermeableTileMarker):
  N = 1 (up), E = 2 (right), S = 4 (down), W = 8 (left)
  Clips generated: mask_0 .. mask_15, off, on, object, place, ui.

Also renders /tmp/semipermeable_connected_preview.png showing:
  - all 16 masks in a 4x4 grid
  - a real horizontal row, vertical column, L-corner, and cross junction over amber H2SO4 liquid.
"""

import collections
import struct
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw

OUT_NAME = "oniutils_semipermeabletile"
OUT_DIR = Path("/home/acite/projects/Oni-Utils/anim/assets") / OUT_NAME
PREVIEW_PATH = Path("/tmp/semipermeable_connected_preview.png")

TILE_PX = 128
BORDER = 22  # straight metallic frame thickness inside the 128x128 tile
BBOX = 2.0


def sdbm_lower(s: str) -> int:
    h = 0
    for ch in s.lower().encode("utf-8"):
        h = (ch + ((h << 6) & 0xFFFFFFFF) + ((h << 16) & 0xFFFFFFFF) - h) & 0xFFFFFFFF
    return h - 0x100000000 if h >= 0x80000000 else h


def flood_exterior(passable: np.ndarray) -> np.ndarray:
    h, w = passable.shape
    vis = np.zeros((h, w), dtype=bool)
    q = collections.deque()
    for x in range(w):
        if passable[0, x] and not vis[0, x]: vis[0, x] = True; q.append((0, x))
        if passable[h - 1, x] and not vis[h - 1, x]: vis[h - 1, x] = True; q.append((h - 1, x))
    for y in range(h):
        if passable[y, 0] and not vis[y, 0]: vis[y, 0] = True; q.append((y, 0))
        if passable[y, w - 1] and not vis[y, w - 1]: vis[y, w - 1] = True; q.append((y, w - 1))
    while q:
        y, x = q.popleft()
        if y > 0 and passable[y - 1, x] and not vis[y - 1, x]: vis[y - 1, x] = True; q.append((y - 1, x))
        if y + 1 < h and passable[y + 1, x] and not vis[y + 1, x]: vis[y + 1, x] = True; q.append((y + 1, x))
        if x > 0 and passable[y, x - 1] and not vis[y, x - 1]: vis[y, x - 1] = True; q.append((y, x - 1))
        if x + 1 < w and passable[y, x + 1] and not vis[y, x + 1]: vis[y, x + 1] = True; q.append((y, x + 1))
    return vis


def dilate4(mask: np.ndarray, steps: int = 1) -> np.ndarray:
    out = mask.copy()
    for _ in range(steps):
        n = out.copy()
        n[1:, :] |= out[:-1, :]; n[:-1, :] |= out[1:, :]
        n[:, 1:] |= out[:, :-1]; n[:, :-1] |= out[:, 1:]
        out = n
    return out


# 8-bit neighbor bits:
#   N=1, E=2, S=4, W=8, NE=16, SE=32, SW=64, NW=128
# Only diagonal corners whose two adjacent cardinals are BOTH connected matter visually
# (standard 47-tile blob tileset).
def canonicalize_blob(mask8: int) -> int:
    n = bool(mask8 & 1); e = bool(mask8 & 2); s = bool(mask8 & 4); w = bool(mask8 & 8)
    out = mask8 & 15
    if n and e and (mask8 & 16): out |= 16
    if s and e and (mask8 & 32): out |= 32
    if s and w and (mask8 & 64): out |= 64
    if n and w and (mask8 & 128): out |= 128
    return out


CANON_MASKS = sorted({canonicalize_blob(m) for m in range(256)})


def make_seamless_membrane(crop_rgb: np.ndarray) -> np.ndarray:
    """Create a 128x128 seamless-tiling cyan translucent membrane texture via cosine crossfade."""
    im = np.array(Image.fromarray(crop_rgb, "RGB").resize((TILE_PX, TILE_PX), Image.Resampling.LANCZOS), dtype=np.float32)
    # Crossfade horizontally & vertically with half-shifted copy to eliminate seam lines
    sx = np.roll(im, TILE_PX // 2, axis=1)
    wx = 0.5 - 0.5 * np.cos(2.0 * np.pi * np.arange(TILE_PX) / float(TILE_PX))
    h_blend = im * wx[None, :, None] + sx * (1.0 - wx[None, :, None])
    sy = np.roll(h_blend, TILE_PX // 2, axis=0)
    wy = 0.5 - 0.5 * np.cos(2.0 * np.pi * np.arange(TILE_PX) / float(TILE_PX))
    seamless = h_blend * wy[:, None, None] + sy * (1.0 - wy[:, None, None])

    lum = 0.299 * seamless[:, :, 0] + 0.587 * seamless[:, :, 1] + 0.114 * seamless[:, :, 2]
    out = np.zeros((TILE_PX, TILE_PX, 4), dtype=np.uint8)
    out[:, :, :3] = np.clip(seamless, 0, 255).astype(np.uint8)
    out[:, :, 3] = np.where(lum < 120.0, 205, 148).astype(np.uint8)
    return out


def make_seamless_strip(rgb: np.ndarray, horiz: bool) -> np.ndarray:
    """Ping-pong edge-matched straight metal frame strip so adjacent tiles join with zero step."""
    f = rgb.astype(np.float32)
    if horiz:
        w = f.shape[1]
        half = np.concatenate([f[:, : w // 2], f[:, : w // 2][:, ::-1]], axis=1)
        out = half[:, :w]
    else:
        h = f.shape[0]
        half = np.concatenate([f[: h // 2, :], f[: h // 2, :][::-1, :]], axis=0)
        out = half[:h, :]
    return np.clip(out, 0, 255).astype(np.uint8)


def extract_border_strips_from_sc2() -> dict:
    """Slice clean straight metallic frame strips and translucent center membrane from sc2.jpeg."""
    arr = np.array(Image.open("/home/acite/Games/AVG/sc2.jpeg").convert("RGB"))

    mem_rgb = arr[780:1200, 810:1230]
    membrane = make_seamless_membrane(mem_rgb)

    top_raw = np.array(Image.fromarray(arr[666:782, 340:620], "RGB").resize((TILE_PX, BORDER), Image.Resampling.LANCZOS))
    bot_raw = np.array(Image.fromarray(arr[1205:1322, 340:620], "RGB").resize((TILE_PX, BORDER), Image.Resampling.LANCZOS))
    left_raw = np.array(Image.fromarray(arr[300:580, 688:806], "RGB").resize((BORDER, TILE_PX), Image.Resampling.LANCZOS))
    right_raw = np.array(Image.fromarray(arr[300:580, 1234:1352], "RGB").resize((BORDER, TILE_PX), Image.Resampling.LANCZOS))

    top_strip = make_seamless_strip(top_raw, horiz=True)
    bot_strip = make_seamless_strip(bot_raw, horiz=True)
    left_strip = make_seamless_strip(left_raw, horiz=False)
    right_strip = make_seamless_strip(right_raw, horiz=False)

    # Extract 4 sharp outer corners from 1z.jpeg (already perfectly matched style)
    z = np.array(Image.open("/home/acite/Games/AVG/1z.jpeg").convert("RGB"))
    zf = z.astype(np.float32)
    zlum = 0.299 * zf[:, :, 0] + 0.587 * zf[:, :, 1] + 0.114 * zf[:, :, 2]
    zink = zlum < 80.0
    zfg = (~flood_exterior(~dilate4(zink, 2))) | zink
    ys, xs = np.where(zfg)
    zc = np.zeros((ys.max() - ys.min() + 1, xs.max() - xs.min() + 1, 4), dtype=np.uint8)
    zc[:, :, :3] = z[ys.min():ys.max() + 1, xs.min():xs.max() + 1]
    zc[:, :, 3] = np.where(zfg[ys.min():ys.max() + 1, xs.min():xs.max() + 1], 255, 0)
    z_tile = np.array(Image.fromarray(zc, "RGBA").resize((TILE_PX, TILE_PX), Image.Resampling.LANCZOS))

    # Clean corner patch size for convex outer corners and small inner concave rivets
    cs = BORDER
    tl_corner = z_tile[:cs, :cs].copy()
    tr_corner = z_tile[:cs, TILE_PX - cs:].copy()
    bl_corner = z_tile[TILE_PX - cs:, :cs].copy()
    br_corner = z_tile[TILE_PX - cs:, TILE_PX - cs:].copy()

    # Concave inner rivets from sc2 cross inner corners (small BORDER x BORDER dark bevel)
    def slice_rgba(y0, y1, x0, x1):
        sub = arr[y0:y1, x0:x1]
        r = np.array(Image.fromarray(sub, "RGB").resize((cs, cs), Image.Resampling.LANCZOS))
        out = np.zeros((cs, cs, 4), dtype=np.uint8)
        out[:, :, :3] = r
        out[:, :, 3] = 255
        return out

    # At sc2 cross junctions:
    # inner TL of cross center (connected N and W, diagonal NW open) -> around (740, 740)
    inner_nw = slice_rgba(680, 790, 700, 810)
    inner_ne = slice_rgba(680, 790, 1230, 1340)
    inner_sw = slice_rgba(1200, 1310, 700, 810)
    inner_se = slice_rgba(1200, 1310, 1230, 1340)

    return {
        "membrane": membrane,
        "top": top_strip,
        "bot": bot_strip,
        "left": left_strip,
        "right": right_strip,
        "tl": tl_corner,
        "tr": tr_corner,
        "bl": bl_corner,
        "br": br_corner,
        "in_nw": inner_nw,
        "in_ne": inner_ne,
        "in_sw": inner_sw,
        "in_se": inner_se,
        "isolated": z_tile,
    }


def make_strip_rgba(rgb: np.ndarray) -> np.ndarray:
    out = np.zeros((rgb.shape[0], rgb.shape[1], 4), dtype=np.uint8)
    out[:, :, :3] = rgb
    out[:, :, 3] = 255
    return out


def compose_mask(parts: dict, mask: int) -> Image.Image:
    """
    mask bits: N=1, E=2, S=4, W=8.
    Edges where a neighbor IS present stay open/continuous (translucent membrane runs edge-to-edge).
    Edges where NO neighbor is present draw the crisp bolted steel frame strip.
    """
    if mask == 0:
        # Isolated single tile: keep 1z.jpeg's crisp silhouette with translucent membrane
        iso = parts["isolated"].copy()
        f = iso.astype(np.float32)
        yy, xx = np.indices((TILE_PX, TILE_PX))
        in_p = (yy > 24) & (yy < TILE_PX - 24) & (xx > 24) & (xx < TILE_PX - 24)
        is_m = in_p & (f[:, :, 1] - f[:, :, 0] > 8.0) & (f[:, :, 2] - f[:, :, 0] > 8.0)
        is_s = in_p & (f[:, :, :3].min(axis=2) > 195.0)
        lum = 0.299 * f[:, :, 0] + 0.587 * f[:, :, 1] + 0.114 * f[:, :, 2]
        iso[is_m | is_s, 3] = np.where(lum[is_m | is_s] < 115.0, 212, 148)
        return Image.fromarray(iso, "RGBA")

    has_n = bool(mask & 1)
    has_e = bool(mask & 2)
    has_s = bool(mask & 4)
    has_w = bool(mask & 8)
    has_ne = bool(mask & 16)
    has_se = bool(mask & 32)
    has_sw = bool(mask & 64)
    has_nw = bool(mask & 128)

    # Start with seamless translucent membrane filling 100% of the 128x128 tile
    canvas = Image.fromarray(parts["membrane"].copy(), "RGBA")

    # Apply straight steel borders on exposed sides
    if not has_n:
        canvas.paste(Image.fromarray(make_strip_rgba(parts["top"]), "RGBA"), (0, 0))
    if not has_s:
        canvas.paste(Image.fromarray(make_strip_rgba(parts["bot"]), "RGBA"), (0, TILE_PX - BORDER))
    if not has_w:
        canvas.paste(Image.fromarray(make_strip_rgba(parts["left"]), "RGBA"), (0, 0))
    if not has_e:
        canvas.paste(Image.fromarray(make_strip_rgba(parts["right"]), "RGBA"), (TILE_PX - BORDER, 0))

    # Apply outer bolted corners where two perpendicular edges are BOTH exposed
    if not has_n and not has_w:
        canvas.paste(Image.fromarray(parts["tl"], "RGBA"), (0, 0))
    if not has_n and not has_e:
        canvas.paste(Image.fromarray(parts["tr"], "RGBA"), (TILE_PX - BORDER, 0))
    if not has_s and not has_w:
        canvas.paste(Image.fromarray(parts["bl"], "RGBA"), (0, TILE_PX - BORDER))
    if not has_s and not has_e:
        canvas.paste(Image.fromarray(parts["br"], "RGBA"), (TILE_PX - BORDER, TILE_PX - BORDER))

    # Apply small inner corner rivets ONLY when the two cardinals connect AND the diagonal is empty
    if has_n and has_w and not has_nw:
        canvas.paste(Image.fromarray(parts["in_nw"], "RGBA"), (0, 0))
    if has_n and has_e and not has_ne:
        canvas.paste(Image.fromarray(parts["in_ne"], "RGBA"), (TILE_PX - BORDER, 0))
    if has_s and has_w and not has_sw:
        canvas.paste(Image.fromarray(parts["in_sw"], "RGBA"), (0, TILE_PX - BORDER))
    if has_s and has_e and not has_se:
        canvas.paste(Image.fromarray(parts["in_se"], "RGBA"), (TILE_PX - BORDER, TILE_PX - BORDER))

    return canvas


def make_blueprint(tile_img: Image.Image) -> Image.Image:
    ta = np.array(tile_img, dtype=np.float32)
    tlum = 0.299 * ta[:, :, 0] + 0.587 * ta[:, :, 1] + 0.114 * ta[:, :, 2]
    ta_a = ta[:, :, 3]
    gx = np.abs(np.diff(tlum, axis=1, prepend=tlum[:, :1])) + np.abs(np.diff(ta_a, axis=1, prepend=ta_a[:, :1])) * 0.5
    gy = np.abs(np.diff(tlum, axis=0, prepend=tlum[:1, :])) + np.abs(np.diff(ta_a, axis=0, prepend=ta_a[:1, :])) * 0.5
    edge = np.hypot(gx, gy)
    p_alpha = np.clip((edge - 22.0) / 90.0, 0.0, 1.0)
    p_alpha[tlum < 55.0] = np.maximum(p_alpha[tlum < 55.0], 0.82)
    p_alpha *= (ta_a > 24.0)
    out = np.zeros((TILE_PX, TILE_PX, 4), dtype=np.uint8)
    out[:, :, :3] = 255
    out[:, :, 3] = np.clip(p_alpha * 255.0, 0, 255).astype(np.uint8)
    return Image.fromarray(out, "RGBA")


def write_build(bld: dict) -> bytes:
    parts = [b"BILD", struct.pack("<iii", bld["ver"], len(bld["symbols"]), sum(len(s["frames"]) for s in bld["symbols"]))]
    nb = bld["name"].encode("utf-8")
    parts.append(struct.pack("<i", len(nb)) + nb)
    for s in bld["symbols"]:
        parts.append(struct.pack("<i", s["hash"]))
        if bld["ver"] > 9: parts.append(struct.pack("<i", s["path"]))
        parts.append(struct.pack("<iii", s["colourChannel"], s["flags"], len(s["frames"])))
        for fr in s["frames"]:
            parts.append(struct.pack("<iiiffffffff", fr["sourceFrameNum"], fr["duration"], fr["buildImageIdx"],
                                     fr["cx"], fr["cy"], fr["w"], fr["h"], fr["u1"], fr["v1"], fr["u2"], fr["v2"]))
    parts.append(struct.pack("<i", len(bld["hash_table"])))
    for kh, ks in bld["hash_table"]:
        sb = ks.encode("utf-8")
        parts.append(struct.pack("<ii", kh, len(sb)) + sb)
    return b"".join(parts)


def write_anim(anim_data: dict) -> bytes:
    parts = [b"ANIM", struct.pack("<Iiii", anim_data["ver"], anim_data["nelem"], anim_data["nframes"], len(anim_data["anims"]))]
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


def main() -> None:
    parts = extract_border_strips_from_sc2()
    mask_imgs = {m: compose_mask(parts, m) for m in CANON_MASKS}
    place_img = make_blueprint(mask_imgs[0])
    ui_img = mask_imgs[0].resize((96, 96), Image.Resampling.LANCZOS)

    # Pack 47 canonical 8-bit blob states + place + ui into 1024x1024 atlas (8x7 grid of 128x128)
    aw, ah = 1024, 1024
    atlas = Image.new("RGBA", (aw, ah), (0, 0, 0, 0))
    cell = 128
    body_frames = []
    for idx, m in enumerate(CANON_MASKS):
        r, c = divmod(idx, 8)
        px, py = c * cell, r * cell
        atlas.paste(mask_imgs[m], (px, py))
        body_frames.append({
            "sourceFrameNum": idx, "duration": 1, "buildImageIdx": 0,
            "cx": 0.0, "cy": 0.0, "w": TILE_PX * BBOX, "h": TILE_PX * BBOX,
            "u1": px / aw, "v1": py / ah, "u2": (px + TILE_PX) / aw, "v2": (py + TILE_PX) / ah,
        })

    place_x, place_y = 0, 768
    ui_x, ui_y = 144, 768
    atlas.paste(place_img, (place_x, place_y))
    atlas.paste(ui_img, (ui_x, ui_y))

    OUT_DIR.mkdir(parents=True, exist_ok=True)
    atlas.save(OUT_DIR / f"{OUT_NAME}_0.png")

    body_h = sdbm_lower("body")
    place_h = sdbm_lower("place")
    ui_h = sdbm_lower("ui")
    folder_h = sdbm_lower(OUT_NAME)

    bld = {
        "ver": 10, "name": OUT_NAME,
        "symbols": [
            {"hash": body_h, "path": body_h, "colourChannel": 0, "flags": 0, "frames": body_frames},
            {"hash": place_h, "path": place_h, "colourChannel": 0, "flags": 0, "frames": [{
                "sourceFrameNum": 0, "duration": 1, "buildImageIdx": 0,
                "cx": 0.0, "cy": 0.0, "w": TILE_PX * BBOX, "h": TILE_PX * BBOX,
                "u1": place_x / aw, "v1": place_y / ah, "u2": (place_x + TILE_PX) / aw, "v2": (place_y + TILE_PX) / ah,
            }]},
            {"hash": ui_h, "path": ui_h, "colourChannel": 0, "flags": 0, "frames": [{
                "sourceFrameNum": 0, "duration": 1, "buildImageIdx": 0,
                "cx": 0.0, "cy": 0.0, "w": 96 * BBOX, "h": 96 * BBOX,
                "u1": ui_x / aw, "v1": ui_y / ah, "u2": (ui_x + 96) / aw, "v2": (ui_y + 96) / ah,
            }]},
        ],
        "hash_table": [(body_h, "body"), (place_h, "place"), (ui_h, "ui")],
    }

    def make_clip(cname: str, sym_h: int, fi: int, scale: float, ty: float, sz: int) -> dict:
        wb = sz * BBOX * scale
        raw = struct.pack("<iiii11f", sym_h, fi, folder_h, 0, 1.0, 1.0, 1.0, 1.0, scale, 0.0, 0.0, scale, 0.0, ty, 0.0)
        return {"name": cname, "root_hash": sdbm_lower("root"), "fps": 30.0,
                "frames": [{"x": -wb * 0.5, "y": ty - wb * 0.5, "w": wb, "h": wb, "num_elems": 1, "raw_elems": raw}]}

    ts = 100.0 / 128.0
    clips = [make_clip(f"blob_{m}", body_h, idx, ts, -100.0, 128) for idx, m in enumerate(CANON_MASKS)]
    clips += [
        make_clip("off",    body_h,  0, ts,   -100.0, 128),
        make_clip("on",     body_h,  0, ts,   -100.0, 128),
        make_clip("object", body_h,  0, ts,   -100.0, 128),
        make_clip("place",  place_h, 0, ts,   -100.0, 128),
        make_clip("ui",     ui_h,    0, 0.96,    0.0,  96),
    ]

    anim = {
        "ver": 5, "nelem": len(clips), "nframes": len(clips), "anims": clips, "max_vis": 1,
        "hash_table": [(sdbm_lower("root"), "root"), (folder_h, OUT_NAME), (body_h, "body"), (place_h, "place"), (ui_h, "ui")],
    }
    (OUT_DIR / f"{OUT_NAME}_build.bytes").write_bytes(write_build(bld))
    (OUT_DIR / f"{OUT_NAME}_anim.bytes").write_bytes(write_anim(anim))

    # Render demo preview: 6-wide row + cross + seamless 2x2 block + isolated
    pw, ph = 860, 440
    yy, xx = np.indices((ph, pw))
    chk = np.where((((xx // 16) + (yy // 16)) % 2)[:, :, None] == 0, 48, 70).astype(np.uint8)
    prev = Image.fromarray(np.repeat(chk, 3, axis=2), "RGB")
    draw = ImageDraw.Draw(prev)

    sz = 96
    draw.rectangle([28, 36, 28 + sz * 6, 36 + sz], fill=(208, 162, 32))
    row_masks = [2, 10, 10, 10, 10, 8]
    for i, m in enumerate(row_masks):
        im = mask_imgs[canonicalize_blob(m)].resize((sz, sz), Image.Resampling.LANCZOS)
        prev.paste(im, (28 + i * sz, 36), im)
    draw.text((28, 14), "Seamless 6-tile horizontal row over H2SO4", fill=(240, 240, 240))

    cx0, cy0 = 28, 178
    draw.rectangle([cx0, cy0, cx0 + sz * 3, cy0 + sz * 3], fill=(56, 160, 210))
    for gx, gy, m in [(1, 0, 4), (0, 1, 2), (1, 1, 15), (2, 1, 8), (1, 2, 1)]:
        im = mask_imgs[canonicalize_blob(m)].resize((sz, sz), Image.Resampling.LANCZOS)
        prev.paste(im, (cx0 + gx * sz, cy0 + gy * sz), im)

    bx0, by0 = 360, 198
    draw.rectangle([bx0, by0, bx0 + sz * 2, cy0 + 20 + sz * 2], fill=(208, 162, 32))
    for gx, gy, m in [
        (0, 0, 2 | 4 | 32),
        (1, 0, 8 | 4 | 64),
        (0, 1, 1 | 2 | 16),
        (1, 1, 1 | 8 | 128),
    ]:
        im = mask_imgs[canonicalize_blob(m)].resize((sz, sz), Image.Resampling.LANCZOS)
        prev.paste(im, (bx0 + gx * sz, by0 + gy * sz), im)
    draw.text((bx0, 174), "Seamless 2x2 block (8-bit blob)", fill=(240, 240, 240))

    iso = mask_imgs[0].resize((sz, sz), Image.Resampling.LANCZOS)
    prev.paste(iso, (640, 236), iso)
    draw.text((640, 212), "Isolated (blob_0)", fill=(240, 240, 240))

    prev.save(PREVIEW_PATH)
    print(f"Wrote {len(CANON_MASKS)}-state 8-bit blob KAnim -> {OUT_DIR}")


if __name__ == "__main__":
    main()
