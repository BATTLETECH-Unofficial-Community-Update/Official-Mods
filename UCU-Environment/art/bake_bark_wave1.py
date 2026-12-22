"""
UCU-Environment: Wave 1 (Lowlands + Tundra + Polar) 2K seamless tiling bark PBR baker.

Generates 4 calibrated 2048x2048 seamless bark sets matching retail_profiles_wave1.json:
  - ucuTxrTree_barkLowland_{alb,nrm,mtl,amb}.png     (Elm/Alder/Yew furrowed grey-olive bark)
  - ucuTxrTree_barkTundra_{alb,nrm,mtl,amb}.png      (Weathered cool grey-brown frost-flecked bark)
  - ucuTxrTree_barkPolarSnowy_{alb,nrm,mtl,amb}.png  (Dark cool slate-grey bark with snow streaks)
  - ucuTxrTree_barkPolarBirch_{alb,nrm,mtl,amb}.png  (Papery silver-white birch bark with dark lenticels)
"""
import os
import sys
import numpy as np

SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, SCRIPT_DIR)
from bake_bark import (
    SIZE,
    periodic_fbm,
    periodic_voronoi_bark,
    warp_field,
    save_bark_set,
)


def build_lowland_bark():
    """Target lowland_spring bark_furrow/smooth: median sRGB ~ [0.42, 0.42, 0.40], HSV [65deg, 5%, 42%]."""
    rng = np.random.default_rng(31001)
    wx = periodic_fbm(SIZE, 6, 3, 4, 2.0, 0.5, rng)
    wy = periodic_fbm(SIZE, 4, 4, 4, 2.0, 0.5, rng)

    ridge1 = warp_field(periodic_fbm(SIZE, 22, 5, 5, 2.0, 0.52, rng, ridged=True), wx, wy, 52.0, 26.0)
    ridge2 = warp_field(periodic_fbm(SIZE, 44, 12, 4, 2.0, 0.50, rng, ridged=True), wx, wy, 22.0, 14.0)
    fine = periodic_fbm(SIZE, 96, 64, 4, 2.0, 0.52, rng)
    macro = periodic_fbm(SIZE, 4, 4, 3, 2.0, 0.50, rng)

    height = 0.52 * np.power(ridge1, 0.85) + 0.26 * ridge2 + 0.14 * fine + 0.08 * macro
    height = (height - height.min()) / (height.max() - height.min() + 1e-6)
    rm = np.clip((height - 0.20) / 0.62, 0.0, 1.0)

    c_dark = np.array([0.23, 0.23, 0.215], dtype=np.float32)
    c_mid  = np.array([0.41, 0.41, 0.39], dtype=np.float32)
    c_high = np.array([0.50, 0.50, 0.48], dtype=np.float32)
    t1 = np.clip(rm * 2.0, 0.0, 1.0)[..., None]
    t2 = np.clip((rm - 0.5) * 2.0, 0.0, 1.0)[..., None]
    col = np.where(rm[..., None] < 0.5, c_dark * (1 - t1) + c_mid * t1, c_mid * (1 - t2) + c_high * t2)
    col *= (0.90 + 0.20 * macro[..., None]) * (0.94 + 0.12 * fine[..., None])

    ao = np.clip(0.38 + 0.62 * np.power(rm, 0.68), 0.35, 1.0)
    smooth = np.clip(0.09 + 0.09 * rm + 0.03 * fine, 0.08, 0.22)
    save_bark_set("ucuTxrTree_barkLowland", np.clip(col, 0.0, 1.0), height, smooth, ao)


def build_tundra_bark():
    """Target tundra_frozen bark_pine/dark: median sRGB ~ [0.38, 0.37, 0.34] with subtle frost rime."""
    rng = np.random.default_rng(32002)
    wx = periodic_fbm(SIZE, 6, 3, 4, 2.0, 0.5, rng)
    wy = periodic_fbm(SIZE, 4, 4, 4, 2.0, 0.5, rng)

    ridge1 = warp_field(periodic_fbm(SIZE, 24, 4, 5, 2.0, 0.54, rng, ridged=True), wx, wy, 75.0, 32.0)
    _, edge, cid = periodic_voronoi_bark(SIZE, 24, 6, rng, jitter=0.90)
    edge_w = warp_field(edge, wx, wy, 85.0, 38.0)
    fibers = periodic_fbm(SIZE, 48, 10, 5, 2.0, 0.54, rng)
    fine = periodic_fbm(SIZE, 112, 48, 4, 2.0, 0.52, rng)

    plate = np.clip((edge_w - 0.02) / 0.28, 0.0, 1.0)
    height = 0.48 * np.power(ridge1, 0.85) + 0.24 * plate + 0.18 * fibers + 0.10 * fine
    height = (height - height.min()) / (height.max() - height.min() + 1e-6)
    rm = np.clip((height - 0.18) / 0.64, 0.0, 1.0)

    c_dark = np.array([0.19, 0.185, 0.175], dtype=np.float32)
    c_mid  = np.array([0.36, 0.355, 0.33], dtype=np.float32)
    c_high = np.array([0.45, 0.445, 0.415], dtype=np.float32)
    c_frost = np.array([0.74, 0.76, 0.78], dtype=np.float32)

    t1 = np.clip(rm * 2.0, 0.0, 1.0)[..., None]
    t2 = np.clip((rm - 0.5) * 2.0, 0.0, 1.0)[..., None]
    col = np.where(rm[..., None] < 0.5, c_dark * (1 - t1) + c_mid * t1, c_mid * (1 - t2) + c_high * t2)
    col *= (0.88 + 0.24 * fibers[..., None])

    # Subtle windward frost dusting in bark pockets
    frost_n = periodic_fbm(SIZE, 8, 6, 4, 2.0, 0.55, rng)
    frost_m = np.clip((frost_n - 0.64) / 0.14, 0.0, 1.0) * (0.35 + 0.65 * rm) * 0.42
    col = col * (1.0 - frost_m[..., None]) + c_frost * frost_m[..., None]

    ao = np.clip(0.36 + 0.64 * np.power(rm, 0.65), 0.34, 1.0)
    smooth = np.clip(0.08 + 0.10 * rm + 0.08 * frost_m, 0.08, 0.28)
    save_bark_set("ucuTxrTree_barkTundra", np.clip(col, 0.0, 1.0), height, smooth, ao)


def build_polar_snowy_bark():
    """Target polar_frozen bark_snowy: cool slate-grey bark [0.32, 0.35, 0.38] with snow streaks."""
    rng = np.random.default_rng(33003)
    wx = periodic_fbm(SIZE, 6, 3, 4, 2.0, 0.5, rng)
    wy = periodic_fbm(SIZE, 4, 4, 4, 2.0, 0.5, rng)

    ridge1 = warp_field(periodic_fbm(SIZE, 24, 4, 5, 2.0, 0.54, rng, ridged=True), wx, wy, 70.0, 32.0)
    fibers = periodic_fbm(SIZE, 52, 10, 5, 2.0, 0.54, rng)
    fine = periodic_fbm(SIZE, 112, 48, 4, 2.0, 0.52, rng)

    height = 0.56 * np.power(ridge1, 0.85) + 0.28 * fibers + 0.16 * fine
    height = (height - height.min()) / (height.max() - height.min() + 1e-6)
    rm = np.clip((height - 0.18) / 0.64, 0.0, 1.0)

    c_dark = np.array([0.16, 0.18, 0.21], dtype=np.float32)
    c_mid  = np.array([0.29, 0.32, 0.36], dtype=np.float32)
    c_high = np.array([0.38, 0.41, 0.45], dtype=np.float32)
    c_snow = np.array([0.82, 0.84, 0.87], dtype=np.float32)

    t1 = np.clip(rm * 2.0, 0.0, 1.0)[..., None]
    t2 = np.clip((rm - 0.5) * 2.0, 0.0, 1.0)[..., None]
    col = np.where(rm[..., None] < 0.5, c_dark * (1 - t1) + c_mid * t1, c_mid * (1 - t2) + c_high * t2)
    col *= (0.88 + 0.24 * fibers[..., None])

    # Crisp diagonal wind-driven snow streaks matching retail polar bark strip
    snow_n = warp_field(periodic_fbm(SIZE, 5, 5, 4, 2.0, 0.55, rng), wx, wy, 90.0, 60.0)
    snow_m = np.clip((snow_n - 0.58) / 0.12, 0.0, 1.0) * 0.72
    col = col * (1.0 - snow_m[..., None]) + c_snow * snow_m[..., None]

    ao = np.clip(0.38 + 0.62 * np.power(rm, 0.65) + 0.15 * snow_m, 0.35, 1.0)
    smooth = np.clip(0.09 + 0.08 * rm + 0.14 * snow_m, 0.08, 0.32)
    save_bark_set("ucuTxrTree_barkPolarSnowy", np.clip(col, 0.0, 1.0), height, smooth, ao)


def build_polar_birch_bark():
    """Papery silver-white Polar Birch bark with dark horizontal lenticels and peeling seams."""
    rng = np.random.default_rng(34004)
    wx = periodic_fbm(SIZE, 5, 4, 4, 2.0, 0.5, rng)
    wy = periodic_fbm(SIZE, 4, 6, 4, 2.0, 0.5, rng)

    # Subtle horizontal papery layers + crisp dark lenticel dashes
    layers = warp_field(periodic_fbm(SIZE, 6, 28, 4, 2.0, 0.50, rng), wx, wy, 24.0, 18.0)
    lent_raw = warp_field(periodic_fbm(SIZE, 8, 72, 4, 2.0, 0.54, rng), wx, wy, 18.0, 10.0)
    lenticel = np.clip((lent_raw - 0.65) / 0.14, 0.0, 1.0)
    # Dark basal/knot bark patches
    knot_raw = warp_field(periodic_fbm(SIZE, 5, 9, 4, 2.0, 0.55, rng), wx, wy, 40.0, 30.0)
    knot_m = np.clip((knot_raw - 0.68) / 0.12, 0.0, 1.0) * 0.75
    fine = periodic_fbm(SIZE, 80, 96, 4, 2.0, 0.50, rng)

    height = 0.65 + 0.18 * layers + 0.10 * fine - 0.32 * lenticel - 0.25 * knot_m
    height = (height - height.min()) / (height.max() - height.min() + 1e-6)

    c_paper_a = np.array([0.66, 0.65, 0.63], dtype=np.float32)
    c_paper_b = np.array([0.78, 0.77, 0.74], dtype=np.float32)
    c_lent    = np.array([0.16, 0.15, 0.145], dtype=np.float32)
    c_knot    = np.array([0.24, 0.23, 0.22], dtype=np.float32)

    col = c_paper_a * (1.0 - layers[..., None]) + c_paper_b * layers[..., None]
    col *= (0.93 + 0.14 * fine[..., None])
    col = col * (1.0 - lenticel[..., None] * 0.85) + c_lent * (lenticel[..., None] * 0.85)
    col = col * (1.0 - knot_m[..., None]) + c_knot * knot_m[..., None]

    ao = np.clip(0.45 + 0.55 * height, 0.40, 1.0)
    smooth = np.clip(0.14 + 0.12 * (1.0 - lenticel) * (1.0 - knot_m), 0.08, 0.30)
    save_bark_set("ucuTxrTree_barkPolarBirch", np.clip(col, 0.0, 1.0), height, smooth, ao)


if __name__ == "__main__":
    build_lowland_bark()
    build_tundra_bark()
    build_polar_snowy_bark()
    build_polar_birch_bark()
    print("Wave 1 Bark PBR bake complete.")
