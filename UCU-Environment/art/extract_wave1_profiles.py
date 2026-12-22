"""
UCU-Environment: Extract clean-room geometric & palette measurement profiles for Wave 1
Forest Biomes (Lowlands + Tundra + Polar) from retail LOD0 meshes and textures.

Outputs: art/retail_profiles_wave1.json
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

# 14 unique Wave 1 shapes covering all 28 Lowlands (12) + Tundra (9) + Polar (7) prefabs
WAVE1_SHAPES = [
    ("shortAlder_shapeA",    "envMdlTree_shortAlder_lowland_spring_shapeA_destruct_LOD0.asset", "lowland"),
    ("shortAlder_shapeB",    "envMdlTree_shortAlder_lowland_spring_shapeB_destruct_LOD0.asset", "lowland"),
    ("shortYew_shapeA",      "envMdlTree_shortYew_lowland_spring_shapeA_destruct_LOD0.asset",   "lowland"),
    ("shortYew_shapeB",      "envMdlTree_shortYew_lowland_spring_shapeB_destruct_LOD0.asset",   "lowland"),
    ("tallElm_shapeA",       "envMdlTree_tallElm_lowland_spring_shapeA_destruct_LOD0.asset",    "lowland"),
    ("tallElm_shapeB",       "envMdlTree_tallElm_lowland_spring_shapeB_destruct_LOD0.asset",    "lowland"),
    ("snowPine_shapeA",      "envMdlTree_snowPine_tundra_frozen_shapeA_destruct_LOD0.asset",    "tundra"),
    ("snowPine_shapeB",      "envMdlTree_snowPine_tundra_frozen_shapeB_destruct_LOD0.asset",    "tundra"),
    ("snowPine_shapeC",      "envMdlTree_snowPine_tundra_frozen_shapeC_destruct_LOD0.asset",    "tundra"),
    ("birch_polar_shapeA",   "envMdlTree_birch_polar_frozen_shapeA_destruct_LOD0.asset",        "polar"),
    ("deadWood_polar_shapeA","envMdlTree_deadWood_polar_frozen_shapeA_LOD0.asset",              "polar"),
    ("deadWood_shared_shapeB","envMdlTree_deadWood_polar_frozen_shapeB_LOD0.asset",             "polar"),
    ("deadWood_polar_shapeC","envMdlTree_deadWood_polar_frozen_shapeC_LOD0.asset",              "polar"),
    ("deadWood_tundra_shapeB","envMdlTree_deadWood_tundra_frozen_shapeB_destruct_LOD0.asset",   "tundra"),
]


def classify_wave1_tri(atlas_kind, tri_pos, tri_col, tri_uv):
    u = float(np.mean(tri_uv[:, 0])) % 1.0
    v = float(np.mean(tri_uv[:, 1])) % 1.0
    r_mean = float(np.mean(tri_col[:, 0]))

    if atlas_kind == "lowland":
        # Right 21% (u >= 0.79) is bark strips
        if u >= 0.79 or r_mean < 0.015:
            return "wood"
        # Mid-left bare branch (u <= 0.32, 0.43 <= v <= 0.56) -> tallElm_shapeA
        if u <= 0.32 and 0.43 <= v <= 0.56:
            return "dead_twig"
        return "foliage"
    elif atlas_kind == "tundra":
        if u >= 0.955 or v <= 0.045 or r_mean < 0.015:
            return "wood"
        # Dead branch webs in center + bare branch bottom-center
        if (0.33 <= u <= 0.64 and 0.36 <= v <= 0.99) or (0.33 <= u <= 0.63 and 0.06 <= v <= 0.16):
            return "dead_twig"
        return "foliage"
    else:  # polar
        if u >= 0.955 or v <= 0.045 or r_mean < 0.015:
            return "wood"
        # Center dead webs + bottom-center bare white frosted birch branch (0.32..0.64, 0.07..0.33)
        if (0.33 <= u <= 0.64 and 0.36 <= v <= 0.99) or (0.32 <= u <= 0.64 and 0.07 <= v <= 0.33):
            return "dead_twig"
        return "foliage"


def measure_wave1_palettes(tex_dir):
    # All 4 Wave 1 materials have _Color = (1, 1, 1, 1)
    tint = (1.0, 1.0, 1.0)
    out = {}

    for season in ("spring", "fall"):
        img = np.array(Image.open(os.path.join(tex_dir, f"envTxrTree_TreesVaried_lowland_{season}_alb.png")).convert("RGBA"))
        out[f"lowland_{season}"] = {
            "bark_smooth":  measure_texture_region(img, 0.805, 0.865, 0.02, 0.98, tint, 0.5),
            "bark_furrow":  measure_texture_region(img, 0.870, 0.995, 0.02, 0.98, tint, 0.5),
            "shortAlder":   measure_texture_region(img, 0.02,  0.42,  0.60, 0.98, tint, 0.45),
            "shortYew":     measure_texture_region(img, 0.02,  0.40,  0.02, 0.40, tint, 0.42),
            "tallElm":      measure_texture_region(img, 0.34,  0.75,  0.36, 0.72, tint, 0.45),
            "bareBranch":   measure_texture_region(img, 0.02,  0.30,  0.45, 0.53, tint, 0.40),
        }

    tnd = np.array(Image.open(os.path.join(tex_dir, "envTxrTree_treesVaried_tundra_frozen_alb.png")).convert("RGBA"))
    out["tundra_frozen"] = {
        "bark_pine":      measure_texture_region(tnd, 0.962, 0.998, 0.06, 0.98, tint, 0.5),
        "bark_dark":      measure_texture_region(tnd, 0.02,  0.94,  0.005, 0.04, tint, 0.5),
        "snowPine_all":   measure_texture_region(tnd, 0.65,  0.95,  0.36, 0.98, tint, 0.42),
        "snowPine_core":  measure_texture_region(tnd, 0.75,  0.86,  0.46, 0.58, tint, 0.42),
        "shortAlder":     measure_texture_region(tnd, 0.02,  0.30,  0.38, 0.66, tint, 0.42),
        "tallElm":        measure_texture_region(tnd, 0.02,  0.32,  0.08, 0.34, tint, 0.42),
        "deadTwigs":      measure_texture_region(tnd, 0.35,  0.63,  0.70, 0.98, tint, 0.35),
        "bareBranch":     measure_texture_region(tnd, 0.34,  0.62,  0.07, 0.15, tint, 0.35),
    }

    pol = np.array(Image.open(os.path.join(tex_dir, "envTxrTree_treesVaried_polar_frozen_alb.png")).convert("RGBA"))
    out["polar_frozen"] = {
        "bark_snowy":     measure_texture_region(pol, 0.962, 0.998, 0.06, 0.98, tint, 0.5),
        "bark_birch_bot": measure_texture_region(pol, 0.02,  0.94,  0.005, 0.04, tint, 0.5),
        "snowPine_all":   measure_texture_region(pol, 0.65,  0.95,  0.06, 0.98, tint, 0.36),
        "snowPine_core":  measure_texture_region(pol, 0.77,  0.84,  0.48, 0.56, tint, 0.36),
        "birch_twigs":    measure_texture_region(pol, 0.34,  0.63,  0.08, 0.32, tint, 0.35),
        "deadTwigs":      measure_texture_region(pol, 0.35,  0.63,  0.70, 0.98, tint, 0.35),
    }
    return out


def main():
    mod_dir = os.path.dirname(SCRIPT_DIR)
    official_mods = os.path.dirname(mod_dir)
    default_ucu = os.path.join(os.path.dirname(official_mods), "BattleTech-Unity7")

    ap = argparse.ArgumentParser()
    ap.add_argument("--ucu", default=default_ucu)
    ap.add_argument("--out", default=os.path.join(SCRIPT_DIR, "retail_profiles_wave1.json"))
    args = ap.parse_args()

    mesh_dir = os.path.join(args.ucu, "Project", "Assets", "Mesh")
    tex_dir = os.path.join(args.ucu, "Project", "Assets", "Texture2D")

    profiles = {
        "schema": "ucu-env-retail-profile-wave1-v1",
        "palettes": measure_wave1_palettes(tex_dir),
        "shapes": {},
    }

    print("=== WAVE 1 RETAIL PALETTE TARGETS (sRGB & HSV) ===")
    for group, regs in profiles["palettes"].items():
        print(f"  [{group.upper()}]")
        for k, v in regs.items():
            if v:
                print(f"    {k:18s}: sRGB={v['median_srgb']} lin={v['median_lin']} HSV={v['median_hsv_deg_pct']}")

    print("\n=== WAVE 1 RETAIL SHAPE PROFILES (14 Unique LOD0 Meshes) ===")
    for name, filename, atlas_kind in WAVE1_SHAPES:
        path = os.path.join(mesh_dir, filename)
        pos, nrm, col, uv0, tris = parse_unity_mesh(path)
        classes = [classify_wave1_tri(atlas_kind, pos[t], col[t], uv0[t]) for t in tris]
        unique_idx = dedup_double_sided(tris, pos, classes)

        wood_idx = [i for i in unique_idx if classes[i] == "wood"]
        fol_idx = [i for i in unique_idx if classes[i] == "foliage"]
        dead_idx = [i for i in unique_idx if classes[i] == "dead_twig"]

        pmin = pos.min(axis=0)
        pmax = pos.max(axis=0)
        size = pmax - pmin

        skel = extract_wood_skeleton(pos, tris, wood_idx)
        fol = extract_foliage_profile(pos, nrm, tris, fol_idx, dead_idx, skel["trunk_spine"])

        profiles["shapes"][name] = {
            "atlas": atlas_kind,
            "retail_tris_raw": int(len(tris)),
            "retail_tris_unique": int(len(unique_idx)),
            "wood_tris": len(wood_idx),
            "foliage_tris": len(fol_idx),
            "dead_twig_tris": len(dead_idx),
            "aabb_min": [round(float(x), 3) for x in pmin],
            "aabb_max": [round(float(x), 3) for x in pmax],
            "aabb_size": [round(float(x), 3) for x in size],
            "skeleton": skel,
            "foliage": fol,
        }

        print(
            f"  {name:24s} | size=({size[0]:5.2f},{size[1]:5.2f},{size[2]:5.2f}) "
            f"| tris(w/f/d)={len(wood_idx):3d}/{len(fol_idx):3d}/{len(dead_idx):3d} "
            f"| folY=[{str(fol['foliage_y_min']):>5s}..{str(fol['foliage_y_max']):>5s}] "
            f"| area(f/d)={fol['total_foliage_area']:6.1f}/{fol['total_dead_area']:5.1f} "
            f"| droop={fol['median_droop_deg']:4.1f}deg "
            f"| limbs={len(skel['limb_paths'])} clusters={len(fol['foliage_clusters'])} deadSites={len(fol['dead_twig_sites'])}"
        )

    with open(args.out, "w", encoding="utf-8") as f:
        json.dump(profiles, f, indent=2)
    print(f"\nWrote {args.out}")


if __name__ == "__main__":
    main()
