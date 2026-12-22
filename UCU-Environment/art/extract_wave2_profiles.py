"""
UCU-Environment: Clean-room geometry, UV-region & palette measurement extractor for
Wave 2 Biomes (Jungle + Desert + Badlands — all 20 remaining retail tree prefabs).

Reads local BattleTech-Unity7 retail LOD0 meshes and atlas PNGs strictly for
measurement (never copies retail vertices or pixels) and writes
art/retail_profiles_wave2.json.
"""
import argparse
import json
import os
import sys
import numpy as np
from PIL import Image

SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, SCRIPT_DIR)
from extract_retail_profiles import (
    parse_unity_mesh,
    dedup_double_sided,
    extract_wood_skeleton,
    extract_foliage_profile,
    measure_texture_region,
)

# All 20 remaining retail tree prefabs (Jungle=4, Desert=10, Badlands=6) -> brings total to 74/74!
WAVE2_SHAPES = [
    # Jungle (4)
    ("shortficus_jungle_shapeA",    "envMdlTree_shortficus_jungle_tropical_shapeA_LOD0.asset", "jungle_tropical"),
    ("tallficus_jungle_shapeA",     "envMdlTree_tallficus_jungle_tropical_shapeA_LOD0.asset",  "jungle_tropical"),
    ("shortPalm_jungle_shapeA",     "envMdlTree_shortPalm_jungle_tropical_shapeA_LOD0.asset",  "jungle_tropical"),
    ("tallPalm_jungle_shapeB",      "envMdlTree_tallPalm_jungle_tropical_shapeB_LOD0.asset",   "jungle_tropical"),
    # Desert (10)
    ("bluePaloVerde_desert_shapeA", "envMdlTree_bluePaloVerde_desert_parched_shapeA_LOD0.asset", "desert_parched"),
    ("bluePaloVerde_desert_shapeB", "envMdlTree_bluePaloVerde_desert_parched_shapeB_LOD0.asset", "desert_parched"),
    ("bluePaloVerde_desert_shapeC", "envMdlTree_bluePaloVerde_desert_parched_shapeC_LOD0.asset", "desert_parched"),
    ("ironWood_desert_shapeA",      "envMdlTree_ironWood_desert_parched_shapeA_LOD0.asset",      "desert_parched"),
    ("ironWood_desert_shapeB",      "envMdlTree_ironWood_desert_parched_shapeB_LOD0.asset",      "desert_parched"),
    ("ironWood_desert_shapeC",      "envMdlTree_ironWood_desert_parched_shapeC_LOD0.asset",      "desert_parched"),
    ("utahJuniper_desert_shapeA",   "envMdlTree_utahJuniper_desert_parched_shapeA_LOD0.asset",   "desert_parched"),
    ("utahJuniper_desert_shapeB",   "envMdlTree_utahJuniper_desert_parched_shapeB_LOD0.asset",   "desert_parched"),
    ("utahJuniper_desert_shapeC",   "envMdlTree_utahJuniper_desert_parched_shapeC_LOD0.asset",   "desert_parched"),
    ("utahJuniper_desert_shapeD",   "envMdlTree_utahJuniper_desert_parched_shapeD_LOD0.asset",   "desert_parched"),
    # Badlands (6)
    ("largeDead_badlands_shapeA",   "envMdlTree_largeDead_badlands_parched_shapeA_LOD0.asset",   "badlands_parched"),
    ("largeDead_badlands_shapeB",   "envMdlTree_largeDead_badlands_parched_shapeB_LOD0.asset",   "badlands_parched"),
    ("smallDead_badlands_shapeA",   "envMdlTree_smallDead_badlands_parched_shapeA_LOD0.asset",   "badlands_parched"),
    ("smallDead_badlands_shapeB",   "envMdlTree_smallDead_badlands_parched_shapeB_LOD0.asset",   "badlands_parched"),
    ("smallDead_badlands_shapeC",   "envMdlTree_smallDead_badlands_parched_shapeC_LOD0.asset",   "badlands_parched"),
    ("smallDead_badlands_shapeD",   "envMdlTree_smallDead_badlands_parched_shapeD_LOD0.asset",   "badlands_parched"),
]

# Regions in Unity UV convention: (u0, u1, v0_bottom, v1_top)
ATLAS_REGIONS = {
    "jungle_tropical": {
        "file": "envTxrTree_treesVaried_jungle_tropical_alb.png",
        "bark_u_min": 0.86,
        "regions": {
            "bark_palm":      (0.875, 0.935, 0.02, 0.98),
            "bark_ficus":     (0.940, 0.995, 0.02, 0.98),
            "ficus_leaves":   (0.02,  0.49,  0.02, 0.40),
            "palm_teal_top":  (0.65,  0.76,  0.60, 0.99),
            "palm_teal_bot":  (0.65,  0.76,  0.24, 0.60),
            "palm_var_top":   (0.50,  0.64,  0.62, 0.98),
            "palm_var_bot":   (0.50,  0.64,  0.26, 0.61),
            "bare_branch":    (0.04,  0.21,  0.50, 0.98),
            "small_fern_grp": (0.22,  0.45,  0.64, 0.95),
        },
    },
    "desert_parched": {
        "file": "envTxrTree_treesVaried_desert_parched_alb.png",
        "bark_u_min": 0.80,
        "regions": {
            "bark_paloVerde": (0.815, 0.870, 0.02, 0.98),
            "bark_smooth":    (0.878, 0.935, 0.02, 0.98),
            "bark_furrow":    (0.940, 0.995, 0.02, 0.98),
            "olive_fine":     (0.01,  0.46,  0.56, 0.99),
            "sage_juniper":   (0.47,  0.78,  0.65, 0.99),
            "silver_ironwood":(0.46,  0.79,  0.28, 0.64),
            "gold_bloom":     (0.01,  0.48,  0.01, 0.49),
            "bare_branch":    (0.45,  0.80,  0.02, 0.27),
        },
    },
    "badlands_parched": {
        "file": "envTxrTree_treesVaried_badlands_parched_alb.png",
        "bark_u_min": 0.86,
        "regions": {
            "bark_dark":      (0.875, 0.932, 0.02, 0.98),
            "bark_pale":      (0.938, 0.995, 0.02, 0.98),
            "dead_twigs":     (0.01,  0.45,  0.55, 0.99),
            "dry_bramble":    (0.01,  0.30,  0.24, 0.53),
            "dry_spray":      (0.60,  0.85,  0.44, 0.71),
            "stump_cap":      (0.63,  0.83,  0.20, 0.40),
        },
    },
}


def classify_wave2_tri(atlas_name, tri_pos, tri_col, tri_uv):
    cfg = ATLAS_REGIONS[atlas_name]
    u = float(np.mean(tri_uv[:, 0])) % 1.0
    v = float(np.mean(tri_uv[:, 1])) % 1.0
    r_mean = float(np.mean(tri_col[:, 0]))

    matched = "other"
    for rname, (u0, u1, v0, v1) in cfg["regions"].items():
        if u0 <= u <= u1 and v0 <= v <= v1:
            matched = rname
            break

    if matched in ("bare_branch", "dead_twigs", "dry_spray"):
        return "dead_twig", matched
    if u >= cfg["bark_u_min"] or matched.startswith("bark_") or matched == "stump_cap":
        return "wood", matched
    if matched == "other" and r_mean < 0.015:
        return "wood", matched
    return "foliage", matched


def measure_wave2_palettes(tex_dir):
    out = {}
    tint = (1.0, 1.0, 1.0)
    for aname, cfg in ATLAS_REGIONS.items():
        img = np.array(Image.open(os.path.join(tex_dir, cfg["file"])).convert("RGBA"))
        ap = {}
        for rname, (u0, u1, v0, v1) in cfg["regions"].items():
            ap[rname] = measure_texture_region(img, u0, u1, v0, v1, tint, 0.40)
        out[aname] = ap
    return out


def main():
    mod_dir = os.path.dirname(SCRIPT_DIR)
    official_mods = os.path.dirname(mod_dir)
    default_ucu = os.path.join(os.path.dirname(official_mods), "BattleTech-Unity7")

    ap = argparse.ArgumentParser()
    ap.add_argument("--ucu", default=default_ucu)
    ap.add_argument("--out", default=os.path.join(SCRIPT_DIR, "retail_profiles_wave2.json"))
    args = ap.parse_args()

    mesh_dir = os.path.join(args.ucu, "Project", "Assets", "Mesh")
    tex_dir = os.path.join(args.ucu, "Project", "Assets", "Texture2D")

    profiles = {
        "schema": "ucu-env-retail-profile-wave2-v1",
        "palettes": measure_wave2_palettes(tex_dir),
        "shapes": {},
    }

    print("=== WAVE 2 RETAIL PALETTE TARGETS (sRGB & HSV) ===")
    for group, regs in profiles["palettes"].items():
        print(f"  [{group.upper()}]")
        for k, v in regs.items():
            if v:
                print(f"    {k:18s}: cov={v['alpha_coverage']:.2f} sRGB={v['median_srgb']} lin={v['median_lin']} HSV={v['median_hsv_deg_pct']}")

    print("\n=== WAVE 2 RETAIL SHAPE PROFILES (20 Unique LOD0 Meshes) ===")
    for name, filename, atlas_kind in WAVE2_SHAPES:
        path = os.path.join(mesh_dir, filename)
        pos, nrm, col, uv0, tris = parse_unity_mesh(path)
        cl_and_reg = [classify_wave2_tri(atlas_kind, pos[t], col[t], uv0[t]) for t in tris]
        classes = [cr[0] for cr in cl_and_reg]
        regs = [cr[1] for cr in cl_and_reg]
        unique_idx = dedup_double_sided(tris, pos, classes)

        wood_idx = [i for i in unique_idx if classes[i] == "wood"]
        fol_idx = [i for i in unique_idx if classes[i] == "foliage"]
        dead_idx = [i for i in unique_idx if classes[i] == "dead_twig"]
        rcounts = {}
        for i in unique_idx:
            rcounts[regs[i]] = rcounts.get(regs[i], 0) + 1

        pmin = pos.min(axis=0)
        pmax = pos.max(axis=0)
        size = pmax - pmin

        skel = extract_wood_skeleton(pos, tris, wood_idx)
        fol = extract_foliage_profile(pos, nrm, tris, fol_idx, dead_idx, skel["trunk_spine"])

        profiles["shapes"][name] = {
            "atlas": atlas_kind,
            "mesh_file": filename,
            "retail_tris_raw": int(len(tris)),
            "retail_tris_unique": int(len(unique_idx)),
            "wood_tris": len(wood_idx),
            "foliage_tris": len(fol_idx),
            "dead_twig_tris": len(dead_idx),
            "region_counts": rcounts,
            "aabb_min": [round(float(x), 3) for x in pmin],
            "aabb_max": [round(float(x), 3) for x in pmax],
            "aabb_size": [round(float(x), 3) for x in size],
            "skeleton": skel,
            "foliage": fol,
        }
        print(
            f"  {name:28s} | raw={len(tris):4d} uniq={len(unique_idx):3d} "
            f"(w={len(wood_idx):3d} f={len(fol_idx):3d} d={len(dead_idx):3d}) | "
            f"aabb=[{size[0]:4.1f}x{size[1]:4.1f}x{size[2]:4.1f}] | regions={rcounts}"
        )

    with open(args.out, "w", encoding="utf-8") as f:
        json.dump(profiles, f, indent=2)
    print(f"\nWrote {args.out} ({len(profiles['shapes'])} shapes).")


if __name__ == "__main__":
    main()
