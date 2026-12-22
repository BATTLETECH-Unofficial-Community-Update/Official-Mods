"""
UCU-Environment: Headless Blender 5.3 Cycles 2K PBR Foliage Atlas Baker for Wave 2
Biomes (Jungle Tropical + Desert Parched + Badlands Parched).

Strictly calibrated to visual inspection of retail atlases & retail_profiles_wave2.json:
  1. ucuTxrTree_jungle_tropical_{alb,nrm,mtl,amb,trs}.png
       Q0 (TL): Ficus lacy airy cloud of small glossy emerald-teal oval leaves (HSV ~146deg, 36%, 40%)
       Q1 (TR): ShortPalm dark blue-teal paddle frond (HSV ~191deg, 51%, 43%) with central midrib & fine ribs
       Q2 (BL): TallPalm brighter cyan-teal paddle frond (HSV ~191deg, 51%, 59%) with subtle edge splits
       Q3 (BR): Small dark-green tropical shoot/fern tuft (HSV ~140deg, 54%, 35%) for palm/ficus base
  2. ucuTxrTree_desert_parched_{alb,nrm,mtl,amb,trs}.png
       Q0 (TL): Blue Palo Verde airy golden-amber blossom cloud (HSV ~35deg, 88%, 75%) on fine olive twigs
       Q1 (TR): Utah Juniper A-C non-radial ultra-fine lacy golden-olive scale-twig cloud (HSV ~48deg, 71%, 39%)
       Q2 (BL): Utah Juniper D non-radial ultra-fine lacy olive-sage scale-twig cloud (HSV ~65deg, 57%, 27%)
       Q3 (BR): Blue Palo Verde A bare dead olive-grey forked branch (ZERO blooms/leaves!)
  3. ucuTxrTree_badlands_parched_{alb,nrm,mtl,amb,trs}.png
       Q0 (TL): Intricate sun-bleached Badlands gnarled dead-twig web A (ZERO green leaves!)
       Q1 (TR): Intricate sun-bleached Badlands gnarled dead-twig web B (ZERO green leaves!)
       Q2 (BL): Fine dry weathered branch fork A (ZERO leaves)
       Q3 (BR): Fine dry weathered branch fork B (ZERO leaves)
"""
import colorsys
import math
import os
import random
import sys
import bpy
from mathutils import Vector
import numpy as np

SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, SCRIPT_DIR)
from bake_foliage_atlas import (
    TEX_DIR,
    reset_scene,
    BotanicalMeshBuilder,
    make_curve_pts,
    jitter_col,
    render_pass,
    load_png_rgba,
    save_png_rgba,
    dilate_rgb,
)
from bake_foliage_wave1 import (
    add_rounded_leaf,
    add_bare_twig_quad,
    build_lacy_broadleaf_cloud,
    build_lacy_yew_cloud,
)


def build_bold_ficus_cloud(b, rng, cx, cy, col_twig, pal_pairs, target_rosettes=24):
    """Open tropical Ficus cloud of ~85-95 BOLD, BROAD, glossy individual leaves in 3-5 leaf rosettes."""
    max_r = 0.44
    placed = []

    def add_tropical_leaf(origin, direction, roll, length, width, col_base, col_tip):
        """Broad glossy 3D tropical ficus leaf with crisp midrib crease and subtle pointed drip-tip."""
        d = direction.normalized()
        side = d.cross(Vector((0, 0, 1)))
        if side.length < 1e-4:
            side = d.cross(Vector((1, 0, 0)))
        side.normalize()
        up = side.cross(d).normalized()
        cr, sr = math.cos(roll), math.sin(roll)
        side, up = side * cr + up * sr, -side * sr + up * cr

        # Broad oval tropical ficus silhouette with smooth drip-tip (6 stations for crisp curve)
        stations = [
            (0.00, 0.08),
            (0.20, 0.68),
            (0.45, 1.00),
            (0.70, 0.86),
            (0.88, 0.42),
            (1.00, 0.04),
        ]
        spine_vs, left_vs, right_vs = [], [], []
        for u, wf in stations:
            arch = math.sin(u * math.pi) * length * 0.10
            p_c = origin + d * (u * length) + up * arch
            hw = 0.5 * width * wf
            # Crisp 3D V-crease along midrib so normal map catches glossy sunlight & shade!
            cup = hw * 0.24
            spine_vs.append(b.bm.verts.new(p_c))
            left_vs.append(b.bm.verts.new(p_c - side * hw + up * cup))
            right_vs.append(b.bm.verts.new(p_c + side * hw + up * cup))
        for i in range(len(stations) - 1):
            u = 0.5 * (stations[i][0] + stations[i + 1][0])
            col = tuple(col_base[k] * (1 - u) + col_tip[k] * u for k in range(3))
            b.add_face((spine_vs[i], left_vs[i], left_vs[i + 1], spine_vs[i + 1]), col, trans=0.62, smooth=0.38)
            b.add_face((spine_vs[i], spine_vs[i + 1], right_vs[i + 1], right_vs[i]), col, trans=0.62, smooth=0.38)

    def add_rosette(pt, heading):
        n_leaves = rng.randint(3, 5)
        for k in range(n_leaves):
            ang = heading + (math.tau * k) / n_leaves + rng.uniform(-0.32, 0.32)
            ldir = Vector((math.cos(ang), math.sin(ang), rng.uniform(0.06, 0.34))).normalized()
            cb, ct = rng.choice(pal_pairs)
            cb, ct = jitter_col(cb, rng, 0.014), jitter_col(ct, rng, 0.020)
            # BOLD tropical leaf scale (~2.5x-3x larger than tiny Lowlands leaves -> legible up close!)
            llen = rng.uniform(0.095, 0.145)
            lwid = llen * rng.uniform(0.56, 0.72)
            orig = pt + ldir * rng.uniform(0.008, 0.022) + Vector((0, 0, rng.uniform(-0.014, 0.026)))
            add_tropical_leaf(orig, ldir, rng.uniform(-0.32, 0.32), llen, lwid, cb, ct)

    # Place ~24 well-spaced open leaf rosettes with generous dark interior gaps (minimal hidden twigs!)
    attempts = 0
    while len(placed) < target_rosettes and attempts < 600:
        attempts += 1
        ang = rng.uniform(0.0, math.tau)
        rad = (rng.random() ** 0.55) * (max_r - 0.11)
        pt = Vector((cx + math.cos(ang) * rad, cy + math.sin(ang) * rad, rng.uniform(-0.012, 0.020)))
        if any((pt - prev).length < 0.115 for prev in placed):
            continue
        placed.append(pt)
        add_rosette(pt, rng.uniform(0.0, math.tau))

    # Subtle short dark stem stubs only connecting nearby rosettes (never a busy twig web!)
    for i, pt in enumerate(placed):
        if i % 2 == 0:
            ang = math.atan2(pt.y - cy, pt.x - cx) + math.pi + rng.uniform(-0.3, 0.3)
            p_in = pt + Vector((math.cos(ang), math.sin(ang), -0.018)) * rng.uniform(0.05, 0.09)
            b.add_tube([p_in, pt + Vector((0, 0, -0.012))], [0.0045, 0.0028], 4, col_twig, col_twig, smooth=0.14)


def build_paddle_palm_frond(b, rng, cx, y0, y1, half_w, col_midrib, col_blade_dark, col_blade_light, split_seed=0):
    """Clean, smooth-edged slender banana / bird-of-paradise paddle frond (ZERO banding stripes, ZERO jagged bites!)."""
    petiole_y = y0 + (y1 - y0) * 0.11
    # Crisp central midrib & petiole standing gently proud on both sides (zero center seam gap)
    rib_pts = [Vector((cx, y0 + (y1 - y0) * (i / 20.0), 0.013 + 0.008 * math.sin((i / 20.0) * math.pi))) for i in range(21)]
    rib_rads = [0.0085 * (1.0 - 0.72 * (i / 20.0)) for i in range(21)]
    b.add_tube(rib_pts, rib_rads, 6, col_midrib, col_midrib, smooth=0.34)

    # Smooth elongated strap-like banana blade with clean edges and normal-only fine diagonal veining
    n_len = 64
    n_lat = 6

    for side_sgn in (-1.0, 1.0):
        grid = []
        for i in range(n_len + 1):
            u = i / float(n_len)
            y = petiole_y + u * (y1 - petiole_y)
            # Single C-infinity smooth slender banana/strelitzia leaf contour (ZERO shoulder steps!)
            wf = max(0.0, math.sin(u * math.pi)) ** 0.44
            w_cur = half_w * max(0.01, wf)
            # Subtle 3D normal-only micro-fluting (ZERO albedo banding!)
            vein_z = 0.0018 * math.sin(i * 2.1)
            row = []
            for j in range(n_lat + 1):
                v = j / float(n_lat)
                x = cx + side_sgn * (v * w_cur)
                # Swept diagonal lateral vein angle from midrib toward margin
                y_v = y + 0.022 * v * (1.0 - 0.35 * u)
                # Gentle arched cross-section from central midrib out to soft rounded edge
                z = 0.010 * math.sin(u * math.pi) - 0.015 * (v ** 1.3) + vein_z * math.sin(v * math.pi)
                row.append(b.bm.verts.new(Vector((x, y_v, z))))
            grid.append(row)

        for i in range(n_len):
            u = (i + 0.5) / float(n_len)
            for j in range(n_lat):
                v = (j + 0.5) / float(n_lat)
                # Smooth, clean gradient across blade: deeper teal near midrib/base, softly brighter sunlit outer blade
                t_col = np.clip(0.18 + 0.58 * (v ** 0.85) + 0.18 * u, 0.0, 1.0)
                col = tuple(col_blade_dark[k] * (1 - t_col) + col_blade_light[k] * t_col for k in range(3))
                v00, v10 = grid[i][j], grid[i + 1][j]
                v01, v11 = grid[i][j + 1], grid[i + 1][j + 1]
                if side_sgn > 0:
                    b.add_face((v00, v10, v11, v01), col, trans=0.58, smooth=0.38)
                else:
                    b.add_face((v00, v01, v11, v10), col, trans=0.58, smooth=0.38)


def build_tropical_shoot_tuft(b, rng, cx, cy, col_stem, col_leaf_b, col_leaf_t):
    """Upright clustered dark-green tropical shoot stalks with palmate star leaflets (palm base tuft)."""
    for i in range(9):
        x0 = cx + rng.uniform(-0.18, 0.18)
        y0 = cy - 0.34 + rng.uniform(-0.04, 0.06)
        x1 = x0 + rng.uniform(-0.14, 0.14)
        y1 = cy + rng.uniform(-0.02, 0.36)
        pts = make_curve_pts(Vector((x0, y0, -0.01)), Vector((x1, y1, 0.02)),
                             Vector((rng.uniform(-0.04, 0.04), 0.0, 0.015)), 5)
        b.add_tube(pts, [0.008, 0.0065, 0.0055, 0.0045, 0.0035], 5, col_stem, col_stem, smooth=0.22)
        # Palmate rosette of 5-7 narrow pointed leaflets at the tip of each stalk
        n_pet = rng.randint(5, 7)
        tip = pts[-1]
        for k in range(n_pet):
            ang = (math.tau * k) / n_pet + rng.uniform(-0.22, 0.22)
            ldir = Vector((math.cos(ang), math.sin(ang), rng.uniform(0.06, 0.25))).normalized()
            cb, ct = jitter_col(col_leaf_b, rng, 0.012), jitter_col(col_leaf_t, rng, 0.018)
            add_rounded_leaf(b, tip, ldir, rng.uniform(-0.25, 0.25),
                             rng.uniform(0.065, 0.105), rng.uniform(0.024, 0.036),
                             cb, ct, pointed=True, trans=0.62, smooth=0.30)


def build_palo_verde_bloom_cloud(b, rng, cx, cy, col_twig, pal_pairs):
    """Dense, lush, feathery golden-orange Palo Verde floral spray cloud (~38-44% cov, NOT sparse polka dots!)."""
    max_r = 0.465

    def add_floral_spray(p0, direction, length, r0):
        side = Vector((-direction.y, direction.x, 0.0))
        p1 = p0 + direction * length + Vector((0, 0, rng.uniform(-0.006, 0.014)))
        dx, dy = p1.x - cx, p1.y - cy
        d = math.hypot(dx, dy)
        if d > max_r:
            p1 = Vector((cx + dx * (max_r / d), cy + dy * (max_r / d), p1.z))
        pts = make_curve_pts(p0, p1, side * rng.uniform(-0.04, 0.04) + Vector((0, 0, 0.008)), 5)
        b.add_tube(pts, [r0 * (1 - i / 4.0) + 0.0012 * (i / 4.0) for i in range(5)], 4, col_twig, col_twig, smooth=0.14)
        # Pack tiny delicate marigold-orange flower clusters & subtle olive micro-leaflets densely along spray
        n_nodes = max(7, int((p1 - p0).length * 42))
        for ni in range(n_nodes):
            u = min(0.98, max(0.08, (ni + rng.uniform(0.0, 0.7)) / n_nodes))
            fi = u * 4.0
            idx = min(3, int(fi))
            pt = pts[idx].lerp(pts[idx + 1], fi - idx)
            tang = (pts[idx + 1] - pts[idx]).normalized()
            hd = math.atan2(tang.y, tang.x)
            for sgn in (-1.0, 1.0):
                for _ in range(2):
                    ang = hd + sgn * rng.uniform(0.35, 1.35) + rng.uniform(-0.25, 0.25)
                    off = Vector((math.cos(ang), math.sin(ang), rng.uniform(-0.006, 0.020))) * rng.uniform(0.005, 0.028)
                    ldir = Vector((math.cos(ang), math.sin(ang), rng.uniform(0.06, 0.34))).normalized()
                    if rng.random() < 0.14:
                        # Subtle olive-green Palo Verde micro-leaflets inside the golden floral spray
                        cb, ct = (0.095, 0.105, 0.025), (0.145, 0.155, 0.036)
                        llen = rng.uniform(0.022, 0.034)
                        lwid = llen * 0.45
                    else:
                        cb, ct = rng.choice(pal_pairs)
                        cb, ct = jitter_col(cb, rng, 0.028), jitter_col(ct, rng, 0.035)
                        llen = rng.uniform(0.026, 0.044)
                        lwid = llen * rng.uniform(0.68, 0.92)
                    add_rounded_leaf(b, pt + off, ldir, rng.uniform(-0.4, 0.4), llen, lwid, cb, ct, pointed=False, trans=0.62, smooth=0.22)

    # 16 crisscrossing feathery floral branch sprays filling an organic airy cloud with zero center hole
    for ti in range(16):
        ang = (math.tau * ti) / 16.0 + rng.uniform(-0.18, 0.18)
        r0 = rng.uniform(0.02, 0.16)
        orig = Vector((cx + math.cos(ang + 2.2) * r0, cy + math.sin(ang + 2.2) * r0, rng.uniform(-0.014, 0.010)))
        add_floral_spray(orig, Vector((math.cos(ang), math.sin(ang), 0.0)), rng.uniform(0.34, 0.46), 0.0042)
        # Side sub-spray for feathery depth
        mid = orig + Vector((math.cos(ang), math.sin(ang), 0.006)) * rng.uniform(0.14, 0.22)
        sang = ang + (1.0 if ti % 2 == 0 else -1.0) * rng.uniform(0.55, 0.95)
        add_floral_spray(mid, Vector((math.cos(sang), math.sin(sang), 0.0)), rng.uniform(0.16, 0.26), 0.0028)


def build_desert_juniper_cloud(b, rng, cx, cy, col_twig, col_base, col_tip):
    """Full-quadrant, dense lacy feathery Utah Juniper scale-twig cloud (~36-42% cov, rich shadow depth)."""
    from bake_foliage_wave1 import populate_fine_yew_twig
    max_r = 0.470

    def clamp_pt(pt):
        dx, dy = pt.x - cx, pt.y - cy
        d = math.hypot(dx, dy)
        if d > max_r:
            s = max_r / d
            return Vector((cx + dx * s, cy + dy * s, pt.z))
        return pt

    def grow_branch(p0, direction, length, r0, depth):
        side = Vector((-direction.y, direction.x, 0.0))
        p1 = clamp_pt(p0 + direction * length + Vector((0, 0, rng.uniform(-0.008, 0.012))))
        if (p1 - p0).length < 0.042:
            return
        pts = make_curve_pts(p0, p1, side * rng.uniform(-0.035, 0.035) + Vector((0, 0, rng.uniform(0.004, 0.014))), 4 if depth < 2 else 3)
        r1 = max(0.0012, r0 * 0.65)
        if depth >= 1:
            populate_fine_yew_twig(b, pts, r0, r1, rng, col_twig, col_base, col_tip)
        else:
            b.add_tube(pts, [r0 * (1 - i / 3.0) + r1 * (i / 3.0) for i in range(4)], 4, col_twig, col_twig, smooth=0.14)
        if depth >= 3:
            return
        n_kids = 2
        for k in range(n_kids):
            u = min(0.92, max(0.28, 0.34 + 0.46 * k + rng.uniform(-0.06, 0.06)))
            fi = u * (len(pts) - 1)
            idx = min(len(pts) - 2, int(fi))
            orig = pts[idx].lerp(pts[idx + 1], fi - idx)
            tang = (pts[idx + 1] - pts[idx]).normalized()
            sgn = -1.0 if ((k + depth) % 2 == 0) else 1.0
            ang = sgn * rng.uniform(0.55, 1.08)
            ca, sa = math.cos(ang), math.sin(ang)
            ndir = Vector((tang.x * ca - tang.y * sa, tang.x * sa + tang.y * ca, 0.0)).normalized()
            grow_branch(orig, ndir, length * rng.uniform(0.64, 0.82), r1 * 0.86, depth + 1)
        if depth < 2:
            ang_c = rng.uniform(-0.34, 0.34)
            ca, sa = math.cos(ang_c), math.sin(ang_c)
            cdir = Vector((direction.x * ca - direction.y * sa, direction.x * sa + direction.y * ca, 0.0)).normalized()
            grow_branch(p1, cdir, length * rng.uniform(0.62, 0.78), r1 * 0.84, depth + 1)

    # 5 asymmetric crisscrossing juniper stems -> Goldilocks ~28-32% airy lacy filigree (NOT a solid blanket!)
    for i in range(5):
        ang = (math.tau * i) / 5.0 + rng.uniform(-0.22, 0.22)
        sx = cx + math.cos(ang + 2.3) * rng.uniform(0.08, 0.26)
        sy = cy + math.sin(ang + 2.3) * rng.uniform(0.08, 0.26)
        grow_branch(Vector((sx, sy, rng.uniform(-0.015, 0.015))), Vector((math.cos(ang), math.sin(ang), 0.0)),
                    rng.uniform(0.24, 0.30), 0.0036, 0)


def build_badlands_twig_web(b, rng, cx, cy, col_dark, col_light):
    """Goldilocks lacy tangled Badlands dry-acacia umbrella web (~24-28% cov matching retail dead_twigs=0.24, ZERO green leaves!)."""
    max_r = 0.468

    def clamp_pt(pt):
        dx, dy = pt.x - cx, pt.y - cy
        d = math.hypot(dx, dy)
        if d > max_r:
            s = max_r / d
            return Vector((cx + dx * s, cy + dy * s, pt.z))
        return pt

    def grow_twig(p0, direction, length, r0, depth):
        side = Vector((-direction.y, direction.x, 0.0))
        p1 = clamp_pt(p0 + direction * length + Vector((0, 0, rng.uniform(-0.010, 0.014))))
        if (p1 - p0).length < 0.032:
            return
        pts = make_curve_pts(p0, p1, side * rng.uniform(-0.042, 0.042) + Vector((0, 0, rng.uniform(0.004, 0.012))), 4)
        r1 = max(0.0020, r0 * 0.66)
        b.add_tube(pts, [r0 * (1 - i / 3.0) + r1 * (i / 3.0) for i in range(4)], 5 if depth < 2 else 4,
                   jitter_col(col_dark, rng, 0.018), jitter_col(col_light, rng, 0.022), smooth=0.10)
        if depth >= 3:
            # Crisp slender dry terminal twigs & fine thorns (airy see-through filigree, NOT solid mud!)
            for ti in range(3):
                u = 0.28 + 0.28 * ti
                fi = u * 3.0
                idx = min(2, int(fi))
                tp = pts[idx].lerp(pts[idx + 1], fi - idx)
                tang = (pts[idx + 1] - pts[idx]).normalized()
                for sgn in (-1.0, 1.0):
                    ang = sgn * rng.uniform(0.45, 1.10)
                    ca, sa = math.cos(ang), math.sin(ang)
                    td = Vector((tang.x * ca - tang.y * sa, tang.x * sa + tang.y * ca, rng.uniform(0.02, 0.14))).normalized()
                    b.add_needle(tp, td, Vector((0, 0, 1)), rng.uniform(0.028, 0.048), rng.uniform(0.0032, 0.0048),
                                 jitter_col(col_dark, rng, 0.018), jitter_col(col_light, rng, 0.020), trans=0.05, smooth=0.10)
            return
        n_kids = 2
        for k in range(n_kids):
            u = min(0.90, max(0.28, 0.34 + 0.44 * k + rng.uniform(-0.06, 0.06)))
            fi = u * 3.0
            idx = min(2, int(fi))
            orig = pts[idx].lerp(pts[idx + 1], fi - idx)
            tang = (pts[idx + 1] - pts[idx]).normalized()
            sgn = -1.0 if ((k + depth) % 2 == 0) else 1.0
            ang = sgn * rng.uniform(0.45, 1.02)
            ca, sa = math.cos(ang), math.sin(ang)
            ndir = Vector((tang.x * ca - tang.y * sa, tang.x * sa + tang.y * ca, 0.0)).normalized()
            grow_twig(orig, ndir, length * rng.uniform(0.64, 0.84), r1 * 0.86, depth + 1)
        if depth < 2:
            ang_c = rng.uniform(-0.34, 0.34)
            ca, sa = math.cos(ang_c), math.sin(ang_c)
            cdir = Vector((direction.x * ca - direction.y * sa, direction.x * sa + direction.y * ca, 0.0)).normalized()
            grow_twig(p1, cdir, length * rng.uniform(0.62, 0.80), r1 * 0.84, depth + 1)

    # 8 crisscrossing woody branches spanning center & rim -> crisp ~25% lacy dry-twig filigree!
    for i in range(8):
        ang = (math.tau * i) / 8.0 + rng.uniform(-0.22, 0.22)
        r_start = rng.uniform(0.02, 0.20)
        orig = Vector((cx - math.cos(ang) * r_start, cy - math.sin(ang) * r_start, rng.uniform(-0.014, 0.014)))
        grow_twig(orig, Vector((math.cos(ang), math.sin(ang), 0.0)), rng.uniform(0.26, 0.33), 0.0085, 0)


def build_jungle_atlas(scene):
    rng = random.Random(7101)
    b = BotanicalMeshBuilder("JungleTropicalAtlas")

    # Q0 (Top-Left): Ficus open tropical cloud of ~90 BOLD, BROAD, glossy deep-emerald leaves
    # Calibrated richer/deeper than washed-out sage so sunlit leaves pop sharply against dark canopy shade!
    ficus_twig = (0.068, 0.042, 0.032)
    ficus_pal = [
        ((0.024, 0.082, 0.044), (0.056, 0.148, 0.072)),  # deep glossy rainforest emerald
        ((0.018, 0.078, 0.064), (0.044, 0.138, 0.108)),  # rich tropical blue-teal variation (seen in retail!)
        ((0.030, 0.095, 0.046), (0.068, 0.166, 0.078)),  # sunlit fresh green-emerald leaf
    ]
    build_bold_ficus_cloud(b, rng, -0.50, 0.50, ficus_twig, ficus_pal, target_rosettes=24)

    # Q1 (Top-Right): ShortPalm Clean Smooth Dark Blue-Teal Banana-Paddle Frond
    # Retail palm_teal_top: sRGB [0.212, 0.388, 0.428], HSV [191deg, 51%, 43%]
    build_paddle_palm_frond(
        b, rng, cx=0.50, y0=0.05, y1=0.95, half_w=0.125,
        col_midrib=(0.125, 0.255, 0.275),
        col_blade_dark=(0.024, 0.090, 0.115),
        col_blade_light=(0.048, 0.152, 0.186),
        split_seed=7111,
    )

    # Q2 (Bottom-Left): TallPalm Clean Smooth Brighter Cyan-Teal Banana-Paddle Frond
    # Retail palm_teal_bot: sRGB [0.290, 0.533, 0.588], HSV [191deg, 51%, 59%]
    build_paddle_palm_frond(
        b, rng, cx=-0.50, y0=-0.95, y1=-0.05, half_w=0.130,
        col_midrib=(0.240, 0.420, 0.445),
        col_blade_dark=(0.050, 0.190, 0.242),
        col_blade_light=(0.088, 0.295, 0.358),
        split_seed=7112,
    )

    # Q3 (Bottom-Right): Small Tropical Base Shoot/Fern Tuft (retail small_fern_grp: lin [0.022, 0.102, 0.041])
    build_tropical_shoot_tuft(b, rng, 0.50, -0.50, (0.020, 0.085, 0.036), (0.018, 0.088, 0.034), (0.034, 0.135, 0.054))
    return b.finalize_object(scene)


def build_desert_atlas(scene):
    rng = random.Random(7201)
    b = BotanicalMeshBuilder("DesertParchedAtlas")

    # Q0 (Top-Left): Blue Palo Verde Rich Golden-Orange Blossom Sprays (deeper marigold-orange so desert sun never washes it out!)
    pv_twig = (0.115, 0.118, 0.048)
    pv_pal = [
        ((0.400, 0.122, 0.004), (0.580, 0.205, 0.009)),  # rich warm marigold-orange
        ((0.460, 0.165, 0.006), (0.640, 0.255, 0.012)),  # vibrant golden-amber tip
        ((0.310, 0.095, 0.004), (0.470, 0.160, 0.008)),  # deep burnt-ochre shadow core
    ]
    build_palo_verde_bloom_cloud(b, rng, -0.50, 0.50, pv_twig, pv_pal)

    # Q1 (Top-Right): Utah Juniper A-C Full-Tile Lacy Golden-Olive Scale-Twig Cloud (deeper value -> crisp dark desert shadows!)
    build_desert_juniper_cloud(b, rng, 0.50, 0.50, (0.056, 0.044, 0.014), (0.068, 0.052, 0.008), (0.128, 0.098, 0.014))

    # Q2 (Bottom-Left): Utah Juniper D Full-Tile Lacy Deep Olive-Sage Scale-Twig Cloud
    build_desert_juniper_cloud(b, rng, -0.50, -0.50, (0.032, 0.034, 0.011), (0.034, 0.038, 0.009), (0.066, 0.072, 0.016))

    # Q3 (Bottom-Right): Blue Palo Verde A Bare Dead Olive-Grey Branch Fork (ZERO blooms/leaves!)
    add_bare_twig_quad(b, rng, 0.04, 0.96, -0.96, -0.04, (0.088, 0.095, 0.054), (0.125, 0.132, 0.078), dense=False)
    return b.finalize_object(scene)


def build_badlands_atlas(scene):
    rng = random.Random(7301)
    b = BotanicalMeshBuilder("BadlandsParchedAtlas")
    # Sun-bleached warm taupe-brown Badlands twigs matching retail dead_twigs HSV [29deg, 25%, 52%] (NOT dark chocolate mud!)
    d_dark, d_light = (0.175, 0.132, 0.092), (0.285, 0.222, 0.165)
    # Q0, Q1, Q2: Crisp lacy ~25% tangled dry-acacia umbrella webs (see-through filigree, ZERO green leaves!)
    build_badlands_twig_web(b, rng, -0.50, 0.50, d_dark, d_light)
    build_badlands_twig_web(b, rng,  0.50, 0.50, (0.195, 0.148, 0.106), (0.305, 0.242, 0.184))
    build_badlands_twig_web(b, rng, -0.50, -0.50, (0.160, 0.120, 0.084), (0.265, 0.205, 0.150))
    add_bare_twig_quad(b, rng,  0.04,  0.96, -0.96, -0.04, (0.200, 0.160, 0.125), (0.275, 0.225, 0.178), dense=True)
    return b.finalize_object(scene)


def bake_wave2_atlas(name):
    os.makedirs(TEX_DIR, exist_ok=True)
    prefix = f"ucuTxrTree_{name}"
    print(f"\n=== Baking Wave 2 2K atlas: {prefix} ===")
    scene = reset_scene()
    if name == "jungle_tropical":
        obj = build_jungle_atlas(scene)
    elif name == "desert_parched":
        obj = build_desert_atlas(scene)
    elif name == "badlands_parched":
        obj = build_badlands_atlas(scene)
    else:
        raise ValueError(name)

    print(f"  3D botanical mesh: {len(obj.data.vertices)} verts, {len(obj.data.polygons)} polys")
    tmp_alb = os.path.join(TEX_DIR, f"_tmp_{prefix}_alb.png")
    tmp_nrm = os.path.join(TEX_DIR, f"_tmp_{prefix}_nrm.png")
    tmp_amb = os.path.join(TEX_DIR, f"_tmp_{prefix}_amb.png")
    tmp_pbr = os.path.join(TEX_DIR, f"_tmp_{prefix}_pbr.png")

    render_pass(scene, obj, "alb", tmp_alb, samples=6,  raw=False)
    render_pass(scene, obj, "nrm", tmp_nrm, samples=6,  raw=True)
    render_pass(scene, obj, "amb", tmp_amb, samples=12, raw=True)
    render_pass(scene, obj, "pbr", tmp_pbr, samples=6,  raw=True)

    alb = load_png_rgba(tmp_alb)
    nrm = load_png_rgba(tmp_nrm)
    amb = load_png_rgba(tmp_amb)
    pbr = load_png_rgba(tmp_pbr)

    alpha = alb[..., 3].copy()
    print(f"  Alpha coverage (>0.42): {float((alpha > 0.42).mean()) * 100.0:.1f}%")
    h2, w2 = alb.shape[0] // 2, alb.shape[1] // 2
    for qn, qimg in [("Q0_TL", alb[h2:, :w2]), ("Q1_TR", alb[h2:, w2:]), ("Q2_BL", alb[:h2, :w2]), ("Q3_BR", alb[:h2, w2:])]:
        qm = qimg[..., 3] > 0.45
        if qm.sum() > 20:
            med = np.median(qimg[qm, :3], axis=0)
            hsv = colorsys.rgb_to_hsv(float(med[0]), float(med[1]), float(med[2]))
            print(f"    {qn}: cov={qm.mean()*100:4.1f}% med_sRGB=[{med[0]:.3f},{med[1]:.3f},{med[2]:.3f}] HSV=[{hsv[0]*360:5.1f}deg,{hsv[1]*100:4.1f}%,{hsv[2]*100:4.1f}%]")

    alb_d = dilate_rgb(alb, alpha, iterations=32)
    alb_d[..., 3] = alpha
    save_png_rgba(os.path.join(TEX_DIR, f"{prefix}_alb.png"), alb_d)

    nrm_d = dilate_rgb(nrm, alpha, iterations=32)
    nrm_d[..., 3] = 1.0
    nx, ny, nz = nrm_d[..., 0] * 2 - 1, nrm_d[..., 1] * 2 - 1, np.maximum(0.05, nrm_d[..., 2] * 2 - 1)
    inv_l = 1.0 / np.sqrt(nx * nx + ny * ny + nz * nz + 1e-8)
    nrm_d[..., 0] = nx * inv_l * 0.5 + 0.5
    nrm_d[..., 1] = ny * inv_l * 0.5 + 0.5
    nrm_d[..., 2] = nz * inv_l * 0.5 + 0.5
    zero_n = (nrm_d[..., 0] < 0.01) & (nrm_d[..., 1] < 0.01) & (nrm_d[..., 2] < 0.05)
    nrm_d[zero_n] = (0.5, 0.5, 1.0, 1.0)
    save_png_rgba(os.path.join(TEX_DIR, f"{prefix}_nrm.png"), nrm_d)

    amb_d = dilate_rgb(amb, alpha, iterations=32)
    amb_d[..., 3] = 1.0
    save_png_rgba(os.path.join(TEX_DIR, f"{prefix}_amb.png"), amb_d)

    pbr_d = dilate_rgb(pbr, alpha, iterations=32)
    mtl = np.zeros_like(pbr_d)
    mtl[..., 3] = np.clip(pbr_d[..., 1], 0.08, 0.45)
    save_png_rgba(os.path.join(TEX_DIR, f"{prefix}_mtl.png"), mtl)

    trs = np.ones_like(pbr_d)
    tv = np.clip(pbr_d[..., 0], 0.0, 0.90)
    trs[..., 0], trs[..., 1], trs[..., 2] = tv, tv, tv
    save_png_rgba(os.path.join(TEX_DIR, f"{prefix}_trs.png"), trs)

    for p in (tmp_alb, tmp_nrm, tmp_amb, tmp_pbr):
        if os.path.exists(p):
            os.remove(p)
    print(f"  Wrote {prefix}_{{alb,nrm,mtl,amb,trs}}.png")


if __name__ == "__main__":
    only = None
    if "--" in sys.argv:
        extra = sys.argv[sys.argv.index("--") + 1:]
        if extra:
            only = set(extra)
    for atlas_name in ("jungle_tropical", "desert_parched", "badlands_parched"):
        if only is not None and atlas_name not in only:
            continue
        bake_wave2_atlas(atlas_name)
    print("\nAll Wave 2 2K foliage atlases baked successfully.")
