"""
UCU-Environment: Procedural 2K Seamless PBR Bark Generator for Wave 2 Biomes
(Jungle + Desert + Badlands).

Generates 7 calibrated 2048x2048 tileable bark texture sets matched directly to
retail_profiles_wave2.json median sRGB / HSV targets:
  1. ucuTxrTree_barkJungleFicus     (HSV ~11deg, 37%, 46% — reddish-brown braided banyan + subtle moss)
  2. ucuTxrTree_barkJunglePalm      (HSV ~33deg, 43%, 42% — warm brown ringed palm trunk + moss)
  3. ucuTxrTree_barkDesertPaloVerde (HSV ~56deg, 29%, 59% — smooth olive-greenish-tan bark)
  4. ucuTxrTree_barkDesertSmooth    (HSV ~28deg, 16%, 46% — weathered silver-taupe juniper bark)
  5. ucuTxrTree_barkDesertFurrow    (HSV ~26deg, 29%, 41% — deeply furrowed grey-brown ironwood)
  6. ucuTxrTree_barkBadlandsDark    (HSV ~26deg, 22%, 55% — cracked warm taupe deadwood)
  7. ucuTxrTree_barkBadlandsPale    (HSV ~33deg, 18%, 71% — sun-bleached bone-pale deadwood)
"""
import os
import sys
import numpy as np

SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, SCRIPT_DIR)
from bake_bark import (
    SIZE,
    periodic_fbm,
    warp_field,
    save_bark_set,
)


def _blend3(rm, c_dark, c_mid, c_hi):
    t1 = np.clip(rm * 2.0, 0.0, 1.0)[..., None]
    t2 = np.clip((rm - 0.5) * 2.0, 0.0, 1.0)[..., None]
    return np.where(rm[..., None] < 0.5, c_dark * (1 - t1) + c_mid * t1, c_mid * (1 - t2) + c_hi * t2)


def build_wave2_bark(kind):
    y_grid, x_grid = np.mgrid[0:SIZE, 0:SIZE].astype(np.float32) / float(SIZE)

    if kind == "JunglePalm":
        rng = np.random.default_rng(71001)
        warp = periodic_fbm(SIZE, 4, 4, 3, 2.0, 0.5, rng)
        rings = np.sin((y_grid * 26.0 + warp * 0.40) * 2.0 * np.pi) * 0.5 + 0.5
        rings = np.power(rings, 0.65)
        fibers = periodic_fbm(SIZE, 36, 8, 4, 2.0, 0.52, rng, ridged=True)
        fine = periodic_fbm(SIZE, 64, 48, 4, 2.0, 0.50, rng)
        moss_n = periodic_fbm(SIZE, 8, 8, 4, 2.0, 0.55, rng)
        height = 0.54 * rings + 0.28 * fibers + 0.18 * fine
        height = (height - height.min()) / (height.max() - height.min() + 1e-6)
        rm = np.clip((height - 0.18) / 0.66, 0.0, 1.0)
        col = _blend3(rm, np.array([0.27, 0.21, 0.14], np.float32),
                          np.array([0.42, 0.34, 0.24], np.float32),
                          np.array([0.52, 0.43, 0.31], np.float32))
        moss_m = np.clip((moss_n - 0.66) * 3.5, 0.0, 0.45)[..., None]
        col = col * (1 - moss_m) + np.array([0.24, 0.42, 0.34], np.float32) * moss_m
        ao = np.clip(0.56 + 0.44 * height, 0.42, 1.0)
        smooth = np.clip(0.11 + 0.08 * height, 0.08, 0.22)
        nrm_s = 4.2

    elif kind == "JungleFicus":
        rng = np.random.default_rng(72001)
        wx = periodic_fbm(SIZE, 6, 4, 4, 2.0, 0.5, rng)
        wy = periodic_fbm(SIZE, 4, 4, 4, 2.0, 0.5, rng)
        braid = np.sin((x_grid * 14.0 + wx * 2.6) * 2.0 * np.pi) * 0.5 + 0.5
        ridges = warp_field(periodic_fbm(SIZE, 20, 6, 5, 2.0, 0.52, rng, ridged=True), wx, wy, 44.0, 22.0)
        fine = periodic_fbm(SIZE, 64, 48, 4, 2.0, 0.50, rng)
        moss_n = periodic_fbm(SIZE, 10, 10, 4, 2.0, 0.55, rng)
        height = 0.40 * braid + 0.42 * ridges + 0.18 * fine
        height = (height - height.min()) / (height.max() - height.min() + 1e-6)
        rm = np.clip((height - 0.18) / 0.66, 0.0, 1.0)
        col = _blend3(rm, np.array([0.30, 0.20, 0.18], np.float32),
                          np.array([0.46, 0.32, 0.29], np.float32),
                          np.array([0.58, 0.42, 0.38], np.float32))
        moss_m = np.clip((moss_n - 0.66) * 3.5, 0.0, 0.40)[..., None]
        col = col * (1 - moss_m) + np.array([0.26, 0.42, 0.34], np.float32) * moss_m
        ao = np.clip(0.54 + 0.46 * height, 0.40, 1.0)
        smooth = np.clip(0.14 + 0.10 * height, 0.08, 0.26)
        nrm_s = 4.6

    elif kind == "DesertPaloVerde":
        rng = np.random.default_rng(73001)
        broad = periodic_fbm(SIZE, 6, 6, 4, 2.0, 0.5, rng)
        lent = periodic_fbm(SIZE, 10, 32, 3, 2.0, 0.5, rng)
        fine = periodic_fbm(SIZE, 48, 36, 4, 2.0, 0.52, rng)
        height = 0.46 * broad + 0.30 * fine + 0.24 * lent
        height = (height - height.min()) / (height.max() - height.min() + 1e-6)
        rm = np.clip((height - 0.18) / 0.66, 0.0, 1.0)
        col = _blend3(rm, np.array([0.45, 0.44, 0.31], np.float32),
                          np.array([0.59, 0.58, 0.42], np.float32),
                          np.array([0.67, 0.66, 0.50], np.float32))
        ao = np.clip(0.74 + 0.26 * height, 0.64, 1.0)
        smooth = np.clip(0.16 + 0.08 * height, 0.10, 0.26)
        nrm_s = 2.4

    elif kind == "DesertSmooth":
        rng = np.random.default_rng(74001)
        wx = periodic_fbm(SIZE, 6, 3, 4, 2.0, 0.5, rng)
        wy = periodic_fbm(SIZE, 4, 4, 4, 2.0, 0.5, rng)
        strips = warp_field(periodic_fbm(SIZE, 28, 6, 5, 2.0, 0.52, rng, ridged=True), wx, wy, 36.0, 18.0)
        fine = periodic_fbm(SIZE, 64, 48, 4, 2.0, 0.52, rng)
        macro = periodic_fbm(SIZE, 6, 6, 3, 2.0, 0.5, rng)
        height = 0.54 * strips + 0.28 * fine + 0.18 * macro
        height = (height - height.min()) / (height.max() - height.min() + 1e-6)
        rm = np.clip((height - 0.20) / 0.64, 0.0, 1.0)
        col = _blend3(rm, np.array([0.33, 0.29, 0.26], np.float32),
                          np.array([0.46, 0.42, 0.38], np.float32),
                          np.array([0.57, 0.53, 0.49], np.float32))
        ao = np.clip(0.60 + 0.40 * height, 0.48, 1.0)
        smooth = np.clip(0.10 + 0.08 * height, 0.06, 0.20)
        nrm_s = 3.8

    elif kind == "DesertFurrow":
        rng = np.random.default_rng(75001)
        wx = periodic_fbm(SIZE, 6, 4, 4, 2.0, 0.5, rng)
        wy = periodic_fbm(SIZE, 4, 4, 4, 2.0, 0.5, rng)
        fiss = warp_field(periodic_fbm(SIZE, 24, 5, 5, 2.0, 0.54, rng, ridged=True), wx, wy, 48.0, 24.0)
        grain = periodic_fbm(SIZE, 72, 48, 4, 2.0, 0.52, rng)
        height = 0.68 * np.power(fiss, 1.15) + 0.32 * grain
        height = (height - height.min()) / (height.max() - height.min() + 1e-6)
        rm = np.clip((height - 0.20) / 0.62, 0.0, 1.0)
        col = _blend3(rm, np.array([0.24, 0.20, 0.17], np.float32),
                          np.array([0.41, 0.34, 0.29], np.float32),
                          np.array([0.54, 0.47, 0.41], np.float32))
        ao = np.clip(0.48 + 0.52 * height, 0.38, 1.0)
        smooth = np.clip(0.08 + 0.07 * height, 0.05, 0.18)
        nrm_s = 5.4

    elif kind == "BadlandsDark":
        rng = np.random.default_rng(76001)
        wx = periodic_fbm(SIZE, 6, 4, 4, 2.0, 0.5, rng)
        wy = periodic_fbm(SIZE, 4, 4, 4, 2.0, 0.5, rng)
        fiss = warp_field(periodic_fbm(SIZE, 22, 5, 5, 2.0, 0.52, rng, ridged=True), wx, wy, 44.0, 22.0)
        grain = periodic_fbm(SIZE, 64, 48, 4, 2.0, 0.52, rng)
        height = 0.64 * np.power(fiss, 1.10) + 0.36 * grain
        height = (height - height.min()) / (height.max() - height.min() + 1e-6)
        rm = np.clip((height - 0.18) / 0.64, 0.0, 1.0)
        col = _blend3(rm, np.array([0.38, 0.33, 0.29], np.float32),
                          np.array([0.55, 0.48, 0.43], np.float32),
                          np.array([0.67, 0.60, 0.54], np.float32))
        ao = np.clip(0.54 + 0.46 * height, 0.42, 1.0)
        smooth = np.clip(0.08 + 0.06 * height, 0.05, 0.16)
        nrm_s = 5.0

    elif kind == "BadlandsPale":
        rng = np.random.default_rng(77001)
        wx = periodic_fbm(SIZE, 6, 4, 4, 2.0, 0.5, rng)
        wy = periodic_fbm(SIZE, 4, 4, 4, 2.0, 0.5, rng)
        fiss = warp_field(periodic_fbm(SIZE, 20, 5, 5, 2.0, 0.52, rng, ridged=True), wx, wy, 40.0, 20.0)
        grain = periodic_fbm(SIZE, 64, 48, 4, 2.0, 0.52, rng)
        height = 0.62 * np.power(fiss, 1.05) + 0.38 * grain
        height = (height - height.min()) / (height.max() - height.min() + 1e-6)
        rm = np.clip((height - 0.18) / 0.64, 0.0, 1.0)
        col = _blend3(rm, np.array([0.52, 0.47, 0.41], np.float32),
                          np.array([0.71, 0.65, 0.58], np.float32),
                          np.array([0.82, 0.77, 0.70], np.float32))
        ao = np.clip(0.58 + 0.42 * height, 0.46, 1.0)
        smooth = np.clip(0.08 + 0.06 * height, 0.05, 0.16)
        nrm_s = 4.6
    else:
        raise ValueError(kind)

    save_bark_set(f"ucuTxrTree_bark{kind}", np.clip(col, 0.0, 1.0), height, smooth, ao)


if __name__ == "__main__":
    for k in ("JungleFicus", "JunglePalm", "DesertPaloVerde", "DesertSmooth", "DesertFurrow", "BadlandsDark", "BadlandsPale"):
        build_wave2_bark(k)
    print("All 7 Wave 2 2K bark PBR sets generated successfully.")
