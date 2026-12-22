"""
UCU-Environment: Profile-Driven Multi-LOD Blender 5.3 Generator for Wave 2 Biomes
(Jungle Tropical + Desert Parched + Badlands Parched — all 20 remaining retail prefabs).

Brings UCU-Environment to 74/74 (100%) coverage of all retail envPrfTree_* prefabs:
  - Jungle (4 FBXs):   shortficus A, tallficus A, shortPalm A, tallPalm B
  - Desert (10 FBXs):  bluePaloVerde A (bare) / B / C (gold bloom),
                       ironWood A / B / C (1-submesh 3D deadwood),
                       utahJuniper A / B / C (olive) / D (sage)
  - Badlands (6 FBXs): largeDead A / B (1-submesh pale 3D deadwood),
                       smallDead A / B (1-submesh dark 3D deadwood),
                       smallDead C / D (3D deadwood + bare dead-twig webs, ZERO leaves)

Outputs:
  - art/models/ucuMdlTree_<spec>.fbx (20 FBXs, LOD0/LOD1/LOD2)
  - art/models/wave2_tree_stats.json
  - art/renders/wave2_jungle_lineup.png
  - art/renders/wave2_desert_badlands_lineup.png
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
    MODEL_DIR,
    TEX_DIR,
    RENDER_DIR,
    u2b,
    TreeMeshBuilder,
    build_spine_points_from_profile,
    interp_spine,
)

PROFILE_PATH = os.path.join(SCRIPT_DIR, "retail_profiles_wave2.json")

WAVE2_SPECS = [
    # Jungle (4)
    {"id": "shortficus_jungle_shapeA",    "profile": "shortficus_jungle_shapeA",    "kind": "ficus",          "bark": "JungleFicus",     "atlas": "jungle_tropical",  "quad": 0, "seed": 8101},
    {"id": "tallficus_jungle_shapeA",     "profile": "tallficus_jungle_shapeA",     "kind": "ficus",          "bark": "JungleFicus",     "atlas": "jungle_tropical",  "quad": 0, "seed": 8102, "has_base_tuft": True},
    {"id": "shortPalm_jungle_shapeA",     "profile": "shortPalm_jungle_shapeA",     "kind": "palm",           "bark": "JunglePalm",      "atlas": "jungle_tropical",  "quad": 1, "seed": 8103, "two_tier": False},
    {"id": "tallPalm_jungle_shapeB",      "profile": "tallPalm_jungle_shapeB",      "kind": "palm",           "bark": "JunglePalm",      "atlas": "jungle_tropical",  "quad": 2, "seed": 8104, "two_tier": True},
    # Desert (10)
    {"id": "bluePaloVerde_desert_shapeA", "profile": "bluePaloVerde_desert_shapeA", "kind": "bareTree",       "bark": "DesertPaloVerde", "atlas": "desert_parched",   "quad": 3, "seed": 8201},
    {"id": "bluePaloVerde_desert_shapeB", "profile": "bluePaloVerde_desert_shapeB", "kind": "paloVerdeBloom", "bark": "DesertPaloVerde", "atlas": "desert_parched",   "quad": 0, "seed": 8202},
    {"id": "bluePaloVerde_desert_shapeC", "profile": "bluePaloVerde_desert_shapeC", "kind": "paloVerdeBloom", "bark": "DesertPaloVerde", "atlas": "desert_parched",   "quad": 0, "seed": 8203},
    {"id": "ironWood_desert_shapeA",      "profile": "ironWood_desert_shapeA",      "kind": "deadWood3D",     "bark": "DesertFurrow",    "atlas": None,               "quad": 0, "seed": 8204},
    {"id": "ironWood_desert_shapeB",      "profile": "ironWood_desert_shapeB",      "kind": "deadWood3D",     "bark": "DesertFurrow",    "atlas": None,               "quad": 0, "seed": 8205},
    {"id": "ironWood_desert_shapeC",      "profile": "ironWood_desert_shapeC",      "kind": "deadWood3D",     "bark": "DesertFurrow",    "atlas": None,               "quad": 0, "seed": 8206},
    {"id": "utahJuniper_desert_shapeA",   "profile": "utahJuniper_desert_shapeA",   "kind": "juniper",        "bark": "DesertSmooth",    "atlas": "desert_parched",   "quad": 1, "seed": 8207},
    {"id": "utahJuniper_desert_shapeB",   "profile": "utahJuniper_desert_shapeB",   "kind": "juniper",        "bark": "DesertSmooth",    "atlas": "desert_parched",   "quad": 1, "seed": 8208},
    {"id": "utahJuniper_desert_shapeC",   "profile": "utahJuniper_desert_shapeC",   "kind": "juniper",        "bark": "DesertSmooth",    "atlas": "desert_parched",   "quad": 1, "seed": 8209},
    {"id": "utahJuniper_desert_shapeD",   "profile": "utahJuniper_desert_shapeD",   "kind": "juniper",        "bark": "DesertSmooth",    "atlas": "desert_parched",   "quad": 2, "seed": 8210},
    # Badlands (6)
    {"id": "largeDead_badlands_shapeA",   "profile": "largeDead_badlands_shapeA",   "kind": "deadWood3D",     "bark": "BadlandsPale",    "atlas": None,               "quad": 0, "seed": 8301},
    {"id": "largeDead_badlands_shapeB",   "profile": "largeDead_badlands_shapeB",   "kind": "deadWood3D",     "bark": "BadlandsPale",    "atlas": None,               "quad": 0, "seed": 8302},
    {"id": "smallDead_badlands_shapeA",   "profile": "smallDead_badlands_shapeA",   "kind": "deadWood3D",     "bark": "BadlandsDark",    "atlas": None,               "quad": 0, "seed": 8303},
    {"id": "smallDead_badlands_shapeB",   "profile": "smallDead_badlands_shapeB",   "kind": "deadWood3D",     "bark": "BadlandsDark",    "atlas": None,               "quad": 0, "seed": 8304},
    {"id": "smallDead_badlands_shapeC",   "profile": "smallDead_badlands_shapeC",   "kind": "badlandsWeb",    "bark": "BadlandsDark",    "atlas": "badlands_parched", "quad": 0, "seed": 8305},
    {"id": "smallDead_badlands_shapeD",   "profile": "smallDead_badlands_shapeD",   "kind": "badlandsWeb",    "atlas": "badlands_parched", "bark": "BadlandsDark", "quad": 1, "seed": 8306},
]


def load_wave2_profiles():
    with open(PROFILE_PATH, "r", encoding="utf-8") as f:
        return json.load(f)


def build_jungle_palm(spec, profile, lod):
    """Curved ringed tropical palm with arching broad teal paddle fronds (+ mid-tier rosette on tallPalm)."""
    rng = random.Random(spec["seed"] + lod * 103)
    aabb = profile["aabb_size"]
    height = float(aabb[1])
    crown_r = max(float(aabb[0]), float(aabb[2])) * 0.5
    b = TreeMeshBuilder(height, crown_r)

    trunk_segs = [10, 7, 5][lod]
    trunk_steps = [16, 10, 6][lod]
    trunk_pts, trunk_rads = build_spine_points_from_profile(profile, trunk_steps, rng, lean_jitter=0.05, r_scale=0.86)
    # Palms have a slender, graceful trunk tapering gently to crownshaft
    trunk_rads = [max(0.10, min(0.38, r)) for r in trunk_rads]
    trunk_rads[-1] = min(trunk_rads[-1], 0.14)
    b.add_bark_tube(trunk_pts, trunk_rads, trunk_segs, root_flare=0.38, uv_v_scale=0.55, uv_u_tiles=1.0)

    q_frond = spec["quad"]
    two_tier = bool(spec.get("two_tier", False))
    top_p = trunk_pts[-1]

    # Small dark-green base shoot tuft (Q3) matching retail small_fern_grp at palm base
    n_base = [6, 3, 2][lod]
    base_p, base_r = interp_spine(trunk_pts, trunk_rads, 0.05)
    for k in range(n_base):
        ang = (math.tau * k) / n_base + rng.uniform(-0.22, 0.22)
        dxy = Vector((math.cos(ang), math.sin(ang), 0.0))
        cdir = (dxy * 0.42 + Vector((0, 0, 0.90))).normalized()
        orig = base_p + dxy * (base_r * 0.85) + Vector((0, 0, -0.15))
        clen = rng.uniform(1.35, 1.85)
        b.add_curved_card(
            orig, cdir, Vector((0, 0, 1)), clen * 0.85, clen,
            quad_idx=3, lobe_center=base_p,
            grid_u=1, grid_v=2 if lod == 0 else 1,
            droop=0.12, cup=0.08, roll=rng.uniform(-0.2, 0.2),
            dome_blend=0.45, flip_u=(k % 2 == 1),
        )

    def add_arching_palm_frond(hub, azim, rise_deg, droop_deg, length, width, roll, quad_idx, lobe_center, n_seg):
        """Sculpt a true gracefully arching, drooping 3D banana-paddle frond (rises at base, arches over, droops 35-60deg)."""
        dxy = Vector((math.cos(azim), math.sin(azim), 0.0))
        side_xy = Vector((-dxy.y, dxy.x, 0.0))
        up_w = Vector((0.0, 0.0, 1.0))

        # Build centerline spine points along an asymmetric parabolic banana-frond arch:
        # starts rising at rise_deg, crests near t=0.30, then droops smoothly downward to -droop_deg at the tip!
        spine = []
        r_rad = math.radians(rise_deg)
        d_rad = math.radians(droop_deg)
        p_cur = hub.copy()
        spine.append(p_cur.copy())
        ds = length / float(n_seg)
        for iv in range(1, n_seg + 1):
            t_mid = (iv - 0.5) / float(n_seg)
            # Smooth pitch interpolation: positive rise near petiole -> strong graceful droop toward tip
            pitch = r_rad * ((1.0 - t_mid) ** 1.35) - d_rad * (t_mid ** 1.25)
            tang = (dxy * math.cos(pitch) + up_w * math.sin(pitch)).normalized()
            p_cur = p_cur + tang * ds
            spine.append(p_cur.copy())

        from build_highlands_trees import QUAD_UVS
        u_min, v_min, u_max, v_max = QUAD_UVS[quad_idx]

        def build_strip(flip_winding):
            # Constant roll + +-0.005m physical leaf thickness -> ZERO z-fighting or backface peek in Cycles & Unity!
            thick_off = -0.005 if flip_winding else 0.005
            cr, sr = math.cos(roll), math.sin(roll)
            rows = []
            for iv in range(n_seg + 1):
                fv = iv / float(n_seg)
                pt = spine[iv]
                if iv < n_seg:
                    tvec = (spine[iv + 1] - spine[iv]).normalized()
                else:
                    tvec = (spine[iv] - spine[iv - 1]).normalized()
                nvec = side_xy.cross(tvec).normalized()
                s_vec = (side_xy * cr + nvec * sr).normalized()
                n_rot = (-side_xy * sr + nvec * cr).normalized()
                p_c = pt + n_rot * thick_off
                p_l = p_c - s_vec * (0.5 * width)
                p_r = p_c + s_vec * (0.5 * width)
                rows.append(((b.bm.verts.new(p_l), 0.0, fv), (b.bm.verts.new(p_r), 1.0, fv)))

            for iv in range(n_seg):
                (v00, fu00, fv00), (v10, fu10, fv10) = rows[iv]
                (v01, fu01, fv01), (v11, fu11, fv11) = rows[iv + 1]
                if flip_winding:
                    fverts = (v00, v01, v11, v10)
                    fuv_p = [(fu00, fv00), (fu01, fv01), (fu11, fv11), (fu10, fv10)]
                else:
                    fverts = (v00, v10, v11, v01)
                    fuv_p = [(fu00, fv00), (fu10, fv10), (fu11, fv11), (fu01, fv01)]
                try:
                    f = b.bm.faces.new(fverts)
                except ValueError:
                    continue
                f.material_index = 1
                f.smooth = True
                for loop, (fu, fv) in zip(f.loops, fuv_p):
                    loop[b.uv_layer].uv = (u_min + fu * (u_max - u_min), v_min + fv * (v_max - v_min))
                    flut = 0.12 + 0.80 * fv
                    loop[b.col_layer] = b._sway_color(loop.vert.co, is_foliage=True, edge_flutter=flut)
                b.foliage_lobe_centers.append((f, lobe_center, 0.35))

        build_strip(flip_winding=False)
        build_strip(flip_winding=True)

    def add_palm_rosette(hub, n_fronds, len_lo, len_hi, rise_lo, rise_hi, droop_lo, droop_hi, w_ratio):
        lobe = hub - Vector((0, 0, 1.4))
        n_seg = [6, 3, 2][lod]
        base_az = rng.uniform(0.0, math.tau)
        for k in range(n_fronds):
            # Organic relaxed spacing with natural asymmetry (matching retail's 6-7 relaxed arching banana fronds!)
            az = base_az + (math.tau * k) / max(1, n_fronds) + rng.uniform(-0.28, 0.28)
            flen = rng.uniform(len_lo, len_hi)
            fwid = flen * w_ratio * rng.uniform(0.90, 1.12)
            # Alternate slightly higher arching inner fronds and heavier drooping outer fronds
            is_upper = (k % 2 == 1)
            rise = rng.uniform(rise_lo + (10.0 if is_upper else 0.0), rise_hi + (12.0 if is_upper else 0.0))
            droop = rng.uniform(droop_lo, droop_hi)
            orig = hub + Vector((math.cos(az) * 0.06, math.sin(az) * 0.06, 0.14 if is_upper else -0.08))
            add_arching_palm_frond(orig, az, rise, droop, flen, fwid, rng.uniform(-0.24, 0.24), q_frond, lobe, n_seg)

    if two_tier:
        # Mid-height relaxed rosette at y ~ 6.6m (5 drooping fronds matching retail tallPalm_shapeB!)
        mid_p, _ = interp_spine(trunk_pts, trunk_rads, 6.55)
        add_palm_rosette(mid_p, [5, 4, 2][lod], 2.2, 2.9, 14.0, 28.0, 44.0, 62.0, 0.88)
        # Main upper crown rosette at top_p (~10.6m): 7 relaxed gracefully arching/drooping banana-paddle fronds!
        add_palm_rosette(top_p, [7, 5, 3][lod], 3.2, 4.1, 22.0, 40.0, 40.0, 60.0, 0.86)
    else:
        # Single relaxed crown at top_p (~4.5m): 7 gracefully arching/drooping banana-paddle fronds (shortPalm_shapeA)!
        add_palm_rosette(top_p, [7, 5, 3][lod], 2.5, 3.3, 20.0, 38.0, 38.0, 58.0, 0.88)

    return b.finalize_mesh(f"{spec['id']}_LOD{lod}")


def build_leafy_crown_tree(spec, profile, lod, root_flare=0.45, trunk_tuck=1.7, limb_sectors=6, pad_scale=0.96, pad_max_r=2.8, cards_per_cluster=(3, 2, 1), dome_blend=0.75, card_cup=0.14):
    """Profile-driven Ficus / blooming Palo Verde / Utah Juniper with tucked trunk top & crown-base normals."""
    rng = random.Random(spec["seed"] + lod * 113)
    aabb = profile["aabb_size"]
    height = float(aabb[1])
    crown_r = max(float(aabb[0]), float(aabb[2])) * 0.5
    b = TreeMeshBuilder(height, crown_r)

    trunk_segs = [10, 7, 5][lod]
    trunk_steps = [12, 8, 5][lod]
    trunk_pts, trunk_rads = build_spine_points_from_profile(profile, trunk_steps, rng, lean_jitter=0.07, r_scale=0.88)

    clusters = profile["foliage"]["foliage_clusters"]
    # Filter out ground-level tuft clusters (y < 0.8 on tallficus) from crown bounds
    crown_clusters = [c for c in clusters if float(c["center"][1]) >= 0.85]
    if not crown_clusters:
        crown_clusters = clusters
    fol_ymin = min(float(c["center"][1]) - float(c["extents"][1]) * 0.4 for c in crown_clusters)
    fol_ymax = max(float(c["center"][1]) + float(c["extents"][1]) * 0.5 for c in crown_clusters)

    # Tuck trunk cleanly inside crown so no blunt cylinder tip ever pokes through!
    trunk_cap_z = max(fol_ymin + 0.8, fol_ymax - trunk_tuck)
    if trunk_pts[-1].z > trunk_cap_z:
        tp_cap, tr_cap = interp_spine(trunk_pts, trunk_rads, trunk_cap_z)
        kept = [(p, r) for p, r in zip(trunk_pts, trunk_rads) if p.z < trunk_cap_z - 0.1]
        kept.append((tp_cap, min(tr_cap, 0.045)))
        trunk_pts = [p for p, _ in kept]
        trunk_rads = [r for _, r in kept]
    trunk_rads[-1] = min(trunk_rads[-1], 0.045)
    b.add_bark_tube(trunk_pts, trunk_rads, trunk_segs, root_flare=root_flare, uv_v_scale=0.45, uv_u_tiles=1.2)

    cb_p, _ = interp_spine(trunk_pts, trunk_rads, max(0.5, fol_ymin))
    crown_lobe = Vector((cb_p.x, cb_p.y, fol_ymin - 1.4))

    # Build organic structural limbs reaching toward farthest foliage clusters in each azimuth sector
    sector_best = {}
    for cl in crown_clusters:
        c = u2b(*cl["center"])
        dx, dy = c.x - cb_p.x, c.y - cb_p.y
        dist = math.hypot(dx, dy)
        if dist < 0.9:
            continue
        sec = int(math.floor(((math.atan2(dy, dx) + math.pi) / math.tau) * limb_sectors)) % limb_sectors
        if sec not in sector_best or dist > sector_best[sec][0]:
            sector_best[sec] = (dist, c)

    limb_segs = [6, 5, 4][lod]
    limb_z_max = fol_ymax - 1.15
    for sec, (_, tip_c) in sorted(sector_best.items()):
        base_z = max(0.9, min(trunk_pts[-1].z - 0.4, tip_c.z - 2.0))
        sp, sr = interp_spine(trunk_pts, trunk_rads, base_z)
        end = sp.lerp(tip_c, 0.68)
        end.z = min(end.z, limb_z_max)
        mid = sp.lerp(end, 0.5) + Vector((rng.uniform(-0.24, 0.24), rng.uniform(-0.24, 0.24), 0.22))
        mid.z = min(mid.z, limb_z_max)
        r0 = max(0.048, min(sr * 0.72, 0.145))
        b.add_bark_tube([sp, mid, end], [r0, r0 * 0.56, 0.020], limb_segs, uv_v_scale=0.68)

    # Optional tropical base shoot tuft on tallficus
    if spec.get("has_base_tuft"):
        base_p, base_r = interp_spine(trunk_pts, trunk_rads, 0.05)
        for k in range([4, 2, 1][lod]):
            ang = (math.tau * k) / max(1, [4, 2, 1][lod]) + rng.uniform(-0.2, 0.2)
            dxy = Vector((math.cos(ang), math.sin(ang), 0.0))
            cdir = (dxy * 0.45 + Vector((0, 0, 0.89))).normalized()
            clen = rng.uniform(1.3, 1.8)
            b.add_curved_card(
                base_p + dxy * (base_r * 0.95) + Vector((0, 0, -0.1)), cdir, Vector((0, 0, 1)),
                clen * 0.82, clen, quad_idx=3, lobe_center=base_p,
                grid_u=1, grid_v=1, droop=0.10, cup=0.06, roll=rng.uniform(-0.2, 0.2),
                dome_blend=0.45, flip_u=(k % 2 == 1),
            )

    # Foliage pads strictly inside retail's measured clusters (preserving 100% of retail canopy spread!)
    step_c = [1, 2, 3][lod]
    q = spec["quad"]
    for ci, cl in enumerate(crown_clusters):
        if ci % step_c != 0:
            continue
        cen = u2b(*cl["center"])
        ex, ey, ez = float(cl["extents"][0]), float(cl["extents"][2]), float(cl["extents"][1])
        pad_r = max(1.05, min(pad_max_r, max(ex, ey) * (pad_scale if lod == 0 else (pad_scale * 1.24 if lod == 1 else pad_scale * 1.48))))
        n_cards = cards_per_cluster[lod]
        for k in range(n_cards):
            ang = (math.tau * k) / max(1, n_cards) + ci * 1.13 + rng.uniform(-0.34, 0.34)
            pitch = math.radians(rng.uniform(-24.0, 28.0))
            cdir = Vector((math.cos(ang) * math.cos(pitch), math.sin(ang) * math.cos(pitch), math.sin(pitch))).normalized()
            clen = pad_r * rng.uniform(1.12, 1.40)
            cwid = clen * rng.uniform(0.82, 0.98)
            orig = cen - cdir * (clen * 0.45) + Vector((0, 0, rng.uniform(-ez * 0.25, ez * 0.25)))
            b.add_curved_card(
                orig, cdir, Vector((0, 0, 1)), cwid, clen,
                quad_idx=q, lobe_center=crown_lobe,
                grid_u=2 if lod == 0 else 1, grid_v=2 if lod <= 1 else 1,
                droop=0.14, cup=card_cup, roll=rng.uniform(-0.42, 0.42),
                dome_blend=dome_blend, flip_u=((ci + k) % 2 == 1),
            )
    return b.finalize_mesh(f"{spec['id']}_LOD{lod}")


def build_bare_palo_verde(spec, profile, lod):
    """100% Bare dead Blue Palo Verde shapeA — smooth olive bark + bare forked twigs (ZERO flowers/leaves!)."""
    rng = random.Random(spec["seed"] + lod * 131)
    aabb = profile["aabb_size"]
    b = TreeMeshBuilder(float(aabb[1]), max(float(aabb[0]), float(aabb[2])) * 0.5)

    trunk_segs = [10, 7, 5][lod]
    trunk_steps = [14, 9, 6][lod]
    trunk_pts, trunk_rads = build_spine_points_from_profile(profile, trunk_steps, rng, lean_jitter=0.07, r_scale=0.88)
    b.add_bark_tube(trunk_pts, trunk_rads, trunk_segs, root_flare=0.45, uv_v_scale=0.45, uv_u_tiles=1.15)

    limb_segs = [6, 5, 4][lod]
    dead_sites = profile["foliage"]["dead_twig_sites"]
    step_d = [1, 2, 3][lod]
    q = spec["quad"]
    for di, ds in enumerate(dead_sites):
        if di % step_d != 0:
            continue
        target = u2b(*ds["center"])
        base_z = max(1.6, min(trunk_pts[-1].z - 0.2, target.z - rng.uniform(1.3, 2.5)))
        sp, sr = interp_spine(trunk_pts, trunk_rads, base_z)
        dvec = target - sp
        if dvec.length < 0.4:
            continue
        dxy = Vector((dvec.x, dvec.y, 0.0))
        if dxy.length > 0.05:
            dxy.normalize()
        reach = max(1.3, min(4.8, float(ds["max_r"]) * 0.80))
        end = Vector((sp.x + dxy.x * reach, sp.y + dxy.y * reach, max(target.z, sp.z + 0.6)))
        side = Vector((-dxy.y, dxy.x, 0.0))
        p1 = sp.lerp(end, 0.40) + side * rng.uniform(-0.24, 0.24) + Vector((0, 0, rng.uniform(0.15, 0.40)))
        p2 = sp.lerp(end, 0.74) + side * rng.uniform(-0.20, 0.20) + Vector((0, 0, rng.uniform(0.15, 0.35)))
        r0 = max(0.036, min(sr * 0.65, 0.115))
        b.add_bark_tube([sp, p1, p2, end], [r0, r0 * 0.62, r0 * 0.34, 0.014], limb_segs, uv_v_scale=0.72)

        for ci in range([2, 1, 1][lod]):
            ang_off = (ci - 0.5) * 0.55 + rng.uniform(-0.14, 0.14)
            ca, sa = math.cos(ang_off), math.sin(ang_off)
            ld = (end - p2).normalized()
            cdir = Vector((ld.x * ca - ld.y * sa, ld.x * sa + ld.y * ca, max(0.05, ld.z))).normalized()
            clen = rng.uniform(1.45, 2.25) * (1.0 if lod == 0 else 1.25)
            b.add_curved_card(
                p2.lerp(end, 0.45), cdir, Vector((0, 0, 1)), clen * 0.72, clen,
                quad_idx=q, lobe_center=trunk_pts[-1],
                grid_u=1, grid_v=2 if lod == 0 else 1,
                droop=0.10, cup=0.06, roll=rng.uniform(-0.35, 0.35),
                dome_blend=0.35, flip_u=(ci % 2 == 1), is_dead_twig=True,
            )
    return b.finalize_mesh(f"{spec['id']}_LOD{lod}")


def build_gnarled_deadwood(spec, profile, lod, with_twig_webs=False, baobab_girth=False):
    """1-submesh gnarled 3D deadwood (Desert Ironwood, Badlands stout baobab LargeDead, SmallDead A/B),
    or 2-submesh Badlands SmallDead C/D with full-coverage dense tangled dead-acacia umbrella canopies!"""
    rng = random.Random(spec["seed"] + lod * 151)
    aabb = profile["aabb_size"]
    b = TreeMeshBuilder(float(aabb[1]), max(float(aabb[0]), float(aabb[2])) * 0.5)

    trunk_segs = [12 if baobab_girth else 10, 8 if baobab_girth else 7, 5][lod]
    trunk_steps = [14, 9, 6][lod]
    trunk_pts, trunk_rads = build_spine_points_from_profile(profile, trunk_steps, rng, lean_jitter=0.08, r_scale=0.92)
    if baobab_girth:
        # Restore retail largeDead_badlands_shapeA/B's iconic stout pale baobab trunk girth (~1.15-1.35m radius at base!)
        z0, z1 = trunk_pts[0].z, max(trunk_pts[-1].z, 1.0)
        new_rads = []
        for pt in trunk_pts:
            t = max(0.0, min(1.0, (pt.z - z0) / max(1.0, z1 - z0)))
            # Massive bottle-like baobab trunk staying thick (0.85-1.20m) up to fork at t=0.45, then tapering sharply!
            if t < 0.45:
                r = 1.18 * (1.0 - 0.38 * (t / 0.45))
            else:
                r = 0.73 * ((1.0 - (t - 0.45) / 0.55) ** 1.25) + 0.05
            new_rads.append(max(0.05, r))
        trunk_rads = new_rads
    b.add_bark_tube(trunk_pts, trunk_rads, trunk_segs, root_flare=0.68 if baobab_girth else 0.52, uv_v_scale=0.40 if baobab_girth else 0.45, uv_u_tiles=1.8 if baobab_girth else 1.2)

    limb_segs = [8 if baobab_girth else 7, 5, 4][lod]
    # Build thickest structural forks first; anchor every branch to its closest existing wood node (NO cross-bar spikes!)
    wood_nodes = list(zip(trunk_pts, trunk_rads))
    built_tips = []
    limbs_sorted = sorted(profile["skeleton"]["limb_paths"], key=lambda lp: -float(lp["r_base"]))
    for li, lp in enumerate(limbs_sorted):
        if lod == 2 and li > 4:
            continue
        p0, p1, p2 = [u2b(*pt) for pt in lp["pts"]]
        if any((p2 - bt).length < 1.15 for bt in built_tips):
            continue
        cands = [(n, r) for (n, r) in wood_nodes if n.z <= max(p1.z, p2.z) + 0.5]
        if not cands:
            cands = wood_nodes
        attach_p, attach_r = min(cands, key=lambda nr: (nr[0] - p1).length)
        if (p2 - attach_p).length < 0.85:
            continue
        r_mult = 1.65 if baobab_girth else 1.15
        r0 = max(0.14 if baobab_girth else 0.055, min(attach_r * 0.88, float(lp["r_base"]) * r_mult))
        r2 = max(0.025 if baobab_girth else 0.018, r0 * 0.26)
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
        b.add_bark_tube(cpts, crads, limb_segs, uv_v_scale=0.60)
        built_tips.append(p2)
        for wp, wr in zip(cpts[1:], crads[1:]):
            wood_nodes.append((wp, wr))
        if lod <= 1 and (p2 - attach_p).length > 1.8:
            orig = cpts[2]
            ld = (cpts[-1] - cpts[1]).normalized()
            side = ld.cross(Vector((0, 0, 1)))
            side = side.normalized() if side.length > 0.05 else Vector((1, 0, 0))
            sgn = 1.0 if (li % 2 == 0) else -1.0
            fdir = (ld * 0.62 + side * (0.65 * sgn) + Vector((0, 0, rng.uniform(0.18, 0.45)))).normalized()
            flen = min(3.2 if baobab_girth else 2.6, (p2 - attach_p).length * rng.uniform(0.35, 0.52))
            fmid = orig + fdir * (flen * 0.5) + Vector((0, 0, 0.12))
            fend = orig + fdir * flen
            b.add_bark_tube([orig, fmid, fend], [crads[2] * 0.72, crads[2] * 0.40, 0.018], max(4, limb_segs - 2), uv_v_scale=0.8)

    if with_twig_webs:
        # Restore FULL retail Badlands umbrella canopy volume, spread, and forest-cover density on smallDead C/D!
        dead_sites = profile["foliage"]["dead_twig_sites"]
        step_d = [1, 2, 3][lod]
        q_main = spec["quad"]
        y_base = min(float(ds["y"]) for ds in dead_sites) if dead_sites else trunk_pts[-1].z - 3.0
        cb_p, _ = interp_spine(trunk_pts, trunk_rads, max(1.0, y_base))
        umbrella_lobe = Vector((cb_p.x, cb_p.y, y_base - 2.0))
        for di, ds in enumerate(dead_sites):
            if di % step_d != 0:
                continue
            cen = u2b(*ds["center"])
            attach_p, attach_r = min(wood_nodes, key=lambda nr: (nr[0] - cen).length)
            dist = (cen - attach_p).length
            if 0.6 < dist < 8.5:
                br_end = attach_p.lerp(cen, 0.80)
                br_mid = attach_p.lerp(br_end, 0.5) + Vector((rng.uniform(-0.22, 0.22), rng.uniform(-0.22, 0.22), 0.22))
                r_b = max(0.032, min(attach_r * 0.65, 0.105))
                b.add_bark_tube([attach_p, br_mid, br_end], [r_b, r_b * 0.55, 0.016], max(4, limb_segs - 2), uv_v_scale=0.8)
            # Full-width lacy umbrella cards (2/cluster so see-through 2K dead-twig filigree stays crisp!)
            n_cards = [2, 2, 1][lod]
            for ci in range(n_cards):
                ang = (math.tau * ci) / max(1, n_cards) + di * 1.17 + rng.uniform(-0.32, 0.32)
                pitch = math.radians(rng.uniform(-16.0, 16.0))
                cdir = Vector((math.cos(ang) * math.cos(pitch), math.sin(ang) * math.cos(pitch), math.sin(pitch))).normalized()
                clen = max(3.4, min(5.8, float(ds["max_r"]) * 0.56)) * (1.0 if lod == 0 else (1.22 if lod == 1 else 1.45))
                orig = cen - cdir * (clen * 0.46)
                q_pick = (q_main + ci) % 3
                b.add_curved_card(
                    orig, cdir, Vector((0, 0, 1)), clen * 0.94, clen,
                    quad_idx=q_pick, lobe_center=umbrella_lobe,
                    grid_u=1, grid_v=2 if lod <= 1 else 1,
                    droop=0.16, cup=0.06, roll=rng.uniform(-0.24, 0.24),
                    dome_blend=0.44, flip_u=(ci % 2 == 1), is_dead_twig=True,
                )

    return b.finalize_mesh(f"{spec['id']}_LOD{lod}")


def build_wave2_lod(spec, profiles, lod):
    prof = profiles["shapes"][spec["profile"]]
    kind = spec["kind"]
    if kind == "palm":
        return build_jungle_palm(spec, prof, lod)
    elif kind == "ficus":
        # Open layered tropical crown: 2 cards/cluster + moderate 0.42 dome normal blend so individual
        # bold glossy leaves pop crisply against rich dark interior shadows (never a pale broccoli pillow!)
        return build_leafy_crown_tree(spec, prof, lod, root_flare=0.62, trunk_tuck=1.6, limb_sectors=6,
                                      pad_scale=1.06, pad_max_r=2.9, cards_per_cluster=(2, 2, 1), dome_blend=0.42)
    elif kind == "paloVerdeBloom":
        # Full 100% upright retail Palo Verde golden-orange blossom spread (NO canopy shrinkage!)
        return build_leafy_crown_tree(spec, prof, lod, root_flare=0.42, trunk_tuck=1.4, limb_sectors=6,
                                      pad_scale=1.32, pad_max_r=4.0, cards_per_cluster=(2, 2, 1), dome_blend=0.46, card_cup=0.06)
    elif kind == "juniper":
        # Full 100% wide-sweeping retail Utah Juniper canopy volume + airy see-through lacy filigree (ZERO solid mats!)
        return build_leafy_crown_tree(spec, prof, lod, root_flare=0.50, trunk_tuck=1.4, limb_sectors=6,
                                      pad_scale=1.28, pad_max_r=4.2, cards_per_cluster=(2, 2, 1), dome_blend=0.46, card_cup=0.05)
    elif kind == "bareTree":
        return build_bare_palo_verde(spec, prof, lod)
    elif kind == "deadWood3D":
        is_baobab = "largeDead_badlands" in spec["id"]
        return build_gnarled_deadwood(spec, prof, lod, with_twig_webs=False, baobab_girth=is_baobab)
    elif kind == "badlandsWeb":
        return build_gnarled_deadwood(spec, prof, lod, with_twig_webs=True, baobab_girth=False)
    raise ValueError(kind)


def export_wave2_models(profiles):
    os.makedirs(MODEL_DIR, exist_ok=True)
    stats = {}
    for spec in WAVE2_SPECS:
        bpy.ops.wm.read_factory_settings(use_empty=True)
        scene = bpy.context.scene
        mat_bark = bpy.data.materials.new(f"ucuMatTree_bark{spec['bark']}")
        mat_fol = bpy.data.materials.new(f"ucuMatTree_{spec['atlas']}") if spec["atlas"] else None

        root = bpy.data.objects.new(f"ucuMdlTree_{spec['id']}", None)
        scene.collection.objects.link(root)

        lod_stats = {}
        objs_to_select = [root]
        for lod in (0, 1, 2):
            me = build_wave2_lod(spec, profiles, lod)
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
            filepath=fbx_path,
            use_selection=True,
            object_types={"EMPTY", "MESH"},
            apply_unit_scale=True,
            apply_scale_options="FBX_SCALE_ALL",
            axis_forward="-Z",
            axis_up="Y",
            bake_space_transform=True,
            use_mesh_modifiers=True,
            mesh_smooth_type="FACE",
            use_tspace=True,
            colors_type="SRGB",
            add_leaf_bones=False,
            bake_anim=False,
        )
        stats[spec["id"]] = lod_stats
        l0 = lod_stats["LOD0"]
        ret = profiles["shapes"][spec["profile"]]["aabb_size"]
        print(
            f"Exported {spec['id']:28s} | LOD0={l0['tris']:4d} ({l0['bark_tris']:4d}+{l0['foliage_tris']:4d}) "
            f"LOD1={lod_stats['LOD1']['tris']:4d} LOD2={lod_stats['LOD2']['tris']:3d} | "
            f"new={l0['unity_size']} vs retail={[round(x,2) for x in ret]}"
        )

    stats_path = os.path.join(MODEL_DIR, "wave2_tree_stats.json")
    with open(stats_path, "w", encoding="utf-8") as f:
        json.dump(stats, f, indent=2)
    print(f"Wrote stats: {stats_path}")


def _make_render_mat_bark(bark_name):
    mat = bpy.data.materials.new(f"R_Bark_{bark_name}")
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    bsdf.inputs["Roughness"].default_value = 0.85
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])
    img_a = bpy.data.images.load(os.path.join(TEX_DIR, f"ucuTxrTree_bark{bark_name}_alb.png"))
    tex_a = nt.nodes.new("ShaderNodeTexImage")
    tex_a.image = img_a
    nt.links.new(tex_a.outputs["Color"], bsdf.inputs["Base Color"])
    img_n = bpy.data.images.load(os.path.join(TEX_DIR, f"ucuTxrTree_bark{bark_name}_nrm.png"))
    img_n.colorspace_settings.name = "Non-Color"
    tex_n = nt.nodes.new("ShaderNodeTexImage")
    tex_n.image = img_n
    nrm = nt.nodes.new("ShaderNodeNormalMap")
    nt.links.new(tex_n.outputs["Color"], nrm.inputs["Color"])
    nt.links.new(nrm.outputs["Normal"], bsdf.inputs["Normal"])
    return mat


def _make_render_mat_fol(atlas_name):
    mat = bpy.data.materials.new(f"R_Fol_{atlas_name}")
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    bsdf.inputs["Roughness"].default_value = 0.68
    transp = nt.nodes.new("ShaderNodeBsdfTransparent")
    geom = nt.nodes.new("ShaderNodeNewGeometry")
    mix_bf = nt.nodes.new("ShaderNodeMixShader")
    nt.links.new(geom.outputs["Backfacing"], mix_bf.inputs["Fac"])
    nt.links.new(bsdf.outputs["BSDF"], mix_bf.inputs[1])
    nt.links.new(transp.outputs["BSDF"], mix_bf.inputs[2])
    nt.links.new(mix_bf.outputs["Shader"], out.inputs["Surface"])
    img_a = bpy.data.images.load(os.path.join(TEX_DIR, f"ucuTxrTree_{atlas_name}_alb.png"))
    tex_a = nt.nodes.new("ShaderNodeTexImage")
    tex_a.image = img_a
    nt.links.new(tex_a.outputs["Color"], bsdf.inputs["Base Color"])
    math_n = nt.nodes.new("ShaderNodeMath")
    math_n.operation = "GREATER_THAN"
    math_n.inputs[1].default_value = 0.42
    nt.links.new(tex_a.outputs["Alpha"], math_n.inputs[0])
    nt.links.new(math_n.outputs["Value"], bsdf.inputs["Alpha"])
    return mat


def _setup_cycles_lineup(scene, ground_col, cam_loc, target, ortho_scale=None):
    scene.render.engine = "CYCLES"
    scene.cycles.device = "CPU"
    try:
        prefs = bpy.context.preferences.addons["cycles"].preferences
        for dt in ("OPTIX", "CUDA"):
            try:
                prefs.compute_device_type = dt
                prefs.get_devices()
                gpus = [d for d in prefs.devices if d.type == dt]
                if gpus:
                    for d in prefs.devices:
                        d.use = (d.type == dt)
                    scene.cycles.device = "GPU"
                    break
            except Exception:
                pass
    except Exception:
        pass
    scene.cycles.samples = 24
    scene.cycles.use_denoising = True
    scene.cycles.max_bounces = 6
    scene.cycles.transparent_max_bounces = 16
    scene.render.resolution_x = 1920
    scene.render.resolution_y = 1080
    scene.render.image_settings.file_format = "PNG"
    scene.view_settings.view_transform = "AgX"

    world = bpy.data.worlds.new("W")
    scene.world = world
    world.use_nodes = True
    bg = world.node_tree.nodes.get("Background")
    if bg:
        bg.inputs["Color"].default_value = (0.48, 0.54, 0.62, 1.0)
        bg.inputs["Strength"].default_value = 0.85

    sun_d = bpy.data.lights.new("Sun", type="SUN")
    sun_d.energy = 3.4
    sun_d.angle = math.radians(2.0)
    sun = bpy.data.objects.new("Sun", sun_d)
    sun.rotation_euler = (math.radians(46), math.radians(18), math.radians(-38))
    scene.collection.objects.link(sun)

    bpy.ops.mesh.primitive_plane_add(size=240.0, location=(0, 0, 0))
    gnd = bpy.context.active_object
    gm = bpy.data.materials.new("Ground")
    gm.use_nodes = True
    gm.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = ground_col
    gm.node_tree.nodes["Principled BSDF"].inputs["Roughness"].default_value = 0.95
    gnd.data.materials.append(gm)

    cam_d = bpy.data.cameras.new("Cam")
    cam_d.lens = 36.0
    cam = bpy.data.objects.new("Cam", cam_d)
    cam.location = cam_loc
    cam.rotation_euler = (Vector(target) - Vector(cam_loc)).to_track_quat("-Z", "Y").to_euler()
    scene.collection.objects.link(cam)
    scene.camera = cam


def render_wave2_lineups(profiles):
    os.makedirs(RENDER_DIR, exist_ok=True)
    spec_by_id = {s["id"]: s for s in WAVE2_SPECS}

    # 1. Jungle lineup (4 trees, warm jungle earth ground)
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    _setup_cycles_lineup(scene, (0.14, 0.16, 0.09, 1.0), (0.0, -28.0, 22.0), (0.0, 0.0, 5.5))
    b_mats = {k: _make_render_mat_bark(k) for k in ("JungleFicus", "JunglePalm")}
    f_mat = _make_render_mat_fol("jungle_tropical")
    for idx, sid in enumerate(["shortficus_jungle_shapeA", "tallficus_jungle_shapeA", "shortPalm_jungle_shapeA", "tallPalm_jungle_shapeB"]):
        sp = spec_by_id[sid]
        me = build_wave2_lod(sp, profiles, 0)
        me.materials.append(b_mats[sp["bark"]])
        me.materials.append(f_mat)
        obj = bpy.data.objects.new(sid, me)
        obj.location = (-13.5 + idx * 9.0, 0.0, 0.0)
        scene.collection.objects.link(obj)
    out_j = os.path.join(RENDER_DIR, "wave2_jungle_lineup.png")
    scene.render.filepath = out_j
    bpy.ops.render.render(write_still=True)
    print(f"Rendered Jungle lineup: {out_j}")

    # 2. Desert + Badlands lineup (2 rows: Desert front, Badlands back, warm ochre desert ground)
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    _setup_cycles_lineup(scene, (0.34, 0.25, 0.16, 1.0), (0.0, -68.0, 48.0), (0.0, 6.0, 6.5))
    b_mats = {k: _make_render_mat_bark(k) for k in ("DesertPaloVerde", "DesertSmooth", "DesertFurrow", "BadlandsDark", "BadlandsPale")}
    f_mats = {k: _make_render_mat_fol(k) for k in ("desert_parched", "badlands_parched")}

    row_desert = [
        "bluePaloVerde_desert_shapeA", "bluePaloVerde_desert_shapeB", "bluePaloVerde_desert_shapeC",
        "utahJuniper_desert_shapeA", "utahJuniper_desert_shapeC", "utahJuniper_desert_shapeD",
        "ironWood_desert_shapeA", "ironWood_desert_shapeC",
    ]
    row_badlands = [
        "largeDead_badlands_shapeA", "largeDead_badlands_shapeB",
        "smallDead_badlands_shapeA", "smallDead_badlands_shapeB",
        "smallDead_badlands_shapeC", "smallDead_badlands_shapeD",
    ]
    for idx, sid in enumerate(row_desert):
        sp = spec_by_id[sid]
        me = build_wave2_lod(sp, profiles, 0)
        me.materials.append(b_mats[sp["bark"]])
        if sp["atlas"]:
            me.materials.append(f_mats[sp["atlas"]])
        obj = bpy.data.objects.new(sid, me)
        obj.location = (-38.5 + idx * 11.0, -8.0, 0.0)
        scene.collection.objects.link(obj)
    for idx, sid in enumerate(row_badlands):
        sp = spec_by_id[sid]
        me = build_wave2_lod(sp, profiles, 0)
        me.materials.append(b_mats[sp["bark"]])
        if sp["atlas"]:
            me.materials.append(f_mats[sp["atlas"]])
        obj = bpy.data.objects.new(sid, me)
        obj.location = (-35.0 + idx * 14.0, 14.0, 0.0)
        scene.collection.objects.link(obj)

    out_db = os.path.join(RENDER_DIR, "wave2_desert_badlands_lineup.png")
    scene.render.filepath = out_db
    bpy.ops.render.render(write_still=True)
    print(f"Rendered Desert/Badlands lineup: {out_db}")


if __name__ == "__main__":
    profiles = load_wave2_profiles()
    export_wave2_models(profiles)
    render_wave2_lineups(profiles)
    print("Wave 2 tree generation complete.")
