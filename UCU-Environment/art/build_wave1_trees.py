"""
UCU-Environment: Profile-Driven 2-Submesh Wave 1 Forest Biome Tree Generator (Blender 5.3).
Covers Lowlands (Spring & Fall) + Tundra (Frozen) + Polar (Frozen) from art/retail_profiles_wave1.json.

Applies all Option A Highlands polish rules from day one:
  - Crown-base canopy-dome normal center (no dark lower-crown shadow bands).
  - Sleek downward-swept weeping conifer apex tips (no upward tulip tufts).
  - Zero green foliage added where retail has bare/dead trees (tallElm_shapeA, birch_polar_shapeA,
    deadWood_polar_shapeA/C, deadWood_shared_shapeB, deadWood_tundra_shapeB).
  - Root flares extending below Y=0 on all standing trees.

Outputs:
  - art/models/ucuMdlTree_<id>.fbx  (LOD0, LOD1, LOD2 children)
  - art/models/wave1_tree_stats.json
  - art/renders/wave1_lowlands_lineup.png
  - art/renders/wave1_tundra_polar_lineup.png

Usage:
  blender -b --python art/build_wave1_trees.py
"""
import json
import math
import os
import random
import sys
import bpy
from mathutils import Vector

SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, SCRIPT_DIR)
from build_highlands_trees import (
    TEX_DIR,
    MODEL_DIR,
    RENDER_DIR,
    u2b,
    TreeMeshBuilder,
    build_spine_points_from_profile,
    interp_spine,
    setup_cycles_render,
    aim_camera,
)

PROFILE_PATH = os.path.join(SCRIPT_DIR, "retail_profiles_wave1.json")

# All Wave 1 FBX specs (mapping cleanly to exact per-biome atlas quadrants!)
WAVE1_SPECS = [
    # --- Lowlands (Spring & Fall share these 6 FBX models) ---
    {"id": "shortAlder_lowland_shapeA", "profile": "shortAlder_shapeA",    "kind": "broadleaf",  "bark": "Lowland",    "atlas": "lowland_spring", "quad": 0, "seed": 7101},
    {"id": "shortAlder_lowland_shapeB", "profile": "shortAlder_shapeB",    "kind": "broadleaf",  "bark": "Lowland",    "atlas": "lowland_spring", "quad": 0, "seed": 7102},
    {"id": "shortYew_lowland_shapeA",   "profile": "shortYew_shapeA",      "kind": "broadleaf",  "bark": "Lowland",    "atlas": "lowland_spring", "quad": 2, "seed": 7103},
    {"id": "shortYew_lowland_shapeB",   "profile": "shortYew_shapeB",      "kind": "broadleaf",  "bark": "Lowland",    "atlas": "lowland_spring", "quad": 2, "seed": 7104},
    {"id": "tallElm_shapeA",            "profile": "tallElm_shapeA",       "kind": "bareTree",   "bark": "Lowland",    "atlas": "lowland_spring", "quad": 3, "seed": 7105},
    {"id": "tallElm_lowland_shapeB",    "profile": "tallElm_shapeB",       "kind": "archingElm", "bark": "Lowland",    "atlas": "lowland_spring", "quad": 1, "seed": 7106},

    # --- Tundra Frozen ---
    {"id": "shortAlder_tundra_shapeA",  "profile": "shortAlder_shapeA",    "kind": "broadleaf",  "bark": "Tundra",     "atlas": "tundra_frozen",  "quad": 1, "seed": 7201},
    {"id": "shortAlder_tundra_shapeB",  "profile": "shortAlder_shapeB",    "kind": "broadleaf",  "bark": "Tundra",     "atlas": "tundra_frozen",  "quad": 1, "seed": 7202},
    {"id": "tallElm_tundra_shapeB",     "profile": "tallElm_shapeB",       "kind": "archingElm", "bark": "Tundra",     "atlas": "tundra_frozen",  "quad": 2, "seed": 7203},
    {"id": "snowPine_tundra_shapeA",    "profile": "snowPine_shapeA",      "kind": "snowPine",   "bark": "Tundra",     "atlas": "tundra_frozen",  "quad": 0, "quad_alt": 0, "seed": 7204},
    {"id": "snowPine_tundra_shapeB",    "profile": "snowPine_shapeB",      "kind": "snowPine",   "bark": "Tundra",     "atlas": "tundra_frozen",  "quad": 0, "quad_alt": 0, "seed": 7205},
    {"id": "snowPine_tundra_shapeC",    "profile": "snowPine_shapeC",      "kind": "snowPine",   "bark": "Tundra",     "atlas": "tundra_frozen",  "quad": 0, "quad_alt": 0, "seed": 7206},
    {"id": "deadWood_tundra_shapeB",    "profile": "deadWood_tundra_shapeB","kind": "pineSnag",  "bark": "Tundra",     "atlas": "tundra_frozen",  "quad": 3, "seed": 7207},

    # --- Polar Frozen ---
    {"id": "snowPine_polar_shapeA",     "profile": "snowPine_shapeA",      "kind": "snowPine",   "bark": "PolarSnowy", "atlas": "polar_frozen",   "quad": 0, "quad_alt": 1, "seed": 7301},
    {"id": "snowPine_polar_shapeB",     "profile": "snowPine_shapeB",      "kind": "snowPine",   "bark": "PolarSnowy", "atlas": "polar_frozen",   "quad": 0, "quad_alt": 1, "seed": 7302},
    {"id": "snowPine_polar_shapeC",     "profile": "snowPine_shapeC",      "kind": "snowPine",   "bark": "PolarSnowy", "atlas": "polar_frozen",   "quad": 0, "quad_alt": 1, "seed": 7303},
    {"id": "birch_polar_shapeA",        "profile": "birch_polar_shapeA",   "kind": "bareBirch",  "bark": "PolarBirch", "atlas": "polar_frozen",   "quad": 2, "seed": 7304},
    {"id": "deadWood_polar_shapeA",     "profile": "deadWood_polar_shapeA","kind": "deadWood3D", "bark": "PolarSnowy", "atlas": None,             "quad": 0, "seed": 7305},
    {"id": "deadWood_shared_shapeB",    "profile": "deadWood_shared_shapeB","kind": "deadWood3D","bark": "Tundra",     "atlas": None,             "quad": 0, "seed": 7306},
    {"id": "deadWood_polar_shapeC",     "profile": "deadWood_polar_shapeC","kind": "deadWood3D", "bark": "PolarSnowy", "atlas": None,             "quad": 0, "seed": 7307},
]


def load_wave1_profiles():
    with open(PROFILE_PATH, "r", encoding="utf-8") as f:
        return json.load(f)


def build_broadleaf_or_yew(spec, profile, lod):
    """Profile-driven Alder / Yew: curved trunk + structural limbs + tight cluster foliage pads."""
    rng = random.Random(spec["seed"] + lod * 101)
    aabb = profile["aabb_size"]
    height = float(aabb[1])
    crown_r = max(float(aabb[0]), float(aabb[2])) * 0.5
    b = TreeMeshBuilder(height, crown_r)

    trunk_segs = [10, 7, 5][lod]
    trunk_steps = [12, 8, 5][lod]
    trunk_pts, trunk_rads = build_spine_points_from_profile(profile, trunk_steps, rng, lean_jitter=0.06, r_scale=0.88)
    clusters = profile["foliage"]["foliage_clusters"]
    fol_ymin = float(profile["foliage"]["foliage_y_min"])
    fol_ymax = float(profile["foliage"]["foliage_y_max"])
    # Tuck trunk top smoothly inside the bushy crown (no blunt cylinder stub poking out the top!)
    trunk_cap_z = max(fol_ymin + 1.0, fol_ymax - 1.8)
    if trunk_pts[-1].z > trunk_cap_z:
        tp_cap, tr_cap = interp_spine(trunk_pts, trunk_rads, trunk_cap_z)
        kept = [(p, r) for p, r in zip(trunk_pts, trunk_rads) if p.z < trunk_cap_z - 0.1]
        kept.append((tp_cap, min(tr_cap, 0.045)))
        trunk_pts = [p for p, _ in kept]
        trunk_rads = [r for _, r in kept]
    trunk_rads[-1] = min(trunk_rads[-1], 0.045)
    b.add_bark_tube(trunk_pts, trunk_rads, trunk_segs, root_flare=0.42, uv_v_scale=0.45, uv_u_tiles=1.15)

    # Crown-base lobe center so lower crown never shades dark!
    cb_p, _ = interp_spine(trunk_pts, trunk_rads, fol_ymin)
    crown_lobe = Vector((cb_p.x, cb_p.y, fol_ymin - 1.2))

    # Build 5-6 organic structural limbs reaching toward the farthest clusters in each azimuth sector
    sector_best = {}
    for cl in clusters:
        c = u2b(*cl["center"])
        if c.z < fol_ymin + 0.5:
            continue
        dx, dy = c.x - cb_p.x, c.y - cb_p.y
        dist = math.hypot(dx, dy)
        if dist < 1.1:
            continue
        sec = int(math.floor(((math.atan2(dy, dx) + math.pi) / math.tau) * 6)) % 6
        if sec not in sector_best or dist > sector_best[sec][0]:
            sector_best[sec] = (dist, c)

    limb_segs = [6, 5, 4][lod]
    limb_z_max = fol_ymax - 1.2
    for sec, (_, tip_c) in sorted(sector_best.items()):
        base_z = max(1.0, min(trunk_pts[-1].z - 0.5, tip_c.z - 2.0))
        sp, sr = interp_spine(trunk_pts, trunk_rads, base_z)
        end = sp.lerp(tip_c, 0.68)
        end.z = min(end.z, limb_z_max)
        mid = sp.lerp(end, 0.5) + Vector((rng.uniform(-0.22, 0.22), rng.uniform(-0.22, 0.22), 0.20))
        mid.z = min(mid.z, limb_z_max)
        r0 = max(0.050, min(sr * 0.70, 0.135))
        b.add_bark_tube([sp, mid, end], [r0, r0 * 0.55, 0.020], limb_segs, uv_v_scale=0.68)

    # Foliage pads strictly inside retail's measured clusters (filtering tiny isolated low shards)
    cluster_pts = [u2b(*cl["center"]) for cl in clusters]
    step_c = [1, 2, 4][lod]
    q = spec["quad"]
    for ci, cl in enumerate(clusters):
        if ci % step_c != 0:
            continue
        cen = cluster_pts[ci]
        # Skip tiny isolated bottom outlier fragments that would float off the trunk
        if cen.z < fol_ymin + 1.8 and float(cl.get("area", 10.0)) < 5.0:
            min_nb = min(((cen - other).length for j, other in enumerate(cluster_pts) if j != ci), default=99.0)
            if min_nb > 2.2:
                continue
        ex, ey, ez = float(cl["extents"][0]), float(cl["extents"][2]), float(cl["extents"][1])
        pad_r = max(0.82, min(2.35, max(ex, ey) * (0.94 if lod == 0 else (1.25 if lod == 1 else 1.55))))
        n_cards = [3, 2, 1][lod]
        is_yew = "shortYew" in spec["id"]
        for k in range(n_cards):
            ang = (math.tau * k) / max(1, n_cards) + ci * 1.1 + rng.uniform(-0.32, 0.32)
            pitch = math.radians(rng.uniform(-28.0, 32.0) if is_yew else rng.uniform(-16.0, 22.0))
            cdir = Vector((math.cos(ang) * math.cos(pitch), math.sin(ang) * math.cos(pitch), math.sin(pitch))).normalized()
            clen = pad_r * rng.uniform(1.12, 1.40)
            cwid = clen * rng.uniform(0.84, 1.00)
            orig = cen - cdir * (clen * 0.45) + Vector((0, 0, rng.uniform(-ez * 0.25, ez * 0.25)))
            b.add_curved_card(
                orig, cdir, Vector((0, 0, 1)), cwid, clen,
                quad_idx=q, lobe_center=crown_lobe,
                grid_u=2 if lod == 0 else 1, grid_v=2 if lod <= 1 else 1,
                droop=0.14, cup=0.18 if is_yew else 0.15,
                roll=rng.uniform(-0.55, 0.55) if is_yew else rng.uniform(-0.28, 0.28),
                dome_blend=0.75, flip_u=((ci + k) % 2 == 1),
            )
    return b.finalize_mesh(f"{spec['id']}_LOD{lod}")


def build_arching_elm(spec, profile, lod):
    """Profile-driven Tall Elm shapeB: stately clear trunk to ~5m, wide arching vase-shaped canopy above."""
    rng = random.Random(spec["seed"] + lod * 127)
    aabb = profile["aabb_size"]
    height = float(aabb[1])
    crown_r = max(float(aabb[0]), float(aabb[2])) * 0.5
    b = TreeMeshBuilder(height, crown_r)

    trunk_segs = [10, 7, 5][lod]
    trunk_steps = [14, 9, 6][lod]
    trunk_pts, trunk_rads = build_spine_points_from_profile(profile, trunk_steps, rng, lean_jitter=0.06, r_scale=0.95)
    clusters = profile["foliage"]["foliage_clusters"]
    fol_ymin = float(profile["foliage"]["foliage_y_min"])
    fol_ymax = float(profile["foliage"]["foliage_y_max"])
    # Trim trunk top cleanly inside the vase crown so no blunt trunk tip ever pokes through
    trunk_cap_z = fol_ymax - 2.4
    if trunk_pts[-1].z > trunk_cap_z:
        tp_cap, tr_cap = interp_spine(trunk_pts, trunk_rads, trunk_cap_z)
        kept = [(p, r) for p, r in zip(trunk_pts, trunk_rads) if p.z < trunk_cap_z - 0.1]
        kept.append((tp_cap, min(tr_cap, 0.08)))
        trunk_pts = [p for p, _ in kept]
        trunk_rads = [r for _, r in kept]
    b.add_bark_tube(trunk_pts, trunk_rads, trunk_segs, root_flare=0.52, uv_v_scale=0.42, uv_u_tiles=1.3)

    cb_p, _ = interp_spine(trunk_pts, trunk_rads, fol_ymin)
    crown_lobe = Vector((cb_p.x, cb_p.y, fol_ymin - 1.8))

    # Build 6-7 stately arching vase limbs fanning outward from 4.5..7.5m into the broad elm canopy
    sector_best = {}
    for cl in clusters:
        c = u2b(*cl["center"])
        dx, dy = c.x - cb_p.x, c.y - cb_p.y
        dist = math.hypot(dx, dy)
        if dist < 2.2:
            continue
        sec = int(math.floor(((math.atan2(dy, dx) + math.pi) / math.tau) * 7)) % 7
        if sec not in sector_best or dist > sector_best[sec][0]:
            sector_best[sec] = (dist, c)

    limb_segs = [7, 5, 4][lod]
    limb_z_max = fol_ymax - 1.5
    for sec, (_, tip_c) in sorted(sector_best.items()):
        base_z = max(4.2, min(trunk_pts[-1].z - 1.2, tip_c.z - 3.6))
        sp, sr = interp_spine(trunk_pts, trunk_rads, base_z)
        end = sp.lerp(tip_c, 0.74)
        end.z = min(end.z, limb_z_max)
        mid1 = sp.lerp(end, 0.38) + Vector((rng.uniform(-0.25, 0.25), rng.uniform(-0.25, 0.25), 0.65))
        mid2 = sp.lerp(end, 0.72) + Vector((rng.uniform(-0.25, 0.25), rng.uniform(-0.25, 0.25), 0.45))
        mid1.z = min(mid1.z, limb_z_max)
        mid2.z = min(mid2.z, limb_z_max)
        r0 = max(0.09, min(sr * 0.72, 0.22))
        b.add_bark_tube([sp, mid1, mid2, end], [r0, r0 * 0.72, r0 * 0.44, 0.032], limb_segs, uv_v_scale=0.58)
        if lod == 0:
            dir_l = (end - mid1).normalized()
            side = dir_l.cross(Vector((0, 0, 1)))
            side = side.normalized() if side.length > 0.05 else Vector((1, 0, 0))
            fend = mid1 + (dir_l * 0.60 + side * (0.58 * (1 if sec % 2 == 0 else -1)) + Vector((0, 0, 0.32))).normalized() * ((end - mid1).length * 0.58)
            fend.z = min(fend.z, limb_z_max)
            fmid = mid1.lerp(fend, 0.5) + Vector((0, 0, 0.22))
            fmid.z = min(fmid.z, limb_z_max)
            b.add_bark_tube([mid1, fmid, fend], [r0 * 0.54, r0 * 0.32, 0.022], 5, uv_v_scale=0.75)

    step_c = [1, 2, 4][lod]
    q = spec["quad"]
    for ci, cl in enumerate(clusters):
        if ci % step_c != 0:
            continue
        cen = u2b(*cl["center"])
        ex, ey, ez = float(cl["extents"][0]), float(cl["extents"][2]), float(cl["extents"][1])
        pad_r = max(1.05, min(2.85, max(ex, ey) * (0.94 if lod == 0 else (1.28 if lod == 1 else 1.60))))
        n_cards = [3, 2, 1][lod]
        for k in range(n_cards):
            ang = (math.tau * k) / max(1, n_cards) + ci * 1.15 + rng.uniform(-0.30, 0.30)
            # Graceful arching elm droop on outer canopy
            pitch = math.radians(rng.uniform(-34.0, 12.0))
            cdir = Vector((math.cos(ang) * math.cos(pitch), math.sin(ang) * math.cos(pitch), math.sin(pitch))).normalized()
            clen = pad_r * rng.uniform(1.12, 1.42)
            cwid = clen * rng.uniform(0.80, 0.98)
            orig = cen - cdir * (clen * 0.44) + Vector((0, 0, rng.uniform(-ez * 0.25, ez * 0.25)))
            b.add_curved_card(
                orig, cdir, Vector((0, 0, 1)), cwid, clen,
                quad_idx=q, lobe_center=crown_lobe,
                grid_u=2 if lod == 0 else 1, grid_v=2 if lod <= 1 else 1,
                droop=0.20, cup=0.15, roll=rng.uniform(-0.28, 0.28),
                dome_blend=0.76, flip_u=((ci + k) % 2 == 1),
            )
    return b.finalize_mesh(f"{spec['id']}_LOD{lod}")


def build_snow_pine(spec, profile, lod):
    """Broad snow-heavy weeping boreal spruce (Tundra & Polar), with crown-base normals & weeping apex."""
    rng = random.Random(spec["seed"] + lod * 139)
    aabb = profile["aabb_size"]
    height = float(aabb[1])
    crown_r = max(float(aabb[0]), float(aabb[2])) * 0.5
    b = TreeMeshBuilder(height, crown_r)

    trunk_segs = [10, 7, 5][lod]
    trunk_steps = [16, 10, 6][lod]
    trunk_pts, trunk_rads = build_spine_points_from_profile(profile, trunk_steps, rng, lean_jitter=0.04, r_scale=0.92)
    b.add_bark_tube(trunk_pts, trunk_rads, trunk_segs, root_flare=0.45, uv_v_scale=0.42, uv_u_tiles=1.2)

    bands = profile["foliage"]["height_bands"]
    fol_ymin = float(profile["foliage"]["foliage_y_min"])
    fol_ymax = float(profile["foliage"]["foliage_y_max"])
    med_droop = max(40.0, min(55.0, float(profile["foliage"]["median_droop_deg"])))

    band_by_y = {int(round(bd["y0"])): bd for bd in bands}
    tier_step = [1.05, 1.65, 2.55][lod]
    z_start = max(fol_ymin + 0.35, 1.2)
    z_top = fol_ymax
    cb_p, _ = interp_spine(trunk_pts, trunk_rads, z_start)
    # Option A polish: crown-base normal center -> evenly lit lower snow boughs!
    crown_lobe = Vector((cb_p.x, cb_p.y, z_start - 2.0))

    q_main = spec["quad"]
    q_alt = spec.get("quad_alt", q_main)

    z_cur = z_start
    tier_idx = 0
    while z_cur <= z_top - 0.65:
        bd = band_by_y.get(int(math.floor(z_cur)))
        if bd is None or float(bd["foliage_area"]) < 1.5:
            z_cur += tier_step * 0.75
            continue
        r_max = float(bd["foliage_max_r"])
        droop_deg = float(bd["droop_deg"]) if float(bd["droop_deg"]) > 20 else med_droop
        trunk_p, trunk_r = interp_spine(trunk_pts, trunk_rads, z_cur)
        frac_top = max(0.0, min(1.0, (z_top - z_cur) / max(1.0, z_top - z_start)))

        if lod == 0:
            n_boughs = max(4, min(7, int(round(4.0 + 3.0 * frac_top))))
        elif lod == 1:
            n_boughs = max(3, min(5, int(round(3.0 + 2.0 * frac_top))))
        else:
            n_boughs = 3 if frac_top > 0.35 else 2

        base_ang = tier_idx * 2.39996 + rng.uniform(-0.15, 0.15)
        nom_pitch_rad = -math.radians(max(26.0, min(54.0, droop_deg)))

        for k in range(n_boughs):
            ang = base_ang + (math.tau * k) / n_boughs + rng.uniform(-0.22, 0.22)
            dir_xy = Vector((math.cos(ang), math.sin(ang), 0.0))
            side_xy = Vector((-dir_xy.y, dir_xy.x, 0.0))

            # Preserve full broad retail snowPine skirt width (adapt droop angle near ground instead of chopping reach!)
            horiz_reach = max(0.95, r_max * rng.uniform(0.82, 0.96))
            max_drop = max(0.65, z_cur - (fol_ymin - 0.15))
            pitch_rad = nom_pitch_rad
            req_drop = horiz_reach * math.tan(abs(pitch_rad))
            if req_drop > max_drop:
                pitch_rad = -math.atan2(max_drop, horiz_reach)
            sloped_len = math.hypot(horiz_reach, horiz_reach * math.tan(abs(pitch_rad)))
            sloped_len = max(1.05, min(7.8, sloped_len))

            bough_dir = (dir_xy * math.cos(pitch_rad) + Vector((0, 0, math.sin(pitch_rad)))).normalized()
            orig = trunk_p + dir_xy * (trunk_r * 0.45)

            if lod == 0 and frac_top > 0.22 and k % 2 == 0 and horiz_reach > 1.8:
                st_len = horiz_reach * 0.50
                st_end = orig + (dir_xy * math.cos(pitch_rad) + Vector((0, 0, math.sin(pitch_rad)))).normalized() * st_len
                st_r = max(0.028, min(trunk_r * 0.36, 0.068))
                b.add_bark_tube([orig, orig.lerp(st_end, 0.5) + Vector((0, 0, 0.05)), st_end],
                                [st_r, st_r * 0.60, 0.014], 5, uv_v_scale=0.85)

            q_use = q_main if (k % 2 == 0) else q_alt
            card_w = sloped_len * rng.uniform(0.46, 0.62)
            b.add_curved_card(
                orig, bough_dir, Vector((0, 0, 1)), card_w, sloped_len,
                quad_idx=q_use, lobe_center=crown_lobe,
                grid_u=2 if lod == 0 else 1, grid_v=2 if lod <= 1 else 1,
                droop=0.22, cup=0.15, roll=rng.uniform(-0.20, 0.20),
                dome_blend=0.72, flip_u=(k % 2 == 1),
            )
            if lod == 0 and sloped_len > 2.3:
                tilt_sgn = 1.0 if ((tier_idx + k) % 2 == 0) else -1.0
                s_dir = (bough_dir + side_xy * (0.28 * tilt_sgn) + Vector((0, 0, 0.10))).normalized()
                b.add_curved_card(
                    orig + bough_dir * (sloped_len * 0.14), s_dir, Vector((0, 0, 1)),
                    card_w * 0.80, sloped_len * 0.82,
                    quad_idx=q_alt, lobe_center=crown_lobe,
                    grid_u=1, grid_v=2, droop=0.18, cup=0.14, roll=tilt_sgn * 0.44,
                    dome_blend=0.74, flip_u=(k % 2 == 0),
                )

        z_cur += tier_step
        tier_idx += 1

    # Option A polish: sleek downward-swept weeping snow-pine apex tip!
    for at_idx, (az, n_ap, alen_base, pitch_deg, w_ratio) in enumerate([
        (z_top - 0.15, [4, 3, 2][lod], 1.15, -64.0, 0.42),
        (z_top - 1.05, [5, 3, 2][lod], 1.65, -56.0, 0.48),
    ]):
        if az < z_start + 0.5:
            continue
        ap_p, ap_r = interp_spine(trunk_pts, trunk_rads, az)
        pitch_rad = math.radians(pitch_deg)
        for k in range(n_ap):
            ang = (math.tau * k) / n_ap + at_idx * 0.65 + rng.uniform(-0.18, 0.18)
            dir_xy = Vector((math.cos(ang), math.sin(ang), 0.0))
            adir = (dir_xy * math.cos(pitch_rad) + Vector((0, 0, math.sin(pitch_rad)))).normalized()
            orig = ap_p + dir_xy * (ap_r * 0.35)
            alen = alen_base * rng.uniform(0.90, 1.12)
            b.add_curved_card(
                orig, adir, Vector((0, 0, 1)), alen * w_ratio, alen,
                quad_idx=q_alt, lobe_center=crown_lobe,
                grid_u=1, grid_v=2 if lod == 0 else 1,
                droop=0.14, cup=0.14, roll=rng.uniform(-0.16, 0.16),
                dome_blend=0.72, flip_u=(k % 2 == 1),
            )
    return b.finalize_mesh(f"{spec['id']}_LOD{lod}")


def build_bare_tree_or_birch(spec, profile, lod, is_birch=False):
    """Bare weathered Elm (tallElm_shapeA) or Frosted Polar Birch (birch_polar_shapeA) — ZERO leaves!"""
    rng = random.Random(spec["seed"] + lod * 163)
    aabb = profile["aabb_size"]
    height = float(aabb[1])
    crown_r = max(float(aabb[0]), float(aabb[2])) * 0.5
    b = TreeMeshBuilder(height, crown_r)

    trunk_segs = [10, 7, 5][lod]
    trunk_steps = [14, 9, 6][lod]
    trunk_pts, trunk_rads = build_spine_points_from_profile(
        profile, trunk_steps, rng, lean_jitter=0.08 if is_birch else 0.06, r_scale=0.84 if is_birch else 0.92
    )
    b.add_bark_tube(trunk_pts, trunk_rads, trunk_segs, root_flare=0.45, uv_v_scale=0.48, uv_u_tiles=1.1)

    limb_segs = [7, 5, 4][lod]
    # Trace any explicit retail wood limbs first
    for lp in profile["skeleton"]["limb_paths"]:
        p0, p1, p2 = [u2b(*pt) for pt in lp["pts"]]
        sp0, sr0 = interp_spine(trunk_pts, trunk_rads, p0.z)
        r0 = max(0.07, min(sr0 * 0.78, float(lp["r_base"]) * 1.4))
        b.add_bark_tube([sp0, p1, p2], [r0, r0 * 0.58, max(0.02, r0 * 0.25)], limb_segs, uv_v_scale=0.65)

    # Spread 3D bare forked branches + fine bare twig cards (Q3 or Birch Q2) strictly at retail dead_twig_sites!
    dead_sites = profile["foliage"]["dead_twig_sites"]
    step_d = [2 if is_birch else 1, 3 if is_birch else 2, 5 if is_birch else 3][lod]
    q = spec["quad"]
    for di, ds in enumerate(dead_sites):
        if di % step_d != 0:
            continue
        target = u2b(*ds["center"])
        base_z = max(2.2, min(trunk_pts[-1].z - 0.2, target.z - rng.uniform(1.4, 2.8)))
        sp, sr = interp_spine(trunk_pts, trunk_rads, base_z)
        dvec = target - sp
        if dvec.length < 0.4:
            continue
        dir_xy = Vector((dvec.x, dvec.y, 0.0))
        if dir_xy.length > 0.05:
            dir_xy.normalize()
        reach = max(1.6, min(5.6, float(ds["max_r"]) * 0.80))
        end = Vector((sp.x + dir_xy.x * reach, sp.y + dir_xy.y * reach, max(target.z, sp.z + 0.7)))
        side = Vector((-dir_xy.y, dir_xy.x, 0.0))
        p1 = sp.lerp(end, 0.36) + side * rng.uniform(-0.28, 0.28) + Vector((0, 0, rng.uniform(0.15, 0.45)))
        p2 = sp.lerp(end, 0.72) + side * rng.uniform(-0.24, 0.24) + Vector((0, 0, rng.uniform(0.15, 0.40)))
        r0 = max(0.038, min(sr * 0.65, 0.13 if not is_birch else 0.085))
        b.add_bark_tube([sp, p1, p2, end], [r0, r0 * 0.62, r0 * 0.34, 0.014], max(4, limb_segs - 1), uv_v_scale=0.72)

        n_cards = [2, 1, 1][lod]
        for ci in range(n_cards):
            ang_off = (ci - 0.5 * (n_cards - 1)) * 0.60 + rng.uniform(-0.14, 0.14)
            ca, sa = math.cos(ang_off), math.sin(ang_off)
            ld = (end - p2).normalized()
            cdir = Vector((ld.x * ca - ld.y * sa, ld.x * sa + ld.y * ca, max(0.06, ld.z))).normalized()
            clen = rng.uniform(1.55, 2.35) * (1.0 if lod == 0 else 1.25)
            cwid = clen * rng.uniform(0.68, 0.86)
            b.add_curved_card(
                p2.lerp(end, 0.50), cdir, Vector((0, 0, 1)), cwid, clen,
                quad_idx=q, lobe_center=trunk_pts[-1],
                grid_u=1, grid_v=2 if lod == 0 else 1,
                droop=0.14 if is_birch else 0.10, cup=0.08, roll=rng.uniform(-0.35, 0.35),
                dome_blend=0.35, flip_u=(ci % 2 == 1), is_dead_twig=True,
            )
    return b.finalize_mesh(f"{spec['id']}_LOD{lod}")


def build_pine_snag(spec, profile, lod):
    """Tall bare Tundra conifer snag (deadWood_tundra_shapeB) — ZERO green needles!"""
    rng = random.Random(spec["seed"] + lod * 181)
    aabb = profile["aabb_size"]
    b = TreeMeshBuilder(float(aabb[1]), max(float(aabb[0]), float(aabb[2])) * 0.5)

    trunk_segs = [10, 7, 5][lod]
    trunk_steps = [16, 10, 6][lod]
    trunk_pts, trunk_rads = build_spine_points_from_profile(profile, trunk_steps, rng, lean_jitter=0.05, r_scale=0.90)
    b.add_bark_tube(trunk_pts, trunk_rads, trunk_segs, root_flare=0.45, uv_v_scale=0.45, uv_u_tiles=1.2)

    limb_segs = [6, 4, 4][lod]
    q = spec["quad"]
    for di, ds in enumerate(profile["foliage"]["dead_twig_sites"]):
        if lod == 2 and (di % 2 == 1):
            continue
        z_d = float(ds["y"])
        trunk_p, trunk_r = interp_spine(trunk_pts, trunk_rads, z_d)
        target_b = u2b(*ds["center"])
        dir_xy = Vector((target_b.x - trunk_p.x, target_b.y - trunk_p.y, 0.0))
        if dir_xy.length < 0.05:
            ang = rng.uniform(0, math.tau)
            dir_xy = Vector((math.cos(ang), math.sin(ang), 0.0))
        else:
            dir_xy.normalize()
        reach = max(1.1, min(3.2, float(ds["max_r"]) * 0.85))
        br_len = reach * 0.68
        p0 = trunk_p + dir_xy * (trunk_r * 0.6)
        side_xy = Vector((-dir_xy.y, dir_xy.x, 0.0))
        p1 = p0 + dir_xy * (br_len * 0.52) + side_xy * rng.uniform(-0.18, 0.18) + Vector((0, 0, -br_len * 0.14))
        p2 = p0 + dir_xy * br_len + side_xy * rng.uniform(-0.25, 0.25) + Vector((0, 0, -br_len * 0.24))
        r0 = max(0.030, min(trunk_r * 0.42, 0.068))
        b.add_bark_tube([p0, p1, p2], [r0, r0 * 0.56, 0.014], limb_segs, uv_v_scale=0.8)
        for ci in range([2, 1, 1][lod]):
            yaw = (ci - 0.5) * 0.52 + rng.uniform(-0.12, 0.12)
            ca, sa = math.cos(yaw), math.sin(yaw)
            cdir = Vector((dir_xy.x * ca - dir_xy.y * sa, dir_xy.x * sa + dir_xy.y * ca, -0.22)).normalized()
            clen = reach * rng.uniform(0.68, 0.88)
            b.add_curved_card(
                p0.lerp(p1, 0.45 + 0.35 * ci), cdir, Vector((0, 0, 1)), clen * 0.65, clen,
                quad_idx=q, lobe_center=trunk_p,
                grid_u=1, grid_v=2 if lod == 0 else 1,
                droop=0.18, cup=0.06, roll=rng.uniform(-0.25, 0.25),
                dome_blend=0.35, flip_u=(ci % 2 == 1), is_dead_twig=True,
            )
    return b.finalize_mesh(f"{spec['id']}_LOD{lod}")


def build_deadwood_3d(spec, profile, lod):
    """Pure 3D weathered gnarled deadwood (1 submesh opaque bark, ZERO foliage cards!)."""
    rng = random.Random(spec["seed"] + lod * 197)
    aabb = profile["aabb_size"]
    b = TreeMeshBuilder(float(aabb[1]), max(float(aabb[0]), float(aabb[2])) * 0.5)

    trunk_segs = [10, 7, 5][lod]
    trunk_steps = [14, 9, 6][lod]
    trunk_pts, trunk_rads = build_spine_points_from_profile(profile, trunk_steps, rng, lean_jitter=0.09, r_scale=0.92)
    b.add_bark_tube(trunk_pts, trunk_rads, trunk_segs, root_flare=0.52, uv_v_scale=0.45, uv_u_tiles=1.2)

    limb_segs = [7, 5, 4][lod]
    # Build thickest structural forks first so secondary branches anchor cleanly to the nearest fork (no cross-bar spikes!)
    wood_nodes = list(zip(trunk_pts, trunk_rads))
    built_tips = []
    limbs_sorted = sorted(profile["skeleton"]["limb_paths"], key=lambda lp: -float(lp["r_base"]))
    for li, lp in enumerate(limbs_sorted):
        if lod == 2 and li > 3:
            continue
        p0, p1, p2 = [u2b(*pt) for pt in lp["pts"]]
        # Skip duplicate tips sitting right on top of an already-built limb
        if any((p2 - bt).length < 1.1 for bt in built_tips):
            continue
        # Attach to the closest existing wood node below/near p1 (trunk OR major fork!)
        cands = [(n, r) for (n, r) in wood_nodes if n.z <= max(p1.z, p2.z) + 0.4]
        if not cands:
            cands = wood_nodes
        attach_p, attach_r = min(cands, key=lambda nr: (nr[0] - p1).length)
        # Skip stray bridge limbs whose endpoint is already right next to the attachment
        if (p2 - attach_p).length < 0.85:
            continue
        r0 = max(0.055, min(attach_r * 0.86, float(lp["r_base"]) * 1.15))
        r2 = max(0.018, r0 * 0.25)
        # Smooth organic curve from attach_p through a gentle midpoint to p2
        mid = attach_p.lerp(p2, 0.5)
        if (p1 - attach_p).length < (p2 - attach_p).length * 0.95:
            mid = mid.lerp(p1, 0.55)
        cpts, crads = [], []
        for si in range(5):
            t = si / 4.0
            pt = ((1 - t) ** 2) * attach_p + 2 * (1 - t) * t * mid + (t ** 2) * p2
            if 0 < si < 4:
                pt += Vector((rng.uniform(-0.10, 0.10), rng.uniform(-0.10, 0.10), rng.uniform(-0.06, 0.08)))
            cpts.append(pt)
            crads.append(r0 * (1 - t) + r2 * t)
        b.add_bark_tube(cpts, crads, limb_segs, uv_v_scale=0.65)
        built_tips.append(p2)
        for wp, wr in zip(cpts[1:], crads[1:]):
            wood_nodes.append((wp, wr))
        if lod <= 1 and (p2 - attach_p).length > 1.8:
            # Gnarled broken sub-fork
            orig = cpts[2]
            ld = (cpts[-1] - cpts[1]).normalized()
            side = ld.cross(Vector((0, 0, 1)))
            side = side.normalized() if side.length > 0.05 else Vector((1, 0, 0))
            sgn = 1.0 if (li % 2 == 0) else -1.0
            fdir = (ld * 0.62 + side * (0.65 * sgn) + Vector((0, 0, rng.uniform(0.18, 0.45)))).normalized()
            flen = min(2.4, (p2 - attach_p).length * rng.uniform(0.32, 0.48))
            fmid = orig + fdir * (flen * 0.5) + Vector((0, 0, 0.12))
            fend = orig + fdir * flen
            b.add_bark_tube([orig, fmid, fend], [crads[2] * 0.70, crads[2] * 0.38, 0.015], max(4, limb_segs - 2), uv_v_scale=0.8)
    return b.finalize_mesh(f"{spec['id']}_LOD{lod}")


def build_wave1_lod(spec, profiles, lod):
    prof = profiles["shapes"][spec["profile"]]
    kind = spec["kind"]
    if kind == "broadleaf":
        return build_broadleaf_or_yew(spec, prof, lod)
    elif kind == "archingElm":
        return build_arching_elm(spec, prof, lod)
    elif kind == "snowPine":
        return build_snow_pine(spec, prof, lod)
    elif kind == "bareTree":
        return build_bare_tree_or_birch(spec, prof, lod, is_birch=False)
    elif kind == "bareBirch":
        return build_bare_tree_or_birch(spec, prof, lod, is_birch=True)
    elif kind == "pineSnag":
        return build_pine_snag(spec, prof, lod)
    elif kind == "deadWood3D":
        return build_deadwood_3d(spec, prof, lod)
    raise ValueError(kind)


def export_wave1_models(profiles):
    os.makedirs(MODEL_DIR, exist_ok=True)
    stats = {}
    for spec in WAVE1_SPECS:
        bpy.ops.wm.read_factory_settings(use_empty=True)
        scene = bpy.context.scene
        mat_bark = bpy.data.materials.new(f"ucuMatTree_bark{spec['bark']}")
        mat_fol = bpy.data.materials.new(f"ucuMatTree_{spec['atlas']}") if spec["atlas"] else None

        root = bpy.data.objects.new(f"ucuMdlTree_{spec['id']}", None)
        scene.collection.objects.link(root)

        lod_stats = {}
        objs_to_select = [root]
        for lod in (0, 1, 2):
            me = build_wave1_lod(spec, profiles, lod)
            me.materials.append(mat_bark)
            if mat_fol is not None:
                me.materials.append(mat_fol)
            obj = bpy.data.objects.new(f"LOD{lod}", me)
            obj.parent = root
            scene.collection.objects.link(obj)
            objs_to_select.append(obj)

            xs, ys, zs = [v.co.x for v in me.vertices], [v.co.y for v in me.vertices], [v.co.z for v in me.vertices]
            bt = sum(1 for p in me.polygons if p.material_index == 0)
            ft = sum(1 for p in me.polygons if p.material_index == 1)
            lod_stats[f"LOD{lod}"] = {
                "verts": len(me.vertices),
                "tris": len(me.polygons),
                "bark_tris": bt,
                "foliage_tris": ft,
                "unity_size": [round(max(xs) - min(xs), 2), round(max(zs) - min(zs), 2), round(max(ys) - min(ys), 2)],
                "unity_minY": round(min(zs), 2),
                "unity_maxY": round(max(zs), 2),
            }

        bpy.ops.object.select_all(action="DESELECT")
        for o in objs_to_select:
            o.select_set(True)
        bpy.context.view_layer.objects.active = root

        fbx_path = os.path.join(MODEL_DIR, f"ucuMdlTree_{spec['id']}.fbx")
        bpy.ops.export_scene.fbx(
            filepath=fbx_path, use_selection=True, apply_unit_scale=True,
            apply_scale_options="FBX_SCALE_ALL", axis_forward="-Z", axis_up="Y",
            bake_space_transform=True, mesh_smooth_type="FACE", use_mesh_modifiers=True,
            use_tspace=True, colors_type="SRGB", add_leaf_bones=False,
        )
        stats[spec["id"]] = lod_stats
        s0, s1, s2 = lod_stats["LOD0"], lod_stats["LOD1"], lod_stats["LOD2"]
        rsz = [round(x, 2) for x in profiles["shapes"][spec["profile"]]["aabb_size"]]
        print(
            f"Exported {spec['id']:28s} | LOD0={s0['tris']:4d} ({s0['bark_tris']:4d}+{s0['foliage_tris']:4d}) "
            f"LOD1={s1['tris']:4d} LOD2={s2['tris']:3d} | new={s0['unity_size']} vs retail={rsz}"
        )

    out_stats = os.path.join(MODEL_DIR, "wave1_tree_stats.json")
    with open(out_stats, "w", encoding="utf-8") as f:
        json.dump(stats, f, indent=2)
    print(f"Wrote stats: {out_stats}")
    return stats


def make_wave1_preview_materials():
    mats = {}
    for bark in ("Lowland", "Tundra", "PolarSnowy", "PolarBirch"):
        mat = bpy.data.materials.new(f"MatBark_{bark}")
        mat.use_nodes = True
        nt = mat.node_tree
        nt.nodes.clear()
        out = nt.nodes.new("ShaderNodeOutputMaterial")
        bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
        bsdf.inputs["Roughness"].default_value = 0.85
        nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])
        alb = nt.nodes.new("ShaderNodeTexImage")
        alb.image = bpy.data.images.load(os.path.join(TEX_DIR, f"ucuTxrTree_bark{bark}_alb.png"), check_existing=True)
        nt.links.new(alb.outputs["Color"], bsdf.inputs["Base Color"])
        nrm_t = nt.nodes.new("ShaderNodeTexImage")
        nrm_t.image = bpy.data.images.load(os.path.join(TEX_DIR, f"ucuTxrTree_bark{bark}_nrm.png"), check_existing=True)
        nrm_t.image.colorspace_settings.name = "Non-Color"
        nmap = nt.nodes.new("ShaderNodeNormalMap")
        nmap.inputs["Strength"].default_value = 0.85
        nt.links.new(nrm_t.outputs["Color"], nmap.inputs["Color"])
        nt.links.new(nmap.outputs["Normal"], bsdf.inputs["Normal"])
        mats[f"bark_{bark}"] = mat

    for atlas in ("lowland_spring", "lowland_fall", "tundra_frozen", "polar_frozen"):
        mat = bpy.data.materials.new(f"MatFol_{atlas}")
        mat.use_nodes = True
        nt = mat.node_tree
        nt.nodes.clear()
        out = nt.nodes.new("ShaderNodeOutputMaterial")
        bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
        bsdf.inputs["Roughness"].default_value = 0.72
        nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])
        alb = nt.nodes.new("ShaderNodeTexImage")
        alb.image = bpy.data.images.load(os.path.join(TEX_DIR, f"ucuTxrTree_{atlas}_alb.png"), check_existing=True)
        nt.links.new(alb.outputs["Color"], bsdf.inputs["Base Color"])
        gt = nt.nodes.new("ShaderNodeMath")
        gt.operation = "GREATER_THAN"
        gt.inputs[1].default_value = 0.40
        nt.links.new(alb.outputs["Alpha"], gt.inputs[0])
        nt.links.new(gt.outputs["Value"], bsdf.inputs["Alpha"])
        nrm_t = nt.nodes.new("ShaderNodeTexImage")
        nrm_t.image = bpy.data.images.load(os.path.join(TEX_DIR, f"ucuTxrTree_{atlas}_nrm.png"), check_existing=True)
        nrm_t.image.colorspace_settings.name = "Non-Color"
        nmap = nt.nodes.new("ShaderNodeNormalMap")
        nmap.inputs["Strength"].default_value = 0.75
        nt.links.new(nrm_t.outputs["Color"], nmap.inputs["Color"])
        nt.links.new(nmap.outputs["Normal"], bsdf.inputs["Normal"])
        mats[f"fol_{atlas}"] = mat
    return mats


def render_wave1_previews(profiles):
    os.makedirs(RENDER_DIR, exist_ok=True)
    spec_map = {s["id"]: s for s in WAVE1_SPECS}

    # 1. Lowlands Lineup (Spring front row, Fall back row)
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    setup_cycles_render(scene, 1920, 1080, samples=40)
    mats = make_wave1_preview_materials()
    low_items = [
        ("shortAlder_lowland_shapeA", -30.0),
        ("shortAlder_lowland_shapeB", -18.5),
        ("shortYew_lowland_shapeA",    -8.0),
        ("shortYew_lowland_shapeB",     2.5),
        ("tallElm_shapeA",             14.5),
        ("tallElm_lowland_shapeB",     28.5),
    ]
    for atlas, y_pos in [("lowland_spring", -9.0), ("lowland_fall", 11.0)]:
        for sid, x_pos in low_items:
            sp = spec_map[sid]
            me = build_wave1_lod(sp, profiles, 0)
            me.materials.append(mats[f"bark_{sp['bark']}"])
            me.materials.append(mats[f"fol_{atlas}"])
            o = bpy.data.objects.new(f"{sid}_{atlas}", me)
            o.location = (x_pos, y_pos, 0.0)
            scene.collection.objects.link(o)
    cam_d = bpy.data.cameras.new("Cam")
    cam_o = bpy.data.objects.new("Cam", cam_d)
    scene.collection.objects.link(cam_o)
    scene.camera = cam_o
    aim_camera(cam_o, loc=(0.0, -72.0, 56.0), target=(0.0, 1.0, 6.5), lens=32.0)
    p1 = os.path.join(RENDER_DIR, "wave1_lowlands_lineup.png")
    scene.render.filepath = p1
    bpy.ops.render.render(write_still=True)
    print(f"Rendered Lowlands lineup: {p1}")

    # 2. Tundra (front row) + Polar (back row) Lineup on snow-dusted ground
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    setup_cycles_render(scene, 1920, 1080, samples=40)
    # Tint ground pale snow-tundra so snow pines and frosted birches read naturally
    gmat = bpy.data.materials.get("HighlandGround")
    if gmat:
        gmat.node_tree.nodes.get("Principled BSDF").inputs["Base Color"].default_value = (0.48, 0.51, 0.54, 1.0)
    mats = make_wave1_preview_materials()
    tundra_row = [
        ("snowPine_tundra_shapeA",   -32.0, "tundra_frozen", "Tundra"),
        ("snowPine_tundra_shapeC",   -19.5, "tundra_frozen", "Tundra"),
        ("shortAlder_tundra_shapeA",  -8.0, "tundra_frozen", "Tundra"),
        ("tallElm_tundra_shapeB",      6.5, "tundra_frozen", "Tundra"),
        ("deadWood_shared_shapeB",    19.5, None,            "Tundra"),
        ("deadWood_tundra_shapeB",    29.0, "tundra_frozen", "Tundra"),
    ]
    polar_row = [
        ("snowPine_polar_shapeA",    -32.0, "polar_frozen",  "PolarSnowy"),
        ("snowPine_polar_shapeB",    -18.5, "polar_frozen",  "PolarSnowy"),
        ("snowPine_polar_shapeC",     -6.0, "polar_frozen",  "PolarSnowy"),
        ("birch_polar_shapeA",         6.5, "polar_frozen",  "PolarBirch"),
        ("deadWood_polar_shapeA",     17.0, None,            "PolarSnowy"),
        ("deadWood_polar_shapeC",     28.0, None,            "PolarSnowy"),
    ]
    for row_items, y_pos in [(tundra_row, -10.0), (polar_row, 12.0)]:
        for sid, x_pos, atlas, bark in row_items:
            sp = spec_map[sid]
            me = build_wave1_lod(sp, profiles, 0)
            me.materials.append(mats[f"bark_{bark}"])
            if atlas:
                me.materials.append(mats[f"fol_{atlas}"])
            o = bpy.data.objects.new(f"{sid}_prev", me)
            o.location = (x_pos, y_pos, 0.0)
            scene.collection.objects.link(o)
    cam_d = bpy.data.cameras.new("Cam")
    cam_o = bpy.data.objects.new("Cam", cam_d)
    scene.collection.objects.link(cam_o)
    scene.camera = cam_o
    aim_camera(cam_o, loc=(0.0, -76.0, 58.0), target=(0.0, 1.0, 7.5), lens=32.0)
    p2 = os.path.join(RENDER_DIR, "wave1_tundra_polar_lineup.png")
    scene.render.filepath = p2
    bpy.ops.render.render(write_still=True)
    print(f"Rendered Tundra/Polar lineup: {p2}")


if __name__ == "__main__":
    profiles = load_wave1_profiles()
    if "--render-only" not in sys.argv:
        export_wave1_models(profiles)
    if "--no-render" not in sys.argv:
        render_wave1_previews(profiles)
    print("Wave 1 tree generation complete.")
