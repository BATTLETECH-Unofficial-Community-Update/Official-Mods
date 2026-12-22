"""
UCU-Environment: Headless Blender 5.3 Cycles 2K PBR Foliage Atlas Baker for Wave 1
Forest Biomes (Lowlands Spring/Fall + Tundra Frozen + Polar Frozen).

Generates 4 calibrated 2048x2048 4-quadrant PBR atlases matching retail_profiles_wave1.json:
  - ucuTxrTree_lowland_spring_{alb,nrm,mtl,amb,trs}.png
  - ucuTxrTree_lowland_fall_{alb,nrm,mtl,amb,trs}.png
      Q0 (TL): Alder rounded toothed leaf spray
      Q1 (TR): Elm serrated oval-leaf arching spray
      Q2 (BL): Yew feathery flat-needle spray
      Q3 (BR): Bare weathered deciduous branch fork (ZERO leaves -> tallElm_shapeA)
  - ucuTxrTree_tundra_frozen_{alb,nrm,mtl,amb,trs}.png
      Q0 (TL): Snow-frosted boreal pine bough (~35% frosted snow tips over deep evergreen)
      Q1 (TR): Frosted winter Alder (dried winter-bronze leaves with frost dusting)
      Q2 (BL): Frosted winter Elm (dried winter-tan leaves with frost/snow dusting)
      Q3 (BR): Weathered tundra dead twig spray (ZERO leaves -> deadWood_tundra_shapeB, tallElm_shapeA)
  - ucuTxrTree_polar_frozen_{alb,nrm,mtl,amb,trs}.png
      Q0 (TL): Heavily snow-laden polar pine main bough (~72% snow over dark pine core)
      Q1 (TR): Heavily snow-laden polar pine crown rosette (~75% snow over dark core)
      Q2 (BL): Bare snow-frosted Polar Birch twig fork (ZERO leaves -> birch_polar_shapeA)
      Q3 (BR): Weathered polar dead twig spray (ZERO leaves)

Usage:
  blender -b --python art/bake_foliage_wave1.py
"""
import colorsys
import math
import os
import random
import sys
import bpy
import bmesh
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


def add_rounded_leaf(b, origin, direction, roll, length, width, col_base, col_tip,
                     pointed=False, trans=0.68, smooth=0.25):
    """3D curved botanical leaf (rounded Alder leaf when pointed=False, serrated Elm leaf when pointed=True)."""
    d = direction.normalized()
    side = d.cross(Vector((0, 0, 1)))
    if side.length < 1e-4:
        side = d.cross(Vector((1, 0, 0)))
    side.normalize()
    up = side.cross(d).normalized()
    cr, sr = math.cos(roll), math.sin(roll)
    side, up = side * cr + up * sr, -side * sr + up * cr

    # Leaf profile: 5 stations along length with realistic midrib crease
    if pointed:  # Elm: asymmetric oval tapering to a crisp serrated point
        stations = [(0.0, 0.06), (0.25, 0.72), (0.55, 1.00), (0.80, 0.62), (1.0, 0.04)]
    else:        # Alder: broad rounded obovate leaf with blunt/notched tip
        stations = [(0.0, 0.12), (0.28, 0.80), (0.62, 1.00), (0.86, 0.78), (1.0, 0.22)]

    spine_vs, left_vs, right_vs = [], [], []
    for u, wf in stations:
        arch = math.sin(u * math.pi) * length * 0.07
        p_c = origin + d * (u * length) + up * arch
        hw = 0.5 * width * wf
        cup = hw * 0.16
        spine_vs.append(b.bm.verts.new(p_c))
        left_vs.append(b.bm.verts.new(p_c - side * hw + up * cup))
        right_vs.append(b.bm.verts.new(p_c + side * hw + up * cup))

    for i in range(len(stations) - 1):
        u = 0.5 * (stations[i][0] + stations[i + 1][0])
        col = tuple(col_base[k] * (1 - u) + col_tip[k] * u for k in range(3))
        b.add_face((spine_vs[i], left_vs[i], left_vs[i + 1], spine_vs[i + 1]), col, trans, smooth)
        b.add_face((spine_vs[i], spine_vs[i + 1], right_vs[i + 1], right_vs[i]), col, trans, smooth)


def populate_broadleaf_twig(b, pts, r0, r1, rng, col_twig, pal_pairs, pointed,
                            leaf_scale=1.0, density=34, frost_prob=0.0, frost_col=(0.62, 0.64, 0.66)):
    n = len(pts)
    rads = [r0 * (1 - i / max(1, n - 1)) + r1 * (i / max(1, n - 1)) for i in range(n)]
    b.add_tube(pts, rads, 5, col_twig, col_twig, smooth=0.14)
    total_len = sum((pts[i + 1] - pts[i]).length for i in range(n - 1))
    num = max(6, int(total_len * density))
    for i in range(num):
        u = min(0.98, max(0.08, (i + rng.uniform(0.0, 0.85)) / num))
        fi = u * (n - 1)
        idx = min(n - 2, int(fi))
        p = pts[idx].lerp(pts[idx + 1], fi - idx)
        tang = (pts[idx + 1] - pts[idx]).normalized()
        sgn = 1.0 if (i % 2 == 0) else -1.0
        ang = sgn * rng.uniform(0.35, 1.25)
        ca, sa = math.cos(ang), math.sin(ang)
        ldir = Vector((tang.x * ca - tang.y * sa, tang.x * sa + tang.y * ca, rng.uniform(0.08, 0.42))).normalized()
        cb, ct = rng.choice(pal_pairs)
        cb, ct = jitter_col(cb, rng, 0.022), jitter_col(ct, rng, 0.028)
        tr = rng.uniform(0.55, 0.72)
        if frost_prob > 0.0 and rng.random() < frost_prob:
            blend = rng.uniform(0.45, 0.88)
            cb = tuple(cb[k] * (1 - blend) + frost_col[k] * blend for k in range(3))
            ct = tuple(ct[k] * (1 - blend) + frost_col[k] * blend for k in range(3))
            tr *= (1.0 - 0.7 * blend)
        llen = rng.uniform(0.11, 0.16) * leaf_scale
        lwid = llen * (rng.uniform(0.56, 0.68) if pointed else rng.uniform(0.76, 0.92))
        add_rounded_leaf(b, p + Vector((0, 0, rng.uniform(-0.012, 0.04))), ldir,
                         rng.uniform(-0.4, 0.4), llen, lwid, cb, ct, pointed=pointed, trans=tr)


def populate_fine_yew_twig(b, pts, r0, r1, rng, col_twig, col_base, col_tip):
    """Delicate fine-scale feathery Yew twiglet (thin foliage-tinted stem + tiny 2-rank needles)."""
    n = len(pts)
    rads = [r0 * (1 - i / max(1, n - 1)) + r1 * (i / max(1, n - 1)) for i in range(n)]
    b.add_tube(pts, rads, 4, col_twig, col_twig, smooth=0.14)
    total_len = sum((pts[i + 1] - pts[i]).length for i in range(n - 1))
    num = max(6, int(total_len * 220))
    for i in range(num):
        u = min(0.99, max(0.05, (i + rng.uniform(-0.22, 0.22)) / num))
        fi = u * (n - 1)
        idx = min(n - 2, int(fi))
        p = pts[idx].lerp(pts[idx + 1], fi - idx)
        tang = (pts[idx + 1] - pts[idx]).normalized()
        taper = 1.0 - 0.35 * max(0.0, (u - 0.65) / 0.35)
        for sgn in (-1.0, 1.0):
            ang = sgn * rng.uniform(0.62, 1.12)
            ca, sa = math.cos(ang), math.sin(ang)
            ndir = Vector((tang.x * ca - tang.y * sa, tang.x * sa + tang.y * ca, rng.uniform(0.03, 0.24))).normalized()
            cb = jitter_col(col_base, rng, 0.015)
            ct = jitter_col(col_tip, rng, 0.022)
            nlen = rng.uniform(0.022, 0.035) * taper
            nwid = rng.uniform(0.0040, 0.0054)
            b.add_needle(p, ndir, Vector((0, 0, 1)), nlen, nwid, cb, ct, trans=0.68, smooth=0.26)


def build_lacy_yew_cloud(b, rng, cx, cy, col_twig, col_base, col_tip):
    """Non-radial, lacy recursively branching 3D Yew twig cloud with airy interior porosity."""
    max_r = 0.445

    def clamp_pt(pt):
        dx, dy = pt.x - cx, pt.y - cy
        d = math.hypot(dx, dy)
        if d > max_r:
            s = max_r / d
            return Vector((cx + dx * s, cy + dy * s, pt.z))
        return pt

    def grow_branch(p0, direction, length, r0, depth):
        side = Vector((-direction.y, direction.x, 0.0))
        p1 = clamp_pt(p0 + direction * length + Vector((0, 0, rng.uniform(-0.006, 0.010))))
        if (p1 - p0).length < 0.045:
            return
        curve = side * rng.uniform(-0.032, 0.032) + Vector((0, 0, rng.uniform(0.003, 0.012)))
        pts = make_curve_pts(p0, p1, curve, 4 if depth < 2 else 3)
        r1 = max(0.0011, r0 * 0.64)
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
            ang = sgn * rng.uniform(0.58, 1.12)
            ca, sa = math.cos(ang), math.sin(ang)
            ndir = Vector((tang.x * ca - tang.y * sa, tang.x * sa + tang.y * ca, 0.0)).normalized()
            klen = length * rng.uniform(0.64, 0.84)
            grow_branch(orig, ndir, klen, r1 * 0.85, depth + 1)
        if depth < 2:
            ang_c = rng.uniform(-0.36, 0.36)
            ca, sa = math.cos(ang_c), math.sin(ang_c)
            cdir = Vector((direction.x * ca - direction.y * sa, direction.x * sa + direction.y * ca, 0.0)).normalized()
            grow_branch(p1, cdir, length * rng.uniform(0.62, 0.78), r1 * 0.82, depth + 1)

    # Launch 4 well-spaced asymmetric meandering shoots so the entire cloud stays airy & lacy (no solid core!)
    seeds = [
        (cx - 0.14, cy - 0.28,  0.95),
        (cx + 0.24, cy - 0.14,  2.45),
        (cx + 0.12, cy + 0.26, -2.10),
        (cx - 0.26, cy + 0.12, -0.55),
    ]
    for sx, sy, ang in seeds:
        d = Vector((math.cos(ang), math.sin(ang), 0.0))
        grow_branch(Vector((sx, sy, rng.uniform(-0.015, 0.015))), d, rng.uniform(0.22, 0.27), 0.0034, 0)


def build_lacy_broadleaf_cloud(b, rng, cx, cy, col_twig, pal_pairs, pointed, target_clusters=82):
    """Airy, lacy cloud of ~260-320 SMALL botanical leaves in 3-5 leaf sprigs along fine dark twigs."""
    max_r = 0.435

    def add_sprig_cluster(pos, heading, n_leaves):
        # Tiny 3-5 leaf rosette/sprig at twig node
        for k in range(n_leaves):
            ang = heading + (math.tau * k) / max(1, n_leaves) + rng.uniform(-0.35, 0.35)
            ldir = Vector((math.cos(ang), math.sin(ang), rng.uniform(0.05, 0.34))).normalized()
            cb, ct = rng.choice(pal_pairs)
            cb, ct = jitter_col(cb, rng, 0.018), jitter_col(ct, rng, 0.024)
            llen = rng.uniform(0.036, 0.055) if pointed else rng.uniform(0.034, 0.052)
            lwid = llen * (rng.uniform(0.62, 0.76) if pointed else rng.uniform(0.80, 0.96))
            offset = ldir * rng.uniform(0.004, 0.014) + Vector((0, 0, rng.uniform(-0.010, 0.025)))
            add_rounded_leaf(b, pos + offset, ldir, rng.uniform(-0.35, 0.35), llen, lwid,
                             cb, ct, pointed=pointed, trans=rng.uniform(0.56, 0.72), smooth=0.24)

    # Generate organic wandering fine twigs with airy sky-gap spacing (Poisson-like rejection for clusters)
    placed_clusters = []

    def try_place_cluster(pt, heading):
        dx, dy = pt.x - cx, pt.y - cy
        if math.hypot(dx, dy) > max_r - 0.045:
            return False
        # Leave organic airy gaps so coverage stays ~42-48% like retail!
        min_d = 0.058 if pointed else 0.062
        for prev in placed_clusters:
            if (pt - prev).length < min_d:
                return False
        placed_clusters.append(pt.copy())
        add_sprig_cluster(pt, heading, rng.randint(3, 5))
        return True

    # Build 14 fine curving meandering twiglets spanning the cloud organically (no central hub!)
    for ti in range(14):
        ang0 = (math.tau * ti) / 14.0 + rng.uniform(-0.22, 0.22)
        r_start = rng.uniform(0.04, 0.19)
        p0 = Vector((cx + math.cos(ang0 + 1.8) * r_start, cy + math.sin(ang0 + 1.8) * r_start, rng.uniform(-0.018, 0.012)))
        r_end = rng.uniform(0.32, 0.41)
        p1 = Vector((cx + math.cos(ang0) * r_end, cy + math.sin(ang0) * r_end, rng.uniform(0.002, 0.024)))
        side = Vector((-(p1.y - p0.y), p1.x - p0.x, 0.0))
        if side.length > 1e-4:
            side.normalize()
        pts = make_curve_pts(p0, p1, side * rng.uniform(-0.065, 0.065) + Vector((0, 0, 0.012)), 6)
        b.add_tube(pts, [0.0042 * (1 - i / 5.0) + 0.0014 * (i / 5.0) for i in range(6)], 4, col_twig, col_twig, smooth=0.12)
        for u in (0.18, 0.36, 0.54, 0.72, 0.88, 0.98):
            fi = u * 5.0
            idx = min(4, int(fi))
            pt = pts[idx].lerp(pts[idx + 1], fi - idx)
            tang = (pts[idx + 1] - pts[idx]).normalized()
            hd = math.atan2(tang.y, tang.x)
            try_place_cluster(pt + side * rng.uniform(-0.022, 0.022), hd)
            # Small forked side twiglet with a leaf sprig
            if u in (0.36, 0.65, 0.72) and len(placed_clusters) < target_clusters:
                sgn = 1.0 if ((ti + int(u * 10)) % 2 == 0) else -1.0
                sang = hd + sgn * rng.uniform(0.65, 1.15)
                stip = pt + Vector((math.cos(sang), math.sin(sang), 0.01)) * rng.uniform(0.065, 0.115)
                if math.hypot(stip.x - cx, stip.y - cy) < max_r - 0.04:
                    spts = make_curve_pts(pt, stip, Vector((0, 0, 0.006)), 3)
                    b.add_tube(spts, [0.0024, 0.0018, 0.0012], 4, col_twig, col_twig, smooth=0.12)
                    try_place_cluster(stip, sang)

    # Fill any remaining quota with organic twig-linked clusters near the middle/edge (keeping airy voids!)
    attempts = 0
    while len(placed_clusters) < target_clusters and attempts < 400:
        attempts += 1
        ang = rng.uniform(0.0, math.tau)
        rad = (rng.random() ** 0.58) * (max_r - 0.05)
        pt = Vector((cx + math.cos(ang) * rad, cy + math.sin(ang) * rad, rng.uniform(-0.012, 0.024)))
        try_place_cluster(pt, rng.uniform(0.0, math.tau))


def populate_snow_pine_shoot(b, pts, r0, r1, rng, col_twig, col_base, col_tip,
                             snow_threshold=0.58, snow_col=(0.64, 0.67, 0.70), snow_puff=0.0):
    """Boreal conifer shoot with realistic snow accumulation on outer tips & upper needle beds."""
    n = len(pts)
    rads = [r0 * (1 - i / max(1, n - 1)) + r1 * (i / max(1, n - 1)) for i in range(n)]
    b.add_tube(pts, rads, 5, col_twig, col_twig, smooth=0.12)
    total_len = sum((pts[i + 1] - pts[i]).length for i in range(n - 1))
    num = max(12, int(total_len * 100))
    for i in range(num):
        u = min(0.99, max(0.05, (i + rng.uniform(-0.2, 0.2)) / num))
        fi = u * (n - 1)
        idx = min(n - 2, int(fi))
        p = pts[idx].lerp(pts[idx + 1], fi - idx)
        tang = (pts[idx + 1] - pts[idx]).normalized()
        # Snow builds up toward outer tips (u > snow_threshold) and upper needles
        snow_w = max(0.0, min(1.0, (u - snow_threshold) / max(0.18, 1.0 - snow_threshold)))
        for sgn in (-1.0, 1.0):
            ang = sgn * rng.uniform(0.45, 1.08)
            ca, sa = math.cos(ang), math.sin(ang)
            ndir = Vector((tang.x * ca - tang.y * sa, tang.x * sa + tang.y * ca, rng.uniform(0.05, 0.30))).normalized()
            sw = max(0.0, min(1.0, snow_w + rng.uniform(-0.18, 0.22)))
            if sw > 0.35:
                cb = tuple(col_base[k] * (1 - sw * 0.75) + snow_col[k] * (sw * 0.75) for k in range(3))
                ct = tuple(col_tip[k] * (1 - sw) + snow_col[k] * sw for k in range(3))
                tr = 0.55 * (1.0 - 0.85 * sw)
                sm = 0.25 + 0.12 * sw
                nwid = 0.0115 * (1.0 + 0.55 * sw * snow_puff)
            else:
                cb = jitter_col(col_base, rng, 0.012)
                ct = jitter_col(col_tip, rng, 0.018)
                tr = 0.55
                sm = 0.25
                nwid = 0.0110
            b.add_needle(p, ndir, Vector((0, 0, 1)), rng.uniform(0.072, 0.102), nwid, cb, ct, trans=tr, smooth=sm)
        # Sculpted puffy snow mounds on heavily snow-laden polar shoots!
        if snow_puff > 0.45 and snow_w > 0.25 and (i % 3 == 0):
            rad_s = rng.uniform(0.016, 0.032) * (0.6 + 0.6 * snow_w)
            sc = jitter_col(snow_col, rng, 0.03)
            b.add_sphere(p + Vector((rng.uniform(-0.025, 0.025), rng.uniform(-0.025, 0.025), 0.022)),
                         rad_s, sc, trans=0.06, smooth=0.32)


def add_bare_twig_quad(b, rng, qx_min, qx_max, qy_min, qy_max, col_base, col_tip, dense=False):
    """Build a crisp 3D forked bare branch spray (ZERO leaves, trans=0) inside a quadrant."""
    cx = 0.5 * (qx_min + qx_max)
    root = Vector((cx, qy_min + 0.05, -0.02))

    def recurse(p0, p1, r0, r1, depth):
        mid_off = Vector((rng.uniform(-0.035, 0.035), rng.uniform(-0.025, 0.025), rng.uniform(0.008, 0.025)))
        pts = make_curve_pts(p0, p1, mid_off, 5)
        rads = [r0 * (1 - t / 4.0) + r1 * (t / 4.0) for t in range(5)]
        b.add_tube(pts, rads, 6 if depth == 0 else 5, col_base, col_tip, smooth=0.11)
        if depth >= 2:
            return
        nsub = (4 if dense else 3) if depth == 0 else 2
        for k in range(nsub):
            u = min(0.92, max(0.22, 0.26 + 0.62 * (k / max(1, nsub - 1)) + rng.uniform(-0.04, 0.04)))
            fi = u * 4.0
            idx = min(3, int(fi))
            orig = pts[idx].lerp(pts[idx + 1], fi - idx)
            d = (p1 - p0).normalized()
            sgn = -1.0 if (k % 2 == 0) else 1.0
            ang = sgn * rng.uniform(0.38, 0.92)
            ca, sa = math.cos(ang), math.sin(ang)
            sd = Vector((d.x * ca - d.y * sa, d.x * sa + d.y * ca, rng.uniform(-0.03, 0.08))).normalized()
            slen = (p1 - p0).length * rng.uniform(0.40, 0.60) * (0.72 ** depth)
            tip = orig + sd * slen
            tip.x = max(qx_min + 0.04, min(qx_max - 0.04, tip.x))
            tip.y = max(qy_min + 0.04, min(qy_max - 0.04, tip.y))
            recurse(orig, tip, r0 * 0.58, max(0.0024, r1 * 0.65), depth + 1)

    recurse(root, Vector((cx + 0.01, qy_max - 0.08, 0.03)), 0.017, 0.0040, 0)
    recurse(Vector((cx, qy_min + 0.22, -0.01)), Vector((qx_min + 0.12, qy_min + 0.56, 0.02)), 0.012, 0.0034, 1)
    recurse(Vector((cx, qy_min + 0.26, -0.01)), Vector((qx_max - 0.12, qy_min + 0.58, 0.02)), 0.012, 0.0034, 1)
    recurse(Vector((cx, qy_min + 0.48, 0.01)), Vector((qx_min + 0.18, qy_max - 0.10, 0.03)), 0.009, 0.0028, 1)
    recurse(Vector((cx, qy_min + 0.50, 0.01)), Vector((qx_max - 0.18, qy_max - 0.09, 0.03)), 0.009, 0.0028, 1)


def build_lowland_atlas(scene, season):
    rng = random.Random(6101 if season == "spring" else 6102)
    b = BotanicalMeshBuilder(f"LowlandAtlas_{season}")

    if season == "spring":
        # Calibrated directly to retail_profiles_wave1.json lowland_spring linear RGB targets
        twig_col = (0.072, 0.062, 0.038)
        yew_twig = (0.058, 0.052, 0.012)
        alder_pal = [
            ((0.088, 0.056, 0.018), (0.138, 0.092, 0.028)),  # warm bronze-olive alder (HSV ~39deg)
            ((0.078, 0.054, 0.018), (0.124, 0.088, 0.028)),
            ((0.056, 0.066, 0.022), (0.094, 0.105, 0.034)),  # subtle muted green variation seen in retail
            ((0.104, 0.064, 0.019), (0.152, 0.098, 0.030)),
        ]
        elm_pal = [
            ((0.092, 0.098, 0.014), (0.158, 0.166, 0.024)),  # warm sunlit moss-olive elm (HSV ~60deg)
            ((0.108, 0.112, 0.016), (0.178, 0.184, 0.027)),
            ((0.078, 0.086, 0.013), (0.136, 0.146, 0.022)),
        ]
        yew_base, yew_tip = (0.080, 0.072, 0.005), (0.152, 0.136, 0.009)  # warm feathery yellow-olive yew (HSV ~55deg)
        bare_b, bare_t = (0.135, 0.135, 0.115), (0.175, 0.175, 0.152)
    else:
        twig_col = (0.058, 0.048, 0.036)
        yew_twig = (0.044, 0.038, 0.012)
        alder_pal = [
            ((0.088, 0.025, 0.014), (0.138, 0.043, 0.022)),  # deep crimson-burgundy fall alder (HSV ~16deg)
            ((0.070, 0.022, 0.012), (0.116, 0.037, 0.019)),
            ((0.062, 0.030, 0.013), (0.105, 0.050, 0.020)),
        ]
        elm_pal = [
            ((0.125, 0.052, 0.010), (0.215, 0.092, 0.018)),  # warm golden-ochre/rust fall elm (HSV ~32deg)
            ((0.105, 0.048, 0.010), (0.185, 0.082, 0.016)),
            ((0.088, 0.058, 0.012), (0.152, 0.098, 0.020)),
        ]
        yew_base, yew_tip = (0.054, 0.046, 0.007), (0.102, 0.086, 0.013)  # muted olive-bronze fall yew
        bare_b, bare_t = (0.082, 0.084, 0.068), (0.112, 0.114, 0.095)

    # Q0 (Top-Left): Lacy airy cloud of ~280 tiny rounded Alder leaves on fine dark twigs
    build_lacy_broadleaf_cloud(b, rng, -0.50, 0.50, twig_col, alder_pal, pointed=False, target_clusters=78)

    # Q1 (Top-Right): Lacy airy cloud of ~300 tiny serrated Elm leaves on fine dark twigs
    build_lacy_broadleaf_cloud(b, rng, 0.50, 0.50, twig_col, elm_pal, pointed=True, target_clusters=82)

    # Q2 (Bottom-Left): Non-radial recursively branching lacy feathery Yew twig network (NO palm wheel!)
    build_lacy_yew_cloud(b, rng, -0.50, -0.50, yew_twig, yew_base, yew_tip)

    # Q3 (Bottom-Right): Bare weathered deciduous branch fork (ZERO leaves -> tallElm_shapeA)
    add_bare_twig_quad(b, rng, 0.04, 0.96, -0.96, -0.04, bare_b, bare_t, dense=False)
    return b.finalize_object(scene)


def build_tundra_atlas(scene):
    rng = random.Random(6201)
    b = BotanicalMeshBuilder("TundraFrozenAtlas")

    twig_col = (0.125, 0.118, 0.105)
    # Q0 (Top-Left): Tundra SnowPine — deep dark evergreen needles + frosted white outer tips (~35%)
    tp_base = (0.015, 0.024, 0.009)
    tp_tip  = (0.034, 0.048, 0.014)
    snow_c  = (0.64, 0.67, 0.70)
    q0_root = Vector((-0.50, 0.08, -0.02))
    q0_tip  = Vector((-0.50, 0.90, 0.04))
    main_pts = make_curve_pts(q0_root, q0_tip, Vector((0.02, 0.0, 0.025)), 7)
    populate_snow_pine_shoot(b, main_pts, 0.015, 0.004, rng, twig_col, tp_base, tp_tip,
                             snow_threshold=0.58, snow_col=snow_c, snow_puff=0.35)
    for t_pos, sgn, dx, dy in [
        (0.16, -1, 0.34, 0.18), (0.18, +1, 0.33, 0.17),
        (0.34, -1, 0.37, 0.22), (0.36, +1, 0.36, 0.21),
        (0.52, -1, 0.32, 0.22), (0.54, +1, 0.31, 0.21),
        (0.70, -1, 0.23, 0.18), (0.72, +1, 0.22, 0.17),
    ]:
        fi = t_pos * 6.0
        idx = min(5, int(fi))
        orig = main_pts[idx].lerp(main_pts[idx + 1], fi - idx)
        end = orig + Vector((sgn * dx, dy, 0.02))
        end.x = max(-0.91, min(-0.09, end.x))
        end.y = min(0.91, end.y)
        populate_snow_pine_shoot(b, make_curve_pts(orig, end, Vector((0, 0.02, 0.02)), 5),
                                 0.009, 0.003, rng, twig_col, tp_base, tp_tip,
                                 snow_threshold=0.55, snow_col=snow_c, snow_puff=0.35)

    # Q1 (Top-Right): Tundra Frosted Alder — dried winter-bronze leaves dusted with frost
    alder_tnd = [
        ((0.100, 0.060, 0.024), (0.155, 0.095, 0.042)),
        ((0.082, 0.052, 0.022), (0.132, 0.082, 0.036)),
    ]
    q1_c = Vector((0.50, 0.50, -0.02))
    for i in range(9):
        ang = (math.tau * i) / 9.0 + rng.uniform(-0.16, 0.16)
        rad = rng.uniform(0.26, 0.36)
        tip = q1_c + Vector((math.cos(ang) * rad, math.sin(ang) * rad, rng.uniform(0.01, 0.05)))
        populate_broadleaf_twig(b, make_curve_pts(q1_c, tip, Vector((rng.uniform(-0.03, 0.03), rng.uniform(-0.03, 0.03), 0.02)), 4),
                                0.009, 0.003, rng, twig_col, alder_tnd, pointed=False, leaf_scale=0.92,
                                density=42, frost_prob=0.22, frost_col=(0.60, 0.62, 0.65))

    # Q2 (Bottom-Left): Tundra Frosted Elm — winter-tan dried leaves with heavier frost/snow patches
    elm_tnd = [
        ((0.125, 0.082, 0.048), (0.195, 0.132, 0.085)),
        ((0.102, 0.068, 0.042), (0.165, 0.112, 0.072)),
    ]
    q2_root = Vector((-0.50, -0.90, -0.02))
    for p0, p1 in [
        (q2_root, Vector((-0.51, -0.16, 0.03))),
        (Vector((-0.50, -0.72, -0.01)), Vector((-0.84, -0.44, 0.02))),
        (Vector((-0.50, -0.70, -0.01)), Vector((-0.16, -0.42, 0.02))),
        (Vector((-0.50, -0.50, 0.00)), Vector((-0.80, -0.20, 0.03))),
        (Vector((-0.50, -0.48, 0.00)), Vector((-0.20, -0.18, 0.03))),
    ]:
        populate_broadleaf_twig(b, make_curve_pts(p0, p1, Vector((rng.uniform(-0.025, 0.025), 0.02, 0.02)), 5),
                                0.010, 0.003, rng, twig_col, elm_tnd, pointed=True, leaf_scale=1.0,
                                density=42, frost_prob=0.38, frost_col=(0.66, 0.68, 0.72))

    # Q3 (Bottom-Right): Weathered Tundra Dead Twigs (ZERO leaves)
    add_bare_twig_quad(b, rng, 0.04, 0.96, -0.96, -0.04, (0.125, 0.105, 0.095), (0.165, 0.140, 0.128), dense=True)
    return b.finalize_object(scene)


def build_polar_atlas(scene):
    rng = random.Random(6301)
    b = BotanicalMeshBuilder("PolarFrozenAtlas")

    twig_col = (0.045, 0.052, 0.058)
    # Heavily snow-laden Polar Pine: deep charcoal-evergreen core + crisp thick snow blankets (ZERO rosettes!)
    pp_base = (0.010, 0.015, 0.015)
    pp_tip  = (0.022, 0.030, 0.028)
    snow_c  = (0.65, 0.67, 0.69)

    # Q0 (Top-Left): Polar SnowPine Main Bough (broad drooping conifer spray with dark core & snowy outer boughs)
    q0_root = Vector((-0.50, 0.08, -0.02))
    q0_tip  = Vector((-0.50, 0.90, 0.04))
    main_pts = make_curve_pts(q0_root, q0_tip, Vector((0.02, 0.0, 0.03)), 7)
    populate_snow_pine_shoot(b, main_pts, 0.016, 0.004, rng, twig_col, pp_base, pp_tip,
                             snow_threshold=0.38, snow_col=snow_c, snow_puff=0.78)
    for t_pos, sgn, dx, dy in [
        (0.16, -1, 0.34, 0.18), (0.18, +1, 0.33, 0.17),
        (0.34, -1, 0.37, 0.22), (0.36, +1, 0.36, 0.21),
        (0.52, -1, 0.32, 0.22), (0.54, +1, 0.31, 0.21),
        (0.70, -1, 0.23, 0.18), (0.72, +1, 0.22, 0.17),
    ]:
        fi = t_pos * 6.0
        idx = min(5, int(fi))
        orig = main_pts[idx].lerp(main_pts[idx + 1], fi - idx)
        end = orig + Vector((sgn * dx, dy, 0.02))
        end.x = max(-0.91, min(-0.09, end.x))
        end.y = min(0.91, end.y)
        populate_snow_pine_shoot(b, make_curve_pts(orig, end, Vector((0, 0.02, 0.02)), 5),
                                 0.009, 0.003, rng, twig_col, pp_base, pp_tip,
                                 snow_threshold=0.34, snow_col=snow_c, snow_puff=0.78)

    # Q1 (Top-Right): Polar SnowPine Secondary Asymmetric Bough (replaces starburst rosette; varied snowy tips + dark shadow base!)
    q1_root = Vector((0.48, 0.09, -0.02))
    q1_tip  = Vector((0.52, 0.90, 0.04))
    q1_pts = make_curve_pts(q1_root, q1_tip, Vector((-0.03, 0.0, 0.025)), 7)
    populate_snow_pine_shoot(b, q1_pts, 0.015, 0.004, rng, twig_col, pp_base, pp_tip,
                             snow_threshold=0.34, snow_col=snow_c, snow_puff=0.82)
    for t_pos, sgn, dx, dy in [
        (0.14, -1, 0.31, 0.16), (0.20, +1, 0.34, 0.19),
        (0.32, -1, 0.36, 0.23), (0.38, +1, 0.35, 0.21),
        (0.50, -1, 0.31, 0.22), (0.56, +1, 0.29, 0.21),
        (0.68, -1, 0.22, 0.19), (0.74, +1, 0.21, 0.16),
    ]:
        fi = t_pos * 6.0
        idx = min(5, int(fi))
        orig = q1_pts[idx].lerp(q1_pts[idx + 1], fi - idx)
        end = orig + Vector((sgn * dx, dy, 0.02))
        end.x = max(0.09, min(0.91, end.x))
        end.y = min(0.91, end.y)
        populate_snow_pine_shoot(b, make_curve_pts(orig, end, Vector((0, 0.02, 0.02)), 5),
                                 0.009, 0.003, rng, twig_col, pp_base, pp_tip,
                                 snow_threshold=0.30, snow_col=snow_c, snow_puff=0.82)

    # Q2 (Bottom-Left): Bare Dark-Charcoal Polar Birch Twigs (crisp contrast against bright snow, matching retail birch!)
    add_bare_twig_quad(b, rng, -0.96, -0.04, -0.96, -0.04, (0.026, 0.028, 0.032), (0.056, 0.060, 0.066), dense=True)

    # Q3 (Bottom-Right): Weathered Polar Dead Twigs (ZERO leaves)
    add_bare_twig_quad(b, rng, 0.04, 0.96, -0.96, -0.04, (0.070, 0.068, 0.066), (0.115, 0.110, 0.105), dense=True)
    return b.finalize_object(scene)


def bake_wave1_atlas(name):
    os.makedirs(TEX_DIR, exist_ok=True)
    prefix = f"ucuTxrTree_{name}"
    print(f"\n=== Baking Wave 1 2K atlas: {prefix} ===")
    scene = reset_scene()
    if name == "lowland_spring":
        obj = build_lowland_atlas(scene, "spring")
    elif name == "lowland_fall":
        obj = build_lowland_atlas(scene, "fall")
    elif name == "tundra_frozen":
        obj = build_tundra_atlas(scene)
    elif name == "polar_frozen":
        obj = build_polar_atlas(scene)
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
    for atlas_name in ("lowland_spring", "lowland_fall", "tundra_frozen", "polar_frozen"):
        if only is not None and atlas_name not in only:
            continue
        bake_wave1_atlas(atlas_name)
    print("\nAll Wave 1 2K foliage atlases baked successfully.")
