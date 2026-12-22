"""
UCU-Environment: Extract clean-room geometric & palette measurement profiles from retail
Highlands LOD0 meshes and textures (read-only measurement, never copies geometry/pixels).

Outputs: art/retail_profiles.json
"""
import argparse
import colorsys
import json
import math
import os
import re
import struct
from collections import defaultdict

import numpy as np
from PIL import Image


SHAPES = [
    ("tallPine_shapeA", "envMdlTree_tallPine_highland_spring_shapeA_destruct_LOD0.asset", "TreesVaried"),
    ("tallPine_shapeB", "envMdlTree_tallPine_highland_spring_shapeB_destruct_LOD0.asset", "TreesVaried"),
    ("tallPine_shapeC", "envMdlTree_tallPine_highland_spring_shapeC_destruct_LOD0.asset", "TreesVaried"),
    ("tallPine_shapeD", "envMdlTree_tallPine_highland_spring_shapeD_destruct_LOD0.asset", "TreesVaried"),
    ("tallPine_shapeE", "envMdlTree_tallPine_highland_spring_shapeE_destruct_LOD0.asset", "TreesVaried"),
    ("tallPine_shapeF", "envMdlTree_tallPine_highland_spring_shapeF_destruct_LOD0.asset", "TreesVaried"),
    ("tallScotsPine_shapeB", "envMdlTree_tallScotsPine_highland_spring_shapeA_destruct_LOD0.asset", "treeAtlas"),
    ("shortScotsPine_shapeA", "envMdlTree_shortScotsPine_highland_spring_shapeA_destruct_LOD0.asset", "treeAtlas"),
    ("shortOak_shapeA", "envMdlTree_shortOak_highland_spring_shapeA_destruct_LOD0.asset", "treeAtlas"),
    ("shortOak_shapeB", "envMdlTree_shortOak_highland_spring_shapeB_destruct_LOD0.asset", "treeAtlas"),
    ("mountainAsh_shapeB", "envMdlTree_mountainAsh_highland_spring_shapeB_destruct_LOD0.asset", "treeAtlas"),
    ("tallFallenPine_shapeA", "envMdlTree_tallFallenPine_highland_spring_shapeA_LOD0.asset", "TreesVaried"),
    ("tallPineStump_shapeA", "envMdlTree_tallPineStump_highland_spring_shapeA_LOD0.asset", "TreesVaried"),
]


def parse_unity_mesh(path):
    with open(path, "r", encoding="utf-8", errors="ignore") as f:
        text = f.read()

    m_vc = re.search(r"m_VertexCount:\s*(\d+)", text)
    vcount = int(m_vc.group(1))
    m_if = re.search(r"m_IndexFormat:\s*(\d+)", text)
    idx_fmt = int(m_if.group(1)) if m_if else 0
    m_ib = re.search(r"m_IndexBuffer:\s*([0-9a-fA-F]+)", text)
    ib_bytes = bytes.fromhex(m_ib.group(1))
    if idx_fmt == 0:
        indices = np.frombuffer(ib_bytes, dtype="<u2").astype(np.int32)
    else:
        indices = np.frombuffer(ib_bytes, dtype="<u4").astype(np.int32)
    tris = indices.reshape(-1, 3)

    m_vd = re.search(r"_typelessdata:\s*([0-9a-fA-F]+)", text)
    vb_bytes = bytes.fromhex(m_vd.group(1))
    stride = len(vb_bytes) // vcount

    # Parse m_Channels
    channels_block = text.split("m_Channels:")[1].split("m_DataSize:")[0]
    ch_matches = re.findall(
        r"stream:\s*(\d+)\s+offset:\s*(\d+)\s+format:\s*(\d+)\s+dimension:\s*(\d+)",
        channels_block,
    )
    channels = [tuple(map(int, m)) for m in ch_matches]
    # Standard Unity channel order: 0=pos, 1=nrm, 2=tan, 3=color, 4=uv0

    pos = np.zeros((vcount, 3), dtype=np.float32)
    nrm = np.zeros((vcount, 3), dtype=np.float32)
    col = np.ones((vcount, 4), dtype=np.float32)
    uv0 = np.zeros((vcount, 2), dtype=np.float32)

    pos_off = channels[0][1]
    nrm_off = channels[1][1] if len(channels) > 1 and channels[1][3] >= 3 else -1
    col_ch = channels[3] if len(channels) > 3 and channels[3][3] > 0 else None
    uv_ch = channels[4] if len(channels) > 4 and channels[4][3] >= 2 else None

    for i in range(vcount):
        base = i * stride
        pos[i] = struct.unpack_from("<3f", vb_bytes, base + pos_off)
        if nrm_off >= 0:
            nrm[i] = struct.unpack_from("<3f", vb_bytes, base + nrm_off)
        if col_ch is not None:
            _, coff, cfmt, cdim = col_ch
            if cfmt == 2:  # UNorm8
                rgba = struct.unpack_from("<4B", vb_bytes, base + coff)
                col[i] = [c / 255.0 for c in rgba]
            elif cfmt == 0:  # Float32
                col[i] = struct.unpack_from("<4f", vb_bytes, base + coff)
        if uv_ch is not None:
            _, uoff, ufmt, _ = uv_ch
            if ufmt == 0:
                uv0[i] = struct.unpack_from("<2f", vb_bytes, base + uoff)

    return pos, nrm, col, uv0, tris


def classify_triangle(atlas_kind, tri_pos, tri_col, tri_uv):
    """Classify a retail triangle as 'wood', 'dead_twig', or 'foliage'."""
    u = float(np.mean(tri_uv[:, 0])) % 1.0
    v = float(np.mean(tri_uv[:, 1])) % 1.0
    u_raw_min = float(np.min(tri_uv[:, 0]))
    u_raw_max = float(np.max(tri_uv[:, 0]))
    r_mean = float(np.mean(tri_col[:, 0]))

    if atlas_kind == "TreesVaried":
        # Right bark strip (u >= 0.955), bottom bark strip (v <= 0.045), or stump/log endcaps
        if u >= 0.955 or v <= 0.045 or (u_raw_max - u_raw_min > 0.02 and u_raw_min > 0.94):
            return "wood"
        # Endcap circles: (0.26..0.38, 0.62..0.75) and (0.60..0.67, 0.93..1.00), or small bark sticks bottom-right
        if (0.25 <= u <= 0.39 and 0.61 <= v <= 0.75) or (0.59 <= u <= 0.68 and 0.92 <= v <= 1.00):
            return "wood"
        if u >= 0.90 and v <= 0.42:
            return "wood"
        # Dead grey/brown branch webs in top-center and mid-center of TreesVaried
        if 0.33 <= u <= 0.64 and 0.36 <= v <= 0.99:
            return "dead_twig"
        # If vertex color R is essentially 0 and not in foliage regions, likely wood
        if r_mean < 0.015 and not (u >= 0.64 and v >= 0.05):
            return "wood"
        return "foliage"
    else:
        # treeAtlas: right 21% (u >= 0.785) is bark (0.785..0.93 grey oak/ash, 0.93..1.00 scots pine)
        if u >= 0.785:
            return "wood"
        # Top-left dead bare branch (u < 0.36, v > 0.78)
        if u <= 0.36 and v >= 0.78:
            return "dead_twig"
        if r_mean < 0.015:
            return "wood"
        return "foliage"


def dedup_double_sided(tris, pos, tri_classes):
    """Deduplicate back-to-back double-sided triangle pairs so area/counts are single-sided."""
    seen = set()
    keep = []
    for idx, t in enumerate(tris):
        pts = tuple(sorted(tuple(np.round(pos[v], 3)) for v in t))
        if pts in seen:
            continue
        seen.add(pts)
        keep.append(idx)
    return keep


def extract_wood_skeleton(pos, tris, wood_idx):
    """
    Extract main trunk spine (y-sliced centerline & radius) plus 3D connected limb branches.
    """
    if not wood_idx:
        return {"trunk_spine": [], "limb_paths": [], "wood_bbox": None}

    wood_verts = np.unique(tris[wood_idx].reshape(-1))
    wpts = pos[wood_verts]
    y_min = float(wpts[:, 1].min())
    y_max = float(wpts[:, 1].max())
    wood_bbox = {
        "min": [round(float(x), 3) for x in wpts.min(axis=0)],
        "max": [round(float(x), 3) for x in wpts.max(axis=0)],
    }

    # Connected components of wood geometry via spatial vertex welding (3cm tolerance)
    weld_map = {}
    weld_pts = []
    v_to_w = {}
    for vi in wood_verts:
        key = tuple(np.round(pos[vi] / 0.03).astype(int))
        if key not in weld_map:
            weld_map[key] = len(weld_pts)
            weld_pts.append(pos[vi])
        v_to_w[int(vi)] = weld_map[key]

    adj = defaultdict(set)
    for ti in wood_idx:
        a, b, c = [v_to_w[int(v)] for v in tris[ti]]
        adj[a].add(b); adj[b].add(a)
        adj[b].add(c); adj[c].add(b)
        adj[c].add(a); adj[a].add(c)

    # Extract slices along Y for the primary trunk (vertices closest to core or within lower/central column)
    n_slices = max(6, min(28, int(math.ceil((y_max - y_min) / 0.85))))
    edges_y = np.linspace(y_min, y_max, n_slices + 1)
    spine = []
    for s in range(n_slices):
        lo, hi = edges_y[s], edges_y[s + 1]
        # Expand window slightly for sparse top/bottom rings
        mask = (wpts[:, 1] >= lo - 0.15) & (wpts[:, 1] <= hi + 0.15)
        pts = wpts[mask]
        if len(pts) < 3:
            continue
        # Cluster XZ points around the previous spine center (or origin at base) to avoid pulling spine into side limbs
        ref_xz = np.array([spine[-1]["x"], spine[-1]["z"]]) if spine else np.array([0.0, 0.0])
        dists = np.hypot(pts[:, 0] - ref_xz[0], pts[:, 2] - ref_xz[1])
        # Keep points within core trunk radius envelope (nearest 65% or within 1.1m of ref)
        rad_cut = max(0.45, min(1.35, float(np.percentile(dists, 60)) * 1.45))
        core = pts[dists <= rad_cut]
        if len(core) < 3:
            core = pts
        cx = float(np.median(core[:, 0]))
        cy = float(0.5 * (lo + hi))
        cz = float(np.median(core[:, 2]))
        r_vals = np.hypot(core[:, 0] - cx, core[:, 2] - cz)
        rad = float(np.percentile(r_vals, 75))
        spine.append({
            "x": round(cx, 3),
            "y": round(cy, 3),
            "z": round(cz, 3),
            "r": round(max(0.03, rad), 3),
        })

    # Find connected components and extract off-trunk limbs (vertices further than trunk_r + 0.35m from spine)
    visited = set()
    components = []
    for w in range(len(weld_pts)):
        if w in visited:
            continue
        stack = [w]
        comp = []
        visited.add(w)
        while stack:
            u = stack.pop()
            comp.append(u)
            for nb in adj[u]:
                if nb not in visited:
                    visited.add(nb)
                    stack.append(nb)
        components.append(comp)

    def spine_at_y(y_val):
        if not spine:
            return np.array([0.0, y_val, 0.0]), 0.25
        best = min(spine, key=lambda p: abs(p["y"] - y_val))
        return np.array([best["x"], best["y"], best["z"]]), best["r"]

    # Extract limb paths:
    # 1. Separate connected wood components (e.g., detached branches or secondary trunks)
    # 2. Within the main connected wood mesh, find limb tips (local distance maxima from trunk spine)
    limb_paths = []
    warr = np.array(weld_pts)
    for comp in components:
        cpts = warr[comp]
        if len(cpts) < 4:
            continue
        # Compute radial distance from trunk spine for each vertex in component
        off_d = []
        for p in cpts:
            sp, sr = spine_at_y(p[1])
            off_d.append(float(np.hypot(p[0] - sp[0], p[2] - sp[2])) - sr)
        off_d = np.array(off_d)
        if off_d.max() < 0.55:
            continue  # Pure trunk cylinder

        # Cluster vertices with off_d > 0.45 into directional limb sectors (by azimuth & height)
        limb_mask = off_d > 0.42
        lpts = cpts[limb_mask]
        ldists = off_d[limb_mask]
        if len(lpts) < 4:
            continue

        # Greedy farthest-point tip finder -> trace limb buckets back toward spine
        remaining = np.ones(len(lpts), dtype=bool)
        for _ in range(10):
            if not remaining.any():
                break
            rem_idx = np.where(remaining)[0]
            tip_local = rem_idx[int(np.argmax(ldists[rem_idx]))]
            tip_pt = lpts[tip_local]
            tip_dist = float(ldists[tip_local])
            if tip_dist < 0.70:
                break
            sp_tip, _ = spine_at_y(tip_pt[1])
            # Estimate base on spine slightly below tip (limbs angle upward on oak/ash/scotsPine)
            tip_dir = tip_pt - sp_tip
            tip_horiz = np.hypot(tip_dir[0], tip_dir[2])
            if tip_horiz < 0.35:
                remaining[tip_local] = False
                continue
            az_tip = math.atan2(tip_dir[2], tip_dir[0])
            # Gather all limb vertices within 28 degrees of azimuth and reasonable vertical band
            az_all = np.arctan2(lpts[:, 2] - sp_tip[2], lpts[:, 0] - sp_tip[0])
            daz = np.abs((az_all - az_tip + math.pi) % (2 * math.pi) - math.pi)
            in_limb = remaining & (daz < math.radians(26.0)) & (np.abs(lpts[:, 1] - tip_pt[1]) < max(3.2, tip_horiz * 0.9))
            bpts = lpts[in_limb]
            if len(bpts) < 4:
                remaining[in_limb] = False
                continue
            # Order bpts by radial distance from spine to build a 3-point curve (base -> mid -> tip)
            br = np.hypot(bpts[:, 0] - sp_tip[0], bpts[:, 2] - sp_tip[2])
            order = np.argsort(br)
            bpts_ord = bpts[order]
            n_b = len(bpts_ord)
            p_start = bpts_ord[: max(2, n_b // 4)].mean(axis=0)
            p_mid = bpts_ord[n_b // 3 : max(n_b // 3 + 2, 2 * n_b // 3)].mean(axis=0)
            p_end = bpts_ord[max(0, 3 * n_b // 4) :].mean(axis=0)
            # Snap start onto spine at p_start.y
            sp_start, sr_start = spine_at_y(p_start[1])
            # Estimate limb base radius from cross-section spread near start
            start_pts = bpts_ord[: max(3, n_b // 3)]
            spread = float(np.std(start_pts, axis=0).mean())
            r_base = round(max(0.06, min(sr_start * 0.85, spread * 0.85)), 3)
            r_tip = round(max(0.025, r_base * 0.32), 3)
            limb_paths.append({
                "pts": [
                    [round(float(sp_start[0]), 3), round(float(p_start[1]), 3), round(float(sp_start[2]), 3)],
                    [round(float(p_mid[0]), 3), round(float(p_mid[1]), 3), round(float(p_mid[2]), 3)],
                    [round(float(p_end[0]), 3), round(float(p_end[1]), 3), round(float(p_end[2]), 3)],
                ],
                "r_base": r_base,
                "r_tip": r_tip,
                "length": round(float(np.linalg.norm(p_end - sp_start)), 3),
            })
            remaining[in_limb] = False

    limb_paths.sort(key=lambda lp: lp["pts"][0][1])
    return {
        "trunk_spine": spine,
        "limb_paths": limb_paths,
        "wood_bbox": wood_bbox,
    }


def extract_foliage_profile(pos, nrm, tris, fol_idx, dead_idx, spine):
    """
    Extract exact 1D height-band occupancy (for conifers) and 3D cluster shells (for all species).
    Explicitly captures where retail has zero foliage and where it has dead twigs!
    """
    def tri_stats(idx_list):
        centers, areas, normals, radii, droops, bboxes = [], [], [], [], [], []
        for ti in idx_list:
            v0, v1, v2 = pos[tris[ti]]
            c = (v0 + v1 + v2) / 3.0
            cross = np.cross(v1 - v0, v2 - v0)
            a = 0.5 * float(np.linalg.norm(cross))
            if a < 1e-5:
                continue
            fn = cross / (2.0 * a)
            # Ensure normal points upward/outward when measuring card pitch
            if fn[1] < 0:
                fn = -fn
            # Measure droop from triangle's radial extent (inner-to-outer slope)
            pts = np.stack([v0, v1, v2], axis=0)
            rr = np.hypot(pts[:, 0], pts[:, 2])
            i_in = int(np.argmin(rr))
            i_out = int(np.argmax(rr))
            dr = float(rr[i_out] - rr[i_in])
            dy = float(pts[i_out, 1] - pts[i_in, 1])
            droop = math.degrees(math.atan2(-dy, max(dr, 0.05))) if dr > 0.08 else 0.0
            centers.append(c)
            areas.append(a)
            normals.append(fn)
            radii.append(float(rr.max()))
            droops.append(droop)
            bboxes.append((pts.min(axis=0), pts.max(axis=0)))
        return centers, areas, normals, radii, droops, bboxes

    f_cen, f_area, f_nrm, f_rad, f_droop, f_bb = tri_stats(fol_idx)
    d_cen, d_area, d_nrm, d_rad, d_droop, d_bb = tri_stats(dead_idx)

    all_y = [float(p[1]) for p in pos]
    y_min_mesh, y_max_mesh = min(all_y), max(all_y)

    # Height bands (1.0 m resolution)
    band_step = 1.0
    y0_grid = math.floor(y_min_mesh)
    y1_grid = math.ceil(y_max_mesh)
    bands = []
    for yb in range(int(y0_grid), int(y1_grid)):
        lo, hi = float(yb), float(yb) + band_step
        fa, fr, fd = 0.0, [], []
        for c, a, r, drp in zip(f_cen, f_area, f_rad, f_droop):
            if lo <= c[1] < hi:
                fa += a
                fr.append(r)
                fd.append(drp)
        da, dr_list = 0.0, []
        for c, a, r in zip(d_cen, d_area, d_rad):
            if lo <= c[1] < hi:
                da += a
                dr_list.append(r)
        bands.append({
            "y0": round(lo, 2),
            "y1": round(hi, 2),
            "foliage_area": round(fa, 3),
            "foliage_max_r": round(max(fr), 3) if fr else 0.0,
            "foliage_mean_r": round(float(np.mean(fr)), 3) if fr else 0.0,
            "droop_deg": round(float(np.median(fd)), 1) if fd else 0.0,
            "dead_area": round(da, 3),
            "dead_max_r": round(max(dr_list), 3) if dr_list else 0.0,
        })

    # Extract 3D foliage clusters via connected components of foliage triangles (or spatial grouping within 1.1m)
    clusters = []
    if f_cen:
        # Spatial clustering by union-find on triangle centers + bounding box overlap
        n = len(f_cen)
        parent = list(range(n))

        def find(x):
            while parent[x] != x:
                parent[x] = parent[parent[x]]
                x = parent[x]
            return x

        def union(a, b):
            ra, rb = find(a), find(b)
            if ra != rb:
                parent[ra] = rb

        # Group foliage triangles that belong to the same mesh component or sit within 1.05m
        c_arr = np.array(f_cen)
        for i in range(n):
            for j in range(i + 1, n):
                if float(np.linalg.norm(c_arr[i] - c_arr[j])) < 1.15:
                    union(i, j)

        groups = defaultdict(list)
        for i in range(n):
            groups[find(i)].append(i)

        # If everything merged into 1 huge cluster (dense conifer or umbrella crown), sub-cluster by k-means/spatial grid
        for g_idx in groups.values():
            g_pts = c_arr[g_idx]
            g_areas = np.array([f_area[i] for i in g_idx])
            g_min = np.min([f_bb[i][0] for i in g_idx], axis=0)
            g_max = np.max([f_bb[i][1] for i in g_idx], axis=0)
            ext = (g_max - g_min) * 0.5
            # Split large clusters into sub-pads (~2.4m max radius) so canopy pads stay tight to retail silhouette!
            max_span = float(max(ext[0], ext[1], ext[2]))
            if max_span > 2.2 and len(g_idx) >= 6:
                # Partition into ~2.0m cells
                cells = defaultdict(list)
                for i in g_idx:
                    key = tuple(np.floor(c_arr[i] / 2.0).astype(int))
                    cells[key].append(i)
                sub_groups = list(cells.values())
            else:
                sub_groups = [g_idx]

            for sg in sub_groups:
                sg_areas = np.array([f_area[i] for i in sg])
                w_sum = float(sg_areas.sum())
                if w_sum < 0.05:
                    continue
                sg_pts = c_arr[sg]
                center = (sg_pts * sg_areas[:, None]).sum(axis=0) / w_sum
                sg_min = np.min([f_bb[i][0] for i in sg], axis=0)
                sg_max = np.max([f_bb[i][1] for i in sg], axis=0)
                half_ext = np.maximum((sg_max - sg_min) * 0.5, 0.35)
                mean_n = np.mean([f_nrm[i] for i in sg], axis=0)
                nlen = float(np.linalg.norm(mean_n))
                if nlen > 1e-5:
                    mean_n /= nlen
                med_droop = float(np.median([f_droop[i] for i in sg]))
                clusters.append({
                    "center": [round(float(x), 3) for x in center],
                    "extents": [round(float(x), 3) for x in half_ext],
                    "area": round(w_sum, 3),
                    "tri_count": len(sg),
                    "mean_normal": [round(float(x), 3) for x in mean_n],
                    "droop_deg": round(med_droop, 1),
                })

    clusters.sort(key=lambda c: c["center"][1])

    # Extract 3D dead-twig sites (for bare weathered stubs on tallPine D/E/F etc.)
    dead_sites = []
    if d_cen:
        # Group dead triangles by ~1.5m vertical/azimuthal cells
        d_cells = defaultdict(list)
        for i, c in enumerate(d_cen):
            az_bin = int(math.floor((math.atan2(c[2], c[0]) + math.pi) / (math.pi / 4.0)))
            y_bin = int(math.floor(c[1] / 1.4))
            d_cells[(y_bin, az_bin)].append(i)
        for idxs in d_cells.values():
            pts = np.array([d_cen[i] for i in idxs])
            area = float(sum(d_area[i] for i in idxs))
            if area < 0.05:
                continue
            cen = pts.mean(axis=0)
            rmax = float(max(d_rad[i] for i in idxs))
            az = math.atan2(cen[2], cen[0])
            dead_sites.append({
                "center": [round(float(x), 3) for x in cen],
                "y": round(float(cen[1]), 3),
                "azimuth_deg": round(math.degrees(az), 1),
                "max_r": round(rmax, 3),
                "area": round(area, 3),
            })
        dead_sites.sort(key=lambda s: s["y"])

    fol_y_min = round(float(min(bb[0][1] for bb in f_bb)), 3) if f_bb else None
    fol_y_max = round(float(max(bb[1][1] for bb in f_bb)), 3) if f_bb else None
    total_fol_area = round(float(sum(f_area)), 3)
    total_dead_area = round(float(sum(d_area)), 3)
    med_droop_all = round(float(np.median(f_droop)), 1) if f_droop else 0.0

    return {
        "foliage_y_min": fol_y_min,
        "foliage_y_max": fol_y_max,
        "total_foliage_area": total_fol_area,
        "total_dead_area": total_dead_area,
        "median_droop_deg": med_droop_all,
        "height_bands": bands,
        "foliage_clusters": clusters,
        "dead_twig_sites": dead_sites,
    }


def srgb_to_lin(c):
    return np.where(c <= 0.04045, c / 12.92, ((c + 0.055) / 1.055) ** 2.4)


def measure_texture_region(img_rgba, u0, u1, v0, v1, color_tint=(1.0, 1.0, 1.0), min_alpha=0.45):
    """
    Measure median/p25/p75 sRGB, linear RGB, and HSV of opaque pixels in UV box [u0,u1]x[v0,v1].
    Note: Unity UV v=0 is bottom of image, PIL y=0 is top of image.
    """
    h, w, _ = img_rgba.shape
    x0 = max(0, int(round(u0 * w)))
    x1 = min(w, int(round(u1 * w)))
    y0 = max(0, int(round((1.0 - v1) * h)))
    y1 = min(h, int(round((1.0 - v0) * h)))
    crop = img_rgba[y0:y1, x0:x1].astype(np.float32) / 255.0
    rgb = crop[..., :3]
    alpha = crop[..., 3]
    mask = alpha >= min_alpha
    if mask.sum() < 20:
        return None
    px_srgb = rgb[mask]
    # Apply material _Color in linear space (Unity multiplies _MainTex.rgb * _Color.rgb in linear space!)
    px_lin = srgb_to_lin(px_srgb) * np.array(color_tint, dtype=np.float32)
    px_lin = np.clip(px_lin, 0.0, 1.0)
    # Convert tinted linear back to sRGB for intuitive inspection
    px_out_srgb = np.where(px_lin <= 0.0031308, px_lin * 12.92, 1.055 * (px_lin ** (1.0 / 2.4)) - 0.055)

    med_lin = np.median(px_lin, axis=0)
    p25_lin = np.percentile(px_lin, 25, axis=0)
    p75_lin = np.percentile(px_lin, 75, axis=0)
    med_srgb = np.median(px_out_srgb, axis=0)
    hsv = colorsys.rgb_to_hsv(float(med_srgb[0]), float(med_srgb[1]), float(med_srgb[2]))
    return {
        "pixel_count": int(mask.sum()),
        "alpha_coverage": round(float(mask.mean()), 3),
        "median_srgb": [round(float(x), 4) for x in med_srgb],
        "median_lin": [round(float(x), 4) for x in med_lin],
        "p25_lin": [round(float(x), 4) for x in p25_lin],
        "p75_lin": [round(float(x), 4) for x in p75_lin],
        "median_hsv_deg_pct": [round(hsv[0] * 360.0, 1), round(hsv[1] * 100.0, 1), round(hsv[2] * 100.0, 1)],
    }


def measure_palettes(tex_dir):
    """Measure HBS Highlands Spring & Fall material-tinted color statistics from retail atlases."""
    # From envMatTree_treeAtlas_highlands_{spring,fall}.mat: _Color = (0.75, 0.7037525, 0.6617647) in gamma -> linear!
    # Wait: Unity .mat serialized m_Colors are stored in linear (or gamma converted on upload).
    # In Unity Linear color space, Color(0.75, 0.704, 0.662) in .mat is sRGB which Unity converts to linear!
    tree_atlas_tint = tuple(float(x) for x in srgb_to_lin(np.array([0.75, 0.7037525, 0.6617647])))
    varied_tint = (1.0, 1.0, 1.0)

    palettes = {}
    for season in ("spring", "fall"):
        tv_path = os.path.join(tex_dir, f"envTxrTree_TreesVaried_highlands_{season}_alb.png")
        ta_path = os.path.join(tex_dir, f"envTxrTree_treeAtlas_highlands_{season}_alb.png")
        tv = np.array(Image.open(tv_path).convert("RGBA"))
        ta = np.array(Image.open(ta_path).convert("RGBA"))

        palettes[season] = {
            "tallPine_bark": measure_texture_region(tv, 0.965, 0.998, 0.06, 0.98, varied_tint, min_alpha=0.5),
            "tallPine_deadTwigs": measure_texture_region(tv, 0.35, 0.63, 0.70, 0.98, varied_tint, min_alpha=0.35),
            "tallPine_needles_upper": measure_texture_region(tv, 0.66, 0.95, 0.68, 0.98, varied_tint, min_alpha=0.42),
            "tallPine_needles_mid": measure_texture_region(tv, 0.65, 0.95, 0.36, 0.67, varied_tint, min_alpha=0.42),
            "tallPine_needles_lower": measure_texture_region(tv, 0.66, 0.96, 0.05, 0.35, varied_tint, min_alpha=0.42),
            "scotsPine_bark": measure_texture_region(ta, 0.935, 0.995, 0.02, 0.98, tree_atlas_tint, min_alpha=0.5),
            "scotsPine_needles": measure_texture_region(ta, 0.38, 0.77, 0.56, 0.98, tree_atlas_tint, min_alpha=0.38),
            "deciduous_bark": measure_texture_region(ta, 0.80, 0.925, 0.02, 0.98, tree_atlas_tint, min_alpha=0.5),
            "oak_leaves": measure_texture_region(ta, 0.02, 0.44, 0.28, 0.71, tree_atlas_tint, min_alpha=0.38),
            "mountainAsh_leaves": measure_texture_region(ta, 0.35, 0.78, 0.01, 0.44, tree_atlas_tint, min_alpha=0.38),
            "deadBranch_treeAtlas": measure_texture_region(ta, 0.05, 0.33, 0.81, 0.97, tree_atlas_tint, min_alpha=0.38),
        }
    return palettes


def main():
    script_dir = os.path.dirname(os.path.abspath(__file__))
    mod_dir = os.path.dirname(script_dir)
    official_mods = os.path.dirname(mod_dir)
    default_ucu = os.path.join(os.path.dirname(official_mods), "BattleTech-Unity7")

    ap = argparse.ArgumentParser()
    ap.add_argument("--ucu", default=default_ucu, help="Path to BattleTech-Unity7 repository")
    ap.add_argument("--out", default=os.path.join(script_dir, "retail_profiles.json"))
    args = ap.parse_args()

    mesh_dir = os.path.join(args.ucu, "Project", "Assets", "Mesh")
    tex_dir = os.path.join(args.ucu, "Project", "Assets", "Texture2D")

    profiles = {
        "schema": "ucu-env-retail-profile-v1",
        "palettes": measure_palettes(tex_dir),
        "shapes": {},
    }

    print("=== RETAIL PALETTE TARGETS (sRGB & HSV after material _Color tint) ===")
    for season in ("spring", "fall"):
        print(f"  [{season.upper()}]")
        for k, v in profiles["palettes"][season].items():
            if v:
                print(f"    {k:24s}: sRGB={v['median_srgb']} lin={v['median_lin']} HSV={v['median_hsv_deg_pct']}")

    print("\n=== RETAIL SHAPE PROFILES (13 Highlands LOD0 meshes) ===")
    for name, filename, atlas_kind in SHAPES:
        path = os.path.join(mesh_dir, filename)
        pos, nrm, col, uv0, tris = parse_unity_mesh(path)
        classes = [classify_triangle(atlas_kind, pos[t], col[t], uv0[t]) for t in tris]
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
