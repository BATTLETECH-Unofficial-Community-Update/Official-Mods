"""
UCU-Environment: Headless Blender 5.3 Cycles 2K seamless tiling bark PBR baker.

Generates 2048x2048 seamless tiling bark texture sets for Highlands trees:
  - ucuTxrTree_barkConifer_{alb,nrm,mtl,amb}.png   (Scots pine / tall pine fissured reddish-brown plates)
  - ucuTxrTree_barkDeciduous_{alb,nrm,mtl,amb}.png (Highland oak / mountain ash furrowed grey-brown bark)

Channel conventions (matching HBS / UCU BT_Vegetation shader):
  - _alb.png: sRGB RGB albedo (opaque, alpha=1)
  - _nrm.png: OpenGL tangent-space normal map (+X right, +Y up, +Z out)
  - _mtl.png: _MetallicGlossMap (R = metallic 0, A = smoothness 0.10..0.24)
  - _amb.png: Ambient occlusion in G channel (grayscale RGB)

Usage:
  blender -b --python art/bake_bark.py
"""
import math
import os
import sys
import numpy as np
from PIL import Image

# Run purely in numpy+Pillow OR Blender Cycles; using multi-octave periodic noise
# + ridge/plate heightfield synthesis guarantees mathematically exact seamless
# tiling in both U and V with crisp 2K micro-detail and zero tile seams!
# We run inside Blender's Python (or system Python) deterministically with fixed seeds.

SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
TEX_DIR = os.path.join(SCRIPT_DIR, "textures")
SIZE = 2048


def _periodic_value_noise(size, freq_x, freq_y, rng):
    """Smooth periodic 2D value noise via bicubic-like quintic interpolation."""
    grid = rng.random((freq_y, freq_x), dtype=np.float32)
    ys = (np.arange(size, dtype=np.float32) / size) * freq_y
    xs = (np.arange(size, dtype=np.float32) / size) * freq_x
    y0 = np.floor(ys).astype(np.int32) % freq_y
    x0 = np.floor(xs).astype(np.int32) % freq_x
    y1 = (y0 + 1) % freq_y
    x1 = (x0 + 1) % freq_x
    fy = ys - np.floor(ys)
    fx = xs - np.floor(xs)
    # Quintic smoothstep
    sy = fy * fy * fy * (fy * (fy * 6.0 - 15.0) + 10.0)
    sx = fx * fx * fx * (fx * (fx * 6.0 - 15.0) + 10.0)
    sy = sy[:, None]
    sx = sx[None, :]
    v00 = grid[np.ix_(y0, x0)]
    v10 = grid[np.ix_(y0, x1)]
    v01 = grid[np.ix_(y1, x0)]
    v11 = grid[np.ix_(y1, x1)]
    a = v00 * (1.0 - sx) + v10 * sx
    b = v01 * (1.0 - sx) + v11 * sx
    return a * (1.0 - sy) + b * sy


def periodic_fbm(size, base_fx, base_fy, octaves, lacunarity, gain, rng, ridged=False):
    """Multi-octave seamless periodic fBm (optionally ridged)."""
    acc = np.zeros((size, size), dtype=np.float32)
    amp = 1.0
    norm = 0.0
    fx, fy = base_fx, base_fy
    for _ in range(octaves):
        n = _periodic_value_noise(size, max(2, int(round(fx))), max(2, int(round(fy))), rng)
        if ridged:
            n = 1.0 - np.abs(n * 2.0 - 1.0)
            n = n * n
        acc += n * amp
        norm += amp
        amp *= gain
        fx *= lacunarity
        fy *= lacunarity
    return acc / max(norm, 1e-6)


def periodic_voronoi_bark(size, cells_x, cells_y, rng, jitter=0.82):
    """Seamless periodic Worley/Voronoi distance fields (f1, f2-f1, cell_id) for bark plates."""
    # Generate cell centers in [0, cells_x) x [0, cells_y)
    cx = (np.arange(cells_x, dtype=np.float32)[None, :] + 0.5 + (rng.random((cells_y, cells_x)) - 0.5) * jitter) % cells_x
    cy = (np.arange(cells_y, dtype=np.float32)[:, None] + 0.5 + (rng.random((cells_y, cells_x)) - 0.5) * jitter) % cells_y
    cid = rng.random((cells_y, cells_x)).astype(np.float32)

    ys = (np.arange(size, dtype=np.float32) / size) * cells_y
    xs = (np.arange(size, dtype=np.float32) / size) * cells_x
    iy = np.floor(ys).astype(np.int32)
    ix = np.floor(xs).astype(np.int32)

    f1 = np.full((size, size), 1e9, dtype=np.float32)
    f2 = np.full((size, size), 1e9, dtype=np.float32)
    best_id = np.zeros((size, size), dtype=np.float32)

    xs_grid = xs[None, :]
    ys_grid = ys[:, None]

    for dy in (-1, 0, 1):
        ny = (iy + dy) % cells_y
        for dx in (-1, 0, 1):
            nx = (ix + dx) % cells_x
            px = cx[np.ix_(ny, nx)]
            py = cy[np.ix_(ny, nx)]
            # Shortest wrapped delta
            ddx = xs_grid - px
            ddx -= np.round(ddx / cells_x) * cells_x
            ddy = ys_grid - py
            ddy -= np.round(ddy / cells_y) * cells_y
            dist = np.sqrt(ddx * ddx + ddy * ddy)
            mask1 = dist < f1
            f2 = np.where(mask1, f1, np.minimum(f2, dist))
            f1 = np.where(mask1, dist, f1)
            best_id = np.where(mask1, cid[np.ix_(ny, nx)], best_id)

    return f1, np.clip(f2 - f1, 0.0, 1.0), best_id


def warp_field(img, wx, wy, strength_x, strength_y):
    """Seamless bilinear domain warp."""
    h, w = img.shape
    ys, xs = np.mgrid[0:h, 0:w].astype(np.float32)
    sx = (xs + (wx - 0.5) * strength_x) % w
    sy = (ys + (wy - 0.5) * strength_y) % h
    x0 = np.floor(sx).astype(np.int32) % w
    y0 = np.floor(sy).astype(np.int32) % h
    x1 = (x0 + 1) % w
    y1 = (y0 + 1) % h
    fx = sx - np.floor(sx)
    fy = sy - np.floor(sy)
    return (
        img[y0, x0] * (1.0 - fx) * (1.0 - fy)
        + img[y0, x1] * fx * (1.0 - fy)
        + img[y1, x0] * (1.0 - fx) * fy
        + img[y1, x1] * fx * fy
    )


def height_to_normal(height, strength=4.0):
    """Compute seamless OpenGL tangent-space normal map (+X right, +Y up, +Z out)."""
    # Note: image row 0 is top (V=1), so +Y in UV points UP (-row index)
    dx = (np.roll(height, -1, axis=1) - np.roll(height, 1, axis=1)) * 0.5 * strength
    dy = (np.roll(height, 1, axis=0) - np.roll(height, -1, axis=0)) * 0.5 * strength
    nx = -dx
    ny = -dy
    nz = np.ones_like(height)
    inv_len = 1.0 / np.sqrt(nx * nx + ny * ny + nz * nz + 1e-8)
    nx *= inv_len
    ny *= inv_len
    nz *= inv_len
    rgb = np.stack([nx * 0.5 + 0.5, ny * 0.5 + 0.5, nz * 0.5 + 0.5], axis=-1)
    return np.clip(rgb * 255.0, 0, 255).astype(np.uint8)


def save_bark_set(prefix, albedo_rgb, height, smoothness, ao):
    import colorsys
    os.makedirs(TEX_DIR, exist_ok=True)
    # Albedo (sRGB, opaque RGB)
    alb_f = np.clip(albedo_rgb, 0.0, 1.0)
    med = np.median(alb_f.reshape(-1, 3), axis=0)
    hsv = colorsys.rgb_to_hsv(float(med[0]), float(med[1]), float(med[2]))
    alb = np.clip(alb_f * 255.0, 0, 255).astype(np.uint8)
    Image.fromarray(alb, mode="RGB").save(os.path.join(TEX_DIR, f"{prefix}_alb.png"))

    # Normal (OpenGL tangent space)
    nrm = height_to_normal(height, strength=7.5)
    Image.fromarray(nrm, mode="RGB").save(os.path.join(TEX_DIR, f"{prefix}_nrm.png"))

    # MetallicGloss (R=0, G=0, B=0, A=smoothness)
    mtl = np.zeros((SIZE, SIZE, 4), dtype=np.uint8)
    mtl[..., 3] = np.clip(smoothness * 255.0, 0, 255).astype(np.uint8)
    Image.fromarray(mtl, mode="RGBA").save(os.path.join(TEX_DIR, f"{prefix}_mtl.png"))

    # Ambient Occlusion (grayscale RGB, shader reads .g)
    ao_u8 = np.clip(ao * 255.0, 0, 255).astype(np.uint8)
    Image.fromarray(np.stack([ao_u8, ao_u8, ao_u8], axis=-1), mode="RGB").save(
        os.path.join(TEX_DIR, f"{prefix}_amb.png")
    )
    print(
        f"Wrote 2K bark set: {prefix} | median sRGB=[{med[0]:.3f}, {med[1]:.3f}, {med[2]:.3f}] "
        f"HSV=[{hsv[0]*360:.1f}deg, {hsv[1]*100:.1f}%, {hsv[2]*100:.1f}%]"
    )


def build_conifer_bark():
    """Highland Tall Pine: weathered pale silver-grey-brown fissured bark calibrated to HBS Highlands palette.
    Target from retail_profiles.json tallPine_bark: median sRGB ~ [0.420, 0.396, 0.365], HSV [34deg, 13%, 42%].
    """
    rng = np.random.default_rng(10421)

    wx_lo = periodic_fbm(SIZE, 6, 3, 4, 2.0, 0.5, rng)
    wy_lo = periodic_fbm(SIZE, 4, 4, 4, 2.0, 0.5, rng)
    wx_hi = periodic_fbm(SIZE, 28, 12, 4, 2.0, 0.55, rng)
    wy_hi = periodic_fbm(SIZE, 16, 16, 4, 2.0, 0.55, rng)

    ridge1 = periodic_fbm(SIZE, 22, 4, 5, 2.0, 0.55, rng, ridged=True)
    ridge1 = warp_field(ridge1, wx_lo, wy_lo, 95.0, 40.0)
    ridge1 = warp_field(ridge1, wx_hi, wy_hi, 22.0, 14.0)

    _, edge, cid = periodic_voronoi_bark(SIZE, cells_x=28, cells_y=6, rng=rng, jitter=0.92)
    edge_w = warp_field(edge, wx_lo, wy_lo, 110.0, 50.0)
    edge_w = warp_field(edge_w, wx_hi, wy_hi, 28.0, 18.0)
    cid_w = warp_field(cid, wx_lo, wy_lo, 110.0, 50.0)
    cid_w = warp_field(cid_w, wx_hi, wy_hi, 20.0, 14.0)

    fibers = periodic_fbm(SIZE, 48, 8, 5, 2.0, 0.55, rng)
    fibers = warp_field(fibers, wx_hi, wy_hi, 12.0, 8.0)
    flakes = periodic_fbm(SIZE, 36, 18, 4, 2.0, 0.52, rng, ridged=True)
    fine = periodic_fbm(SIZE, 128, 48, 4, 2.0, 0.52, rng)

    plate_step = np.clip((edge_w - 0.02) / 0.28, 0.0, 1.0)
    height = (
        0.44 * np.power(ridge1, 0.85)
        + 0.24 * plate_step * (0.65 + 0.35 * cid_w)
        + 0.16 * fibers
        + 0.10 * flakes
        + 0.06 * fine
    )
    height = (height - height.min()) / (height.max() - height.min() + 1e-6)
    ridge_mask = np.clip((height - 0.18) / 0.65, 0.0, 1.0)

    # Weathered pale grey-brown Highland conifer bark (matching HBS TreesVaried bark strip)
    c_fissure = np.array([0.21, 0.19, 0.17], dtype=np.float32)
    c_mid = np.array([0.39, 0.365, 0.335], dtype=np.float32)
    c_outer_a = np.array([0.46, 0.435, 0.40], dtype=np.float32)
    c_outer_b = np.array([0.51, 0.48, 0.44], dtype=np.float32)
    c_lichen = np.array([0.47, 0.48, 0.42], dtype=np.float32)

    outer_col = c_outer_a * (1.0 - cid_w[..., None]) + c_outer_b * cid_w[..., None]
    t1 = np.clip(ridge_mask * 2.1, 0.0, 1.0)[..., None]
    t2 = np.clip((ridge_mask - 0.45) * 1.9, 0.0, 1.0)[..., None]
    col = np.where(
        ridge_mask[..., None] < 0.45,
        c_fissure * (1.0 - t1) + c_mid * t1,
        c_mid * (1.0 - t2) + outer_col * t2,
    )
    col *= (0.86 + 0.28 * fibers[..., None]) * (0.93 + 0.14 * fine[..., None])

    lichen_noise = periodic_fbm(SIZE, 9, 9, 4, 2.0, 0.55, rng)
    lichen_mask = np.clip((lichen_noise - 0.60) / 0.16, 0.0, 1.0) * ridge_mask * 0.35
    col = col * (1.0 - lichen_mask[..., None]) + c_lichen * lichen_mask[..., None]

    ao = np.clip(0.38 + 0.62 * np.power(ridge_mask, 0.65), 0.35, 1.0)
    smoothness = np.clip(0.08 + 0.09 * ridge_mask + 0.03 * fine, 0.07, 0.22)

    save_bark_set("ucuTxrTree_barkConifer", np.clip(col, 0.0, 1.0), height, smoothness, ao)


def build_scots_pine_bark():
    """Highland Scots Pine: flaky warm tan-russet & weathered grey bark calibrated to HBS treeAtlas Scots strip.
    Target from retail_profiles.json scotsPine_bark: median sRGB ~ [0.406, 0.337, 0.297], HSV [22deg, 27%, 41%].
    """
    rng = np.random.default_rng(15791)

    wx_lo = periodic_fbm(SIZE, 6, 3, 4, 2.0, 0.5, rng)
    wy_lo = periodic_fbm(SIZE, 4, 4, 4, 2.0, 0.5, rng)
    wx_hi = periodic_fbm(SIZE, 26, 12, 4, 2.0, 0.55, rng)
    wy_hi = periodic_fbm(SIZE, 16, 16, 4, 2.0, 0.55, rng)

    ridge1 = periodic_fbm(SIZE, 18, 4, 5, 2.0, 0.54, rng, ridged=True)
    ridge1 = warp_field(ridge1, wx_lo, wy_lo, 90.0, 40.0)
    ridge1 = warp_field(ridge1, wx_hi, wy_hi, 20.0, 14.0)

    _, edge, cid = periodic_voronoi_bark(SIZE, cells_x=20, cells_y=7, rng=rng, jitter=0.90)
    edge_w = warp_field(edge, wx_lo, wy_lo, 100.0, 48.0)
    cid_w = warp_field(cid, wx_lo, wy_lo, 100.0, 48.0)

    fibers = periodic_fbm(SIZE, 42, 9, 5, 2.0, 0.55, rng)
    fine = periodic_fbm(SIZE, 112, 48, 4, 2.0, 0.52, rng)

    plate_step = np.clip((edge_w - 0.02) / 0.26, 0.0, 1.0)
    height = (
        0.38 * np.power(ridge1, 0.85)
        + 0.34 * plate_step * (0.65 + 0.35 * cid_w)
        + 0.18 * fibers
        + 0.10 * fine
    )
    height = (height - height.min()) / (height.max() - height.min() + 1e-6)
    ridge_mask = np.clip((height - 0.18) / 0.65, 0.0, 1.0)

    c_fissure = np.array([0.20, 0.155, 0.135], dtype=np.float32)
    c_tan = np.array([0.43, 0.335, 0.275], dtype=np.float32)
    c_outer_a = np.array([0.42, 0.365, 0.33], dtype=np.float32)
    c_outer_b = np.array([0.49, 0.39, 0.32], dtype=np.float32)

    outer_col = c_outer_a * (1.0 - cid_w[..., None]) + c_outer_b * cid_w[..., None]
    t1 = np.clip(ridge_mask * 2.0, 0.0, 1.0)[..., None]
    t2 = np.clip((ridge_mask - 0.46) * 1.85, 0.0, 1.0)[..., None]
    col = np.where(
        ridge_mask[..., None] < 0.46,
        c_fissure * (1.0 - t1) + c_tan * t1,
        c_tan * (1.0 - t2) + outer_col * t2,
    )
    col *= (0.86 + 0.28 * fibers[..., None]) * (0.93 + 0.14 * fine[..., None])

    ao = np.clip(0.36 + 0.64 * np.power(ridge_mask, 0.65), 0.32, 1.0)
    smoothness = np.clip(0.08 + 0.10 * ridge_mask + 0.03 * fine, 0.07, 0.23)

    save_bark_set("ucuTxrTree_barkScotsPine", np.clip(col, 0.0, 1.0), height, smoothness, ao)


def build_deciduous_bark():
    """Highland Oak / Mountain Ash: interlocking weathered pale silver-grey bark calibrated to HBS treeAtlas.
    Target from retail_profiles.json deciduous_bark: median sRGB ~ [0.403, 0.374, 0.339], HSV [32deg, 16%, 40%].
    """
    rng = np.random.default_rng(20837)

    wx = periodic_fbm(SIZE, 6, 3, 4, 2.0, 0.5, rng)
    wy = periodic_fbm(SIZE, 4, 4, 4, 2.0, 0.5, rng)

    ridge_main = periodic_fbm(SIZE, 24, 5, 5, 2.0, 0.52, rng, ridged=True)
    ridge_main = warp_field(ridge_main, wx, wy, 56.0, 28.0)

    ridge_sub = periodic_fbm(SIZE, 48, 12, 4, 2.0, 0.5, rng, ridged=True)
    ridge_sub = warp_field(ridge_sub, wx, wy, 24.0, 16.0)

    lenticels = periodic_fbm(SIZE, 10, 64, 3, 2.0, 0.5, rng)
    lenticel_cut = np.clip((lenticels - 0.72) / 0.18, 0.0, 1.0)

    fine = periodic_fbm(SIZE, 96, 64, 4, 2.0, 0.5, rng)
    macro = periodic_fbm(SIZE, 4, 4, 3, 2.0, 0.5, rng)

    height = (
        0.54 * np.power(ridge_main, 0.85)
        + 0.24 * ridge_sub
        + 0.14 * fine
        + 0.08 * macro
        - 0.10 * lenticel_cut
    )
    height = (height - height.min()) / (height.max() - height.min() + 1e-6)

    ridge_mask = np.clip((height - 0.22) / 0.60, 0.0, 1.0)
    c_crevice = np.array([0.21, 0.195, 0.175], dtype=np.float32)
    c_mid = np.array([0.39, 0.365, 0.33], dtype=np.float32)
    c_crest = np.array([0.48, 0.45, 0.41], dtype=np.float32)
    c_moss = np.array([0.34, 0.36, 0.26], dtype=np.float32)

    t1 = np.clip(ridge_mask * 2.0, 0.0, 1.0)[..., None]
    t2 = np.clip((ridge_mask - 0.5) * 2.0, 0.0, 1.0)[..., None]
    col = np.where(
        ridge_mask[..., None] < 0.5,
        c_crevice * (1.0 - t1) + c_mid * t1,
        c_mid * (1.0 - t2) + c_crest * t2,
    )
    col *= (0.90 + 0.20 * macro[..., None]) * (0.93 + 0.14 * fine[..., None])
    col *= (1.0 - 0.20 * lenticel_cut[..., None])

    moss_noise = periodic_fbm(SIZE, 7, 7, 4, 2.0, 0.55, rng)
    moss_mask = np.clip((moss_noise - 0.60) / 0.18, 0.0, 1.0) * (1.0 - ridge_mask * 0.7) * 0.32
    col = col * (1.0 - moss_mask[..., None]) + c_moss * moss_mask[..., None]

    ao = np.clip(0.38 + 0.62 * np.power(ridge_mask, 0.7), 0.34, 1.0)
    smoothness = np.clip(0.09 + 0.09 * ridge_mask + 0.03 * fine, 0.08, 0.23)

    save_bark_set("ucuTxrTree_barkDeciduous", np.clip(col, 0.0, 1.0), height, smoothness, ao)


if __name__ == "__main__":
    build_conifer_bark()
    build_scots_pine_bark()
    build_deciduous_bark()
    print("Bark PBR bake complete.")
