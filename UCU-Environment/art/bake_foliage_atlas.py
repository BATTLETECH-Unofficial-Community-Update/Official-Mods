"""
UCU-Environment: Headless Blender 5.3 Cycles 2K PBR Foliage Atlas Baker.

Models realistic 3D botanical twigs, needles, lobed oak leaves, pinnate mountain-ash
fronds, and rowan berries, then orthographically bakes 2048x2048 PBR atlases with
Cycles for both Highlands Spring and Highlands Fall:

  - ucuTxrTree_conifer_highland_{spring,fall}_{alb,nrm,mtl,amb,trs}.png
      Q0 (top-left,  U 0.0-0.5, V 0.5-1.0): Tall Pine primary bough
      Q1 (top-right, U 0.5-1.0, V 0.5-1.0): Tall Pine dense crown rosette
      Q2 (bot-left,  U 0.0-0.5, V 0.0-0.5): Scots Pine umbrella bough
      Q3 (bot-right, U 0.5-1.0, V 0.0-0.5): Scots Pine crown tuft

  - ucuTxrTree_deciduous_highland_{spring,fall}_{alb,nrm,mtl,amb,trs}.png
      Q0 (top-left,  U 0.0-0.5, V 0.5-1.0): Highland Oak main leafy spray
      Q1 (top-right, U 0.5-1.0, V 0.5-1.0): Highland Oak dense crown cluster
      Q2 (bot-left,  U 0.0-0.5, V 0.0-0.5): Mountain Ash (Rowan) pinnate spray + berries
      Q3 (bot-right, U 0.5-1.0, V 0.0-0.5): Mountain Ash dense crown tuft + berries

Channel conventions (HBS / UCU BT_Vegetation):
  - _alb.png: sRGB RGBA albedo + alpha cutout (RGB dilated across transparent pixels)
  - _nrm.png: Linear OpenGL tangent-space normal (+X right, +Y up, +Z camera)
  - _mtl.png: Linear _MetallicGlossMap (R = 0 metallic, A = smoothness)
  - _amb.png: Linear Cycles 3D Ambient Occlusion (G channel read by shader)
  - _trs.png: Linear Foliage Transmission mask (R channel read by shader; 0 on twigs)

Usage:
  blender -b --python art/bake_foliage_atlas.py
"""
import math
import os
import random
import sys
import bpy
import bmesh
from mathutils import Vector, Matrix, Euler
import numpy as np

SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
TEX_DIR = os.path.join(SCRIPT_DIR, "textures")
RES = 2048


def reset_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.render.engine = "CYCLES"
    # Prefer GPU if available, fall back to CPU cleanly
    prefs = bpy.context.preferences.addons["cycles"].preferences
    use_gpu = False
    for dev_type in ("OPTIX", "CUDA", "HIP"):
        try:
            prefs.compute_device_type = dev_type
            prefs.get_devices()
            devs = [d for d in prefs.devices if d.type == dev_type]
            if devs:
                for d in prefs.devices:
                    d.use = (d.type == dev_type)
                scene.cycles.device = "GPU"
                use_gpu = True
                print(f"[bake_foliage] Using Cycles GPU ({dev_type})")
                break
        except Exception:
            pass
    if not use_gpu:
        scene.cycles.device = "CPU"
        print("[bake_foliage] Using Cycles CPU")

    scene.cycles.use_denoising = False
    scene.cycles.max_bounces = 2
    scene.cycles.diffuse_bounces = 1
    scene.cycles.glossy_bounces = 0
    scene.cycles.transmission_bounces = 0
    scene.cycles.transparent_max_bounces = 4
    scene.render.resolution_x = RES
    scene.render.resolution_y = RES
    scene.render.resolution_percentage = 100
    scene.render.film_transparent = True
    scene.render.filter_size = 1.15
    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGBA"
    scene.render.image_settings.color_depth = "8"

    # Orthographic camera looking down -Z covering X in [-1, 1], Y in [-1, 1]
    cam_data = bpy.data.cameras.new("OrthoBakeCam")
    cam_data.type = "ORTHO"
    cam_data.ortho_scale = 2.0
    cam_data.clip_start = 0.01
    cam_data.clip_end = 20.0
    cam_obj = bpy.data.objects.new("OrthoBakeCam", cam_data)
    cam_obj.location = (0.0, 0.0, 4.0)
    cam_obj.rotation_euler = (0.0, 0.0, 0.0)
    scene.collection.objects.link(cam_obj)
    scene.camera = cam_obj

    # World background black
    world = bpy.data.worlds.new("BakeWorld")
    world.use_nodes = True
    bg = world.node_tree.nodes.get("Background")
    if bg:
        bg.inputs[0].default_value = (0.0, 0.0, 0.0, 1.0)
        bg.inputs[1].default_value = 0.0
    scene.world = world
    return scene


# ---------------------------------------------------------------------------
# Procedural 3D Botanical Geometry Builders (bmesh with per-vertex attributes)
# ---------------------------------------------------------------------------

class BotanicalMeshBuilder:
    """Accumulates 3D twigs, needles, leaves, cones, berries with per-vertex RGBA + PBR data."""

    def __init__(self, name):
        self.name = name
        self.bm = bmesh.new()
        self.col_layer = self.bm.loops.layers.color.new("AlbCol")
        # Pack PBR channels into second color layer: R=transmission, G=smoothness, B=0, A=1
        self.pbr_layer = self.bm.loops.layers.color.new("PbrData")

    @staticmethod
    def _lin_to_srgb(v):
        v = max(0.0, min(1.0, float(v)))
        return v * 12.92 if v <= 0.0031308 else 1.055 * (v ** (1.0 / 2.4)) - 0.055

    def add_face(self, verts, alb_rgba, trans, smooth):
        try:
            f = self.bm.faces.new(verts)
        except ValueError:
            return None
        f.smooth = True
        # Blender's byte loop color layer stores sRGB values and linearizes on ShaderNodeAttribute read;
        # encode our linear RGB palette targets to sRGB so baked _alb.png hits exact retail_profiles.json sRGB!
        r = self._lin_to_srgb(alb_rgba[0])
        g = self._lin_to_srgb(alb_rgba[1])
        b = self._lin_to_srgb(alb_rgba[2])
        for loop in f.loops:
            loop[self.col_layer] = (r, g, b, 1.0)
            loop[self.pbr_layer] = (trans, smooth, 0.0, 1.0)
        return f

    def add_tube(self, points, radii, segs, col_base, col_tip, smooth=0.14):
        """Add a tapered 3D woody branch/twig along `points`."""
        rings = []
        n = len(points)
        for i in range(n):
            p = points[i]
            if i == 0:
                t = (points[1] - points[0]).normalized()
            elif i == n - 1:
                t = (points[-1] - points[-2]).normalized()
            else:
                t = (points[i + 1] - points[i - 1]).normalized()
            up = Vector((0, 0, 1)) if abs(t.z) < 0.92 else Vector((1, 0, 0))
            side1 = t.cross(up).normalized()
            side2 = t.cross(side1).normalized()
            r = radii[i]
            ring = []
            for s in range(segs):
                ang = (2.0 * math.pi * s) / segs
                offset = (side1 * math.cos(ang) + side2 * math.sin(ang)) * r
                ring.append(self.bm.verts.new(p + offset))
            rings.append(ring)

        for i in range(n - 1):
            frac = i / max(1, n - 2)
            col = (
                col_base[0] * (1 - frac) + col_tip[0] * frac,
                col_base[1] * (1 - frac) + col_tip[1] * frac,
                col_base[2] * (1 - frac) + col_tip[2] * frac,
            )
            r0, r1 = rings[i], rings[i + 1]
            for s in range(segs):
                sn = (s + 1) % segs
                self.add_face((r0[s], r0[sn], r1[sn], r1[s]), col, trans=0.0, smooth=smooth)
        # Cap tip
        tip_v = self.bm.verts.new(points[-1] + (points[-1] - points[-2]).normalized() * radii[-1] * 1.5)
        for s in range(segs):
            sn = (s + 1) % segs
            self.add_face((rings[-1][s], rings[-1][sn], tip_v), col_tip, trans=0.0, smooth=smooth)

    def add_needle(self, origin, direction, up_hint, length, width, col_base, col_tip, trans=0.65, smooth=0.28):
        """Add a 3D triangular-prism / V-folded pine needle with crisp bevel normal."""
        d = direction.normalized()
        side = d.cross(up_hint)
        if side.length < 1e-4:
            side = d.cross(Vector((0, 0, 1)))
        if side.length < 1e-4:
            side = d.cross(Vector((1, 0, 0)))
        side.normalize()
        up = side.cross(d).normalized()

        # Slight upward arch along needle + V-ridge in Z for rich 3D normal catch
        p0 = origin
        p_mid_l = origin + d * (length * 0.45) - side * (width * 0.5) + up * (width * 0.10)
        p_mid_c = origin + d * (length * 0.48) + up * (width * 0.42)
        p_mid_r = origin + d * (length * 0.45) + side * (width * 0.5) + up * (width * 0.10)
        p_tip = origin + d * length + up * (length * 0.05)

        v0 = self.bm.verts.new(p0)
        vml = self.bm.verts.new(p_mid_l)
        vmc = self.bm.verts.new(p_mid_c)
        vmr = self.bm.verts.new(p_mid_r)
        vt = self.bm.verts.new(p_tip)

        c_mid = tuple(col_base[k] * 0.45 + col_tip[k] * 0.55 for k in range(3))
        self.add_face((v0, vmc, vml), col_base, trans=trans * 0.8, smooth=smooth)
        self.add_face((v0, vmr, vmc), col_base, trans=trans * 0.8, smooth=smooth)
        self.add_face((vml, vmc, vt), c_mid, trans=trans, smooth=smooth)
        self.add_face((vmc, vmr, vt), c_mid, trans=trans, smooth=smooth)

    def add_oak_leaf(self, origin, direction, roll, length, width, col_base, col_tip, trans=0.72, smooth=0.27):
        """Add a real 3D sinuate-lobed Highland Oak leaf with V-fold midrib and curl."""
        d = direction.normalized()
        up_ref = Vector((0, 0, 1)) if abs(d.z) < 0.92 else Vector((0, 1, 0))
        side = d.cross(up_ref).normalized()
        up = side.cross(d).normalized()
        # Apply roll around leaf spine
        cr, sr = math.cos(roll), math.sin(roll)
        side_r = side * cr + up * sr
        up_r = -side * sr + up * cr

        # Oak lobe profile: (t_along, half_width_factor) — authentic 4-lobe sinuate contour!
        profile = [
            (0.00, 0.04),
            (0.12, 0.24),
            (0.22, 0.15),  # sinus 1
            (0.36, 0.44),  # lobe 2
            (0.46, 0.26),  # sinus 2
            (0.62, 0.52),  # lobe 3 (widest)
            (0.72, 0.31),  # sinus 3
            (0.84, 0.36),  # lobe 4
            (0.93, 0.19),
            (1.00, 0.00),
        ]

        center_verts = []
        left_verts = []
        right_verts = []
        for t, wf in profile:
            # Gentle longitudinal arch + V-cup across blade
            arch = math.sin(t * math.pi) * length * 0.09 - (t * t) * length * 0.04
            base_pt = origin + d * (t * length) + up_r * arch
            vc = self.bm.verts.new(base_pt - up_r * (width * 0.035 * wf))
            center_verts.append(vc)
            if wf > 1e-4:
                cup = up_r * (width * 0.14 * wf)
                vl = self.bm.verts.new(base_pt - side_r * (width * wf) + cup)
                vr = self.bm.verts.new(base_pt + side_r * (width * wf) + cup)
                left_verts.append(vl)
                right_verts.append(vr)
            else:
                left_verts.append(vc)
                right_verts.append(vc)

        for i in range(len(profile) - 1):
            frac = 0.5 * (profile[i][0] + profile[i + 1][0])
            col = tuple(col_base[k] * (1 - frac) + col_tip[k] * frac for k in range(3))
            tr = trans * (0.72 + 0.28 * frac)
            c0, c1 = center_verts[i], center_verts[i + 1]
            l0, l1 = left_verts[i], left_verts[i + 1]
            r0, r1 = right_verts[i], right_verts[i + 1]
            if l0 != c0 and l1 != c1:
                self.add_face((c0, c1, l1, l0), col, trans=tr, smooth=smooth)
                self.add_face((c0, r0, r1, c1), col, trans=tr, smooth=smooth)
            elif l0 == c0 and l1 != c1:
                self.add_face((c0, c1, l1), col, trans=tr, smooth=smooth)
                self.add_face((c0, r1, c1), col, trans=tr, smooth=smooth)
            elif l0 != c0 and l1 == c1:
                self.add_face((c0, c1, l0), col, trans=tr, smooth=smooth)
                self.add_face((c0, r0, c1), col, trans=tr, smooth=smooth)

    def add_leaflet(self, origin, direction, roll, length, width, col_base, col_tip, trans=0.75, smooth=0.25):
        """Add a slender 3D serrated lance-shaped Mountain Ash (Rowan) leaflet."""
        d = direction.normalized()
        up_ref = Vector((0, 0, 1)) if abs(d.z) < 0.92 else Vector((0, 1, 0))
        side = d.cross(up_ref).normalized()
        up = side.cross(d).normalized()
        cr, sr = math.cos(roll), math.sin(roll)
        side_r = side * cr + up * sr
        up_r = -side * sr + up * cr

        profile = [(0.0, 0.0), (0.22, 0.42), (0.50, 0.50), (0.78, 0.34), (1.0, 0.0)]
        c_vs, l_vs, r_vs = [], [], []
        for t, wf in profile:
            arch = math.sin(t * math.pi) * length * 0.08
            pt = origin + d * (t * length) + up_r * arch
            vc = self.bm.verts.new(pt)
            c_vs.append(vc)
            if wf > 1e-4:
                cup = up_r * (width * 0.16 * wf)
                l_vs.append(self.bm.verts.new(pt - side_r * (width * wf) + cup))
                r_vs.append(self.bm.verts.new(pt + side_r * (width * wf) + cup))
            else:
                l_vs.append(vc)
                r_vs.append(vc)

        for i in range(len(profile) - 1):
            frac = 0.5 * (profile[i][0] + profile[i + 1][0])
            col = tuple(col_base[k] * (1 - frac) + col_tip[k] * frac for k in range(3))
            tr = trans * (0.78 + 0.22 * frac)
            c0, c1 = c_vs[i], c_vs[i + 1]
            l0, l1 = l_vs[i], l_vs[i + 1]
            r0, r1 = r_vs[i], r_vs[i + 1]
            if l0 != c0 and l1 != c1:
                self.add_face((c0, c1, l1, l0), col, trans=tr, smooth=smooth)
                self.add_face((c0, r0, r1, c1), col, trans=tr, smooth=smooth)
            elif l0 == c0 and l1 != c1:
                self.add_face((c0, c1, l1), col, trans=tr, smooth=smooth)
                self.add_face((c0, r1, c1), col, trans=tr, smooth=smooth)
            elif l0 != c0 and l1 == c1:
                self.add_face((c0, c1, l0), col, trans=tr, smooth=smooth)
                self.add_face((c0, r0, c1), col, trans=tr, smooth=smooth)

    def add_sphere(self, center, radius, col, trans=0.15, smooth=0.45, u_segs=7, v_segs=5):
        """Add a small 3D berry or pine cone nub."""
        ret = bmesh.ops.create_uvsphere(self.bm, u_segments=u_segs, v_segments=v_segs, radius=radius)
        verts = ret["verts"]
        for v in verts:
            v.co += center
        vset = set(verts)
        for f in self.bm.faces:
            if f.verts[0] in vset:
                f.smooth = True
                for loop in f.loops:
                    loop[self.col_layer] = (col[0], col[1], col[2], 1.0)
                    loop[self.pbr_layer] = (trans, smooth, 0.0, 1.0)

    def finalize_object(self, scene):
        mesh = bpy.data.meshes.new(self.name)
        bmesh.ops.recalc_face_normals(self.bm, faces=self.bm.faces)
        self.bm.to_mesh(mesh)
        self.bm.free()
        obj = bpy.data.objects.new(self.name, mesh)
        scene.collection.objects.link(obj)
        return obj


def jitter_col(base, rng, amt=0.05):
    return tuple(max(0.01, min(0.98, c + rng.uniform(-amt, amt))) for c in base)


def populate_pine_shoot(builder, pts, r_start, r_end, rng, needle_len, needle_w,
                        density, col_twig, col_n_base, col_n_tip, is_scots=False):
    """Build a woody conifer shoot covered in 3D whorled pine needles."""
    n = len(pts)
    radii = [r_start * (1 - i / max(1, n - 1)) + r_end * (i / max(1, n - 1)) for i in range(n)]
    builder.add_tube(pts, radii, 6, col_twig, tuple(c * 1.15 for c in col_twig), smooth=0.14)

    # Walk along shoot segments adding dense 3D needle whorls
    total_len = sum((pts[i + 1] - pts[i]).length for i in range(n - 1))
    num_steps = max(8, int(total_len * density))
    for s in range(num_steps):
        u = (s + rng.uniform(0.0, 0.8)) / num_steps
        u = min(0.995, max(0.04, u))
        # Interpolate point & tangent
        fidx = u * (n - 1)
        idx = min(n - 2, int(fidx))
        frac = fidx - idx
        p = pts[idx].lerp(pts[idx + 1], frac)
        tang = (pts[idx + 1] - pts[idx]).normalized()
        up_ref = Vector((0, 0, 1)) if abs(tang.z) < 0.9 else Vector((1, 0, 0))
        side1 = tang.cross(up_ref).normalized()
        side2 = tang.cross(side1).normalized()

        # Scots pine needles cluster in fuller feathery fascicles toward outer 75% of shoot
        if is_scots and u < 0.16 and rng.random() < 0.55:
            continue

        whorl_count = rng.randint(4, 6) if not is_scots else rng.randint(5, 7)
        for k in range(whorl_count):
            az = (2.0 * math.pi * k) / whorl_count + s * 1.13 + rng.uniform(-0.25, 0.25)
            # Flatten slightly toward XY camera plane while preserving real 3D Z-depth for normal/AO!
            radial = side1 * math.cos(az) + side2 * (math.sin(az) * 0.52)
            fwd_bias = rng.uniform(0.45, 0.95) if not is_scots else rng.uniform(0.35, 0.88)
            ndir = (radial * (1.0 - 0.35 * u) + tang * fwd_bias).normalized()
            l_scale = (0.72 + 0.36 * math.sin(u * math.pi * 0.85 + 0.2)) * rng.uniform(0.84, 1.16)
            cb = jitter_col(col_n_base, rng, 0.032)
            ct = jitter_col(col_n_tip, rng, 0.040)
            # Occasional warm dry needle in fall/inner shoots
            if rng.random() < 0.06:
                cb = (cb[0] * 1.35 + 0.05, cb[1] * 0.92, cb[2] * 0.65)
                ct = (ct[0] * 1.45 + 0.06, ct[1] * 0.90, ct[2] * 0.55)
            builder.add_needle(
                p + radial * (r_start * 0.35),
                ndir,
                Vector((0, 0, 1)),
                needle_len * l_scale,
                needle_w * rng.uniform(0.88, 1.15),
                cb, ct,
                trans=rng.uniform(0.70, 0.86),
                smooth=rng.uniform(0.22, 0.32),
            )


def make_curve_pts(p0, p1, bend_vec, steps=5):
    pts = []
    for i in range(steps):
        t = i / (steps - 1)
        p = p0.lerp(p1, t) + bend_vec * math.sin(t * math.pi)
        pts.append(p)
    return pts


def build_conifer_atlas_scene(scene, season):
    """Build all 4 conifer quadrants in world X in [-1, 1], Y in [-1, 1]."""
    rng = random.Random(4201 if season == "spring" else 4202)
    b = BotanicalMeshBuilder(f"ConiferAtlas_{season}")

    if season == "spring":
        # Calibrated directly to HBS Highlands Spring linear RGB targets (retail_profiles.json):
        #   tallPine_needles: warm sunlit yellow-olive (HSV 70-78deg, lin ~[0.05..0.09, 0.07..0.11, 0.008..0.020])
        #   scotsPine_needles: warm sage-olive (HSV 66deg, lin ~[0.033..0.055, 0.037..0.068, 0.006..0.014])
        #   deadTwigs: pale bleached silver-grey-brown (HSV 16deg, lin ~[0.21, 0.17, 0.15])
        tp_twig = (0.145, 0.120, 0.100)
        tp_base = (0.042, 0.056, 0.008)
        tp_tip  = (0.112, 0.138, 0.022)

        sp_twig = (0.155, 0.105, 0.078)
        sp_base = (0.032, 0.040, 0.007)
        sp_tip  = (0.078, 0.092, 0.017)
        cone_col = (0.135, 0.105, 0.082)
        dead_base = (0.195, 0.165, 0.150)
        dead_tip  = (0.255, 0.215, 0.198)
    else:
        # Calibrated directly to HBS Highlands Fall linear RGB targets (retail_profiles.json):
        #   tallPine_needles: warm autumn olive-gold (HSV 56-65deg)
        #   scotsPine_needles: warm muted olive (HSV 57deg)
        tp_twig = (0.145, 0.120, 0.102)
        tp_base = (0.050, 0.052, 0.006)
        tp_tip  = (0.138, 0.142, 0.020)

        sp_twig = (0.160, 0.105, 0.078)
        sp_base = (0.036, 0.035, 0.006)
        sp_tip  = (0.088, 0.084, 0.014)
        cone_col = (0.135, 0.102, 0.080)
        dead_base = (0.225, 0.188, 0.176)
        dead_tip  = (0.285, 0.240, 0.228)

    # --- Q0 (Top-Left: X in [-0.95, -0.05], Y in [0.05, 0.95]): Tall Pine Main Bough ---
    q0_root = Vector((-0.50, 0.08, -0.02))
    q0_tip  = Vector((-0.50, 0.90, 0.04))
    main_pts = make_curve_pts(q0_root, q0_tip, Vector((0.025, 0.0, 0.03)), 7)
    populate_pine_shoot(b, main_pts, 0.016, 0.004, rng, 0.095, 0.011, 95, tp_twig, tp_base, tp_tip)

    # Lateral bough pairs fanning outward like a real spruce/pine spray
    laterals = [
        (0.14, -1, 0.34, 0.18), (0.17, +1, 0.33, 0.17),
        (0.30, -1, 0.38, 0.22), (0.33, +1, 0.37, 0.21),
        (0.47, -1, 0.34, 0.23), (0.50, +1, 0.33, 0.22),
        (0.64, -1, 0.26, 0.20), (0.67, +1, 0.25, 0.19),
        (0.79, -1, 0.17, 0.14), (0.81, +1, 0.16, 0.14),
    ]
    for t_pos, side_sgn, dx, dy in laterals:
        fidx = t_pos * (len(main_pts) - 1)
        idx = min(len(main_pts) - 2, int(fidx))
        orig = main_pts[idx].lerp(main_pts[idx + 1], fidx - idx)
        end = orig + Vector((side_sgn * dx * rng.uniform(0.92, 1.08), dy * rng.uniform(0.92, 1.08), rng.uniform(-0.02, 0.05)))
        end.x = max(-0.91, min(-0.09, end.x))
        end.y = min(0.91, end.y)
        lpts = make_curve_pts(orig, end, Vector((0.0, 0.025, 0.025)), 5)
        populate_pine_shoot(b, lpts, 0.009, 0.003, rng, 0.088, 0.010, 95, tp_twig, tp_base, tp_tip)
        # Sub-twigs on larger laterals
        if dx > 0.28:
            for sub_t, sub_ang in [(0.45, 0.45), (0.62, -0.35)]:
                s_orig = lpts[2] if sub_t < 0.55 else lpts[3]
                dir_l = (end - orig).normalized()
                ca, sa = math.cos(sub_ang * side_sgn), math.sin(sub_ang * side_sgn)
                s_dir = Vector((dir_l.x * ca - dir_l.y * sa, dir_l.x * sa + dir_l.y * ca, 0.08)).normalized()
                s_end = s_orig + s_dir * rng.uniform(0.13, 0.18)
                s_end.x = max(-0.91, min(-0.09, s_end.x))
                s_end.y = max(0.09, min(0.91, s_end.y))
                populate_pine_shoot(b, make_curve_pts(s_orig, s_end, Vector((0, 0, 0.015)), 4),
                                    0.005, 0.0025, rng, 0.075, 0.0095, 90, tp_twig, tp_base, tp_tip)
    # 3 small cones near main forks
    for ct in (0.31, 0.50, 0.65):
        p = q0_root.lerp(q0_tip, ct) + Vector((rng.uniform(-0.05, 0.05), 0.0, 0.05))
        b.add_sphere(p, 0.022, cone_col, trans=0.0, smooth=0.18)

    # --- Q1 (Top-Right: X in [0.05, 0.95], Y in [0.05, 0.95]): Tall Pine Dense Crown Rosette ---
    q1_c = Vector((0.50, 0.48, -0.02))
    num_spokes = 11
    for i in range(num_spokes):
        ang = (2.0 * math.pi * i) / num_spokes + rng.uniform(-0.14, 0.14)
        rad = rng.uniform(0.32, 0.40)
        end = q1_c + Vector((math.cos(ang) * rad, math.sin(ang) * rad, rng.uniform(0.01, 0.06)))
        end.x = max(0.09, min(0.91, end.x))
        end.y = max(0.09, min(0.91, end.y))
        pts = make_curve_pts(q1_c, end, Vector((-math.sin(ang) * 0.03, math.cos(ang) * 0.03, 0.025)), 5)
        populate_pine_shoot(b, pts, 0.010, 0.003, rng, 0.092, 0.011, 100, tp_twig, tp_base, tp_tip)
        # Inner layered tuft
        mid = q1_c.lerp(end, 0.55)
        ang2 = ang + rng.choice([-0.42, 0.42])
        end2 = mid + Vector((math.cos(ang2) * 0.16, math.sin(ang2) * 0.16, 0.04))
        end2.x = max(0.09, min(0.91, end2.x))
        end2.y = max(0.09, min(0.91, end2.y))
        populate_pine_shoot(b, make_curve_pts(mid, end2, Vector((0, 0, 0.02)), 4),
                            0.006, 0.0025, rng, 0.080, 0.010, 95, tp_twig, tp_base, tp_tip)

    # --- Q2 (Bottom-Left: X in [-0.95, -0.05], Y in [-0.95, -0.05]): Scots Pine Umbrella Bough ---
    q2_root = Vector((-0.50, -0.90, -0.03))
    q2_fork = Vector((-0.49, -0.52, 0.0))
    b.add_tube(make_curve_pts(q2_root, q2_fork, Vector((0.03, 0.0, 0.02)), 5),
               [0.020, 0.017, 0.015, 0.013, 0.011], 7, sp_twig, sp_twig, smooth=0.15)
    scots_branches = [
        Vector((-0.86, -0.40, 0.02)),
        Vector((-0.78, -0.15, 0.05)),
        Vector((-0.52, -0.10, 0.06)),
        Vector((-0.24, -0.16, 0.05)),
        Vector((-0.14, -0.42, 0.02)),
        Vector((-0.68, -0.62, 0.01)),
        Vector((-0.30, -0.60, 0.01)),
    ]
    for tip in scots_branches:
        orig = q2_root.lerp(q2_fork, rng.uniform(0.55, 1.0))
        pts = make_curve_pts(orig, tip, Vector((rng.uniform(-0.04, 0.04), rng.uniform(-0.03, 0.04), 0.03)), 5)
        populate_pine_shoot(b, pts, 0.011, 0.0035, rng, 0.098, 0.0105, 105, sp_twig, sp_base, sp_tip, is_scots=True)
        # Bushy tufted sub-twigs near Scots pine tips (classic umbrella clouds)
        for k in range(2):
            ang = rng.uniform(-0.85, 0.85)
            d = (tip - orig).normalized()
            ca, sa = math.cos(ang), math.sin(ang)
            sd = Vector((d.x * ca - d.y * sa, d.x * sa + d.y * ca, 0.15)).normalized()
            s_orig = pts[2] if k == 0 else pts[3]
            s_tip = s_orig + sd * rng.uniform(0.14, 0.21)
            s_tip.x = max(-0.91, min(-0.09, s_tip.x))
            s_tip.y = max(-0.91, min(-0.09, s_tip.y))
            populate_pine_shoot(b, make_curve_pts(s_orig, s_tip, Vector((0, 0, 0.02)), 4),
                                0.006, 0.003, rng, 0.088, 0.010, 105, sp_twig, sp_base, sp_tip, is_scots=True)

    # --- Q3 (Bottom-Right: X in [0.05, 0.95], Y in [-0.95, -0.05]): Weathered Bare Dead Pine Twig Spray (ZERO needles!) ---
    # Used strictly on dead whorls of tallPine_shapeC/E/F and tallFallenPine_shapeA.
    def add_dead_twig_branch(p0, p1, r0, r1, depth):
        mid_off = Vector((rng.uniform(-0.035, 0.035), rng.uniform(-0.025, 0.025), rng.uniform(0.008, 0.025)))
        pts = make_curve_pts(p0, p1, mid_off, 5)
        rads = [r0 * (1.0 - t / 4.0) + r1 * (t / 4.0) for t in range(5)]
        b.add_tube(pts, rads, 6 if depth == 0 else 5, dead_base, dead_tip, smooth=0.10)
        if depth >= 2:
            return
        n_sub = 4 if depth == 0 else 2
        for k in range(n_sub):
            u = 0.26 + 0.62 * (k / max(1, n_sub - 1)) + rng.uniform(-0.04, 0.04)
            u = min(0.92, max(0.20, u))
            fi = u * 4.0
            idx = min(3, int(fi))
            orig = pts[idx].lerp(pts[idx + 1], fi - idx)
            d = (p1 - p0).normalized()
            sgn = -1.0 if (k % 2 == 0) else 1.0
            ang = sgn * rng.uniform(0.45, 1.05)
            ca, sa = math.cos(ang), math.sin(ang)
            sd = Vector((d.x * ca - d.y * sa, d.x * sa + d.y * ca, rng.uniform(-0.04, 0.08))).normalized()
            slen = (p1 - p0).length * rng.uniform(0.36, 0.56) * (0.72 ** depth)
            tip = orig + sd * slen
            tip.x = max(0.08, min(0.92, tip.x))
            tip.y = max(-0.92, min(-0.08, tip.y))
            add_dead_twig_branch(orig, tip, r0 * 0.58, max(0.0028, r1 * 0.65), depth + 1)

    q3_root = Vector((0.50, -0.90, -0.02))
    add_dead_twig_branch(q3_root, Vector((0.51, -0.14, 0.03)), 0.017, 0.0045, 0)
    add_dead_twig_branch(Vector((0.50, -0.76, -0.01)), Vector((0.16, -0.44, 0.02)), 0.013, 0.0038, 1)
    add_dead_twig_branch(Vector((0.50, -0.72, -0.01)), Vector((0.84, -0.42, 0.02)), 0.013, 0.0038, 1)
    add_dead_twig_branch(Vector((0.50, -0.52, 0.00)), Vector((0.18, -0.18, 0.03)), 0.010, 0.0032, 1)
    add_dead_twig_branch(Vector((0.50, -0.48, 0.00)), Vector((0.82, -0.16, 0.03)), 0.010, 0.0032, 1)

    return b.finalize_object(scene)


def populate_oak_twig(builder, pts, r_start, r_end, rng, col_twig, palette_pairs, leaf_scale=1.0, density=24):
    """Populate a woody oak twig with dense overlapping 3D lobed oak leaves."""
    n = len(pts)
    radii = [r_start * (1 - i / max(1, n - 1)) + r_end * (i / max(1, n - 1)) for i in range(n)]
    builder.add_tube(pts, radii, 6, col_twig, tuple(c * 1.1 for c in col_twig), smooth=0.14)

    total_len = sum((pts[i + 1] - pts[i]).length for i in range(n - 1))
    num_leaves = max(6, int(total_len * density))
    for i in range(num_leaves):
        u = (i + rng.uniform(0.0, 0.85)) / num_leaves
        u = min(0.99, max(0.10, u))
        fidx = u * (n - 1)
        idx = min(n - 2, int(fidx))
        p = pts[idx].lerp(pts[idx + 1], fidx - idx)
        tang = (pts[idx + 1] - pts[idx]).normalized()
        side_sgn = 1.0 if (i % 2 == 0) else -1.0
        ang = side_sgn * rng.uniform(0.35, 1.25)
        ca, sa = math.cos(ang), math.sin(ang)
        ldir = Vector((tang.x * ca - tang.y * sa, tang.x * sa + tang.y * ca, rng.uniform(0.10, 0.45))).normalized()
        cb, ct = rng.choice(palette_pairs)
        cb = jitter_col(cb, rng, 0.025)
        ct = jitter_col(ct, rng, 0.032)
        llen = rng.uniform(0.13, 0.185) * leaf_scale
        lwid = llen * rng.uniform(0.58, 0.72)
        builder.add_oak_leaf(
            p + Vector((0, 0, rng.uniform(-0.015, 0.045))),
            ldir,
            rng.uniform(-0.42, 0.42),
            llen, lwid, cb, ct,
            trans=rng.uniform(0.65, 0.80),
            smooth=rng.uniform(0.22, 0.32),
        )
    # Terminal rosette of 3 leaves at shoot tip
    tang = (pts[-1] - pts[-2]).normalized()
    for ang in (-0.55, 0.0, 0.55):
        ca, sa = math.cos(ang), math.sin(ang)
        ldir = Vector((tang.x * ca - tang.y * sa, tang.x * sa + tang.y * ca, rng.uniform(0.15, 0.35))).normalized()
        cb, ct = rng.choice(palette_pairs)
        llen = rng.uniform(0.12, 0.16) * leaf_scale
        builder.add_oak_leaf(pts[-1] + Vector((0, 0, 0.02)), ldir, rng.uniform(-0.3, 0.3),
                             llen, llen * 0.64, jitter_col(cb, rng, 0.025), jitter_col(ct, rng, 0.03))


def populate_rowan_frond(builder, origin, direction, length, rng, col_stem, palette_pairs):
    """Add a complete compound pinnate Mountain Ash (Rowan) leaf (9-11 paired leaflets + terminal)."""
    d = direction.normalized()
    tip = origin + d * length
    bend = Vector((-d.y, d.x, 0.0)) * rng.uniform(-0.03, 0.03) + Vector((0, 0, 0.025))
    pts = make_curve_pts(origin, tip, bend, 5)
    builder.add_tube(pts, [0.0038, 0.0032, 0.0026, 0.0020, 0.0014], 4, col_stem, col_stem, smooth=0.16)

    pairs = rng.randint(4, 5)
    for k in range(pairs):
        u = 0.20 + (0.68 * k) / max(1, pairs - 1)
        fidx = u * (len(pts) - 1)
        idx = min(len(pts) - 2, int(fidx))
        p = pts[idx].lerp(pts[idx + 1], fidx - idx)
        tang = (pts[idx + 1] - pts[idx]).normalized()
        size_env = math.sin(u * math.pi * 0.85 + 0.25)
        llen = length * rng.uniform(0.28, 0.34) * (0.72 + 0.35 * size_env)
        lwid = llen * 0.36
        for sgn in (-1.0, 1.0):
            ang = sgn * rng.uniform(0.95, 1.25)
            ca, sa = math.cos(ang), math.sin(ang)
            ldir = Vector((tang.x * ca - tang.y * sa, tang.x * sa + tang.y * ca, rng.uniform(0.08, 0.30))).normalized()
            cb, ct = rng.choice(palette_pairs)
            builder.add_leaflet(
                p + Vector((0, 0, rng.uniform(-0.005, 0.02))),
                ldir, rng.uniform(-0.35, 0.35),
                llen, lwid,
                jitter_col(cb, rng, 0.022), jitter_col(ct, rng, 0.028),
                trans=rng.uniform(0.68, 0.84), smooth=rng.uniform(0.22, 0.30),
            )
    # Terminal leaflet
    cb, ct = rng.choice(palette_pairs)
    builder.add_leaflet(tip, (d + Vector((0, 0, 0.15))).normalized(), rng.uniform(-0.25, 0.25),
                        length * 0.28, length * 0.10, jitter_col(cb, rng, 0.022), jitter_col(ct, rng, 0.028))


def add_rowan_berry_cluster(builder, center, rng, col_berry, count=14):
    for _ in range(count):
        off = Vector((rng.uniform(-0.048, 0.048), rng.uniform(-0.048, 0.048), rng.uniform(0.02, 0.065)))
        builder.add_sphere(center + off, rng.uniform(0.012, 0.017), jitter_col(col_berry, rng, 0.04),
                           trans=0.18, smooth=0.52)


def build_deciduous_atlas_scene(scene, season):
    """Build all 4 deciduous quadrants (Oak Q0/Q1, Mountain Ash Q2/Q3)."""
    rng = random.Random(5301 if season == "spring" else 5302)
    b = BotanicalMeshBuilder(f"DeciduousAtlas_{season}")

    twig_col = (0.115, 0.100, 0.088)
    if season == "spring":
        # Calibrated directly to HBS Highlands Spring linear RGB targets (retail_profiles.json):
        #   oak_leaves: warm muted Highland olive (HSV 63deg, lin ~[0.077, 0.081, 0.027])
        #   mountainAsh_leaves: warm sage-olive (HSV 71deg, lin ~[0.068, 0.081, 0.027])
        oak_pal = [
            ((0.062, 0.068, 0.021), (0.102, 0.110, 0.034)),
            ((0.074, 0.078, 0.024), (0.118, 0.122, 0.038)),
            ((0.052, 0.060, 0.018), (0.088, 0.096, 0.030)),
        ]
        ash_pal = [
            ((0.056, 0.068, 0.022), (0.094, 0.112, 0.035)),
            ((0.048, 0.060, 0.020), (0.082, 0.098, 0.031)),
        ]
        berry_col = (0.28, 0.19, 0.08)
        dead_dec_base = (0.068, 0.058, 0.054)
        dead_dec_tip  = (0.095, 0.082, 0.076)
    else:
        # Calibrated directly to HBS Highlands Fall linear RGB targets (retail_profiles.json):
        #   oak_leaves: rich amber-ochre gold (HSV 39deg, lin ~[0.137, 0.065, 0.005])
        #   mountainAsh_leaves: deep crimson/burgundy (HSV 5deg, lin ~[0.109, 0.021, 0.016])
        oak_pal = [
            ((0.115, 0.055, 0.005), (0.195, 0.098, 0.009)),  # amber ochre
            ((0.098, 0.044, 0.004), (0.168, 0.076, 0.008)),  # russet gold
            ((0.086, 0.062, 0.008), (0.145, 0.092, 0.012)),  # olive-amber transition
        ]
        ash_pal = [
            ((0.092, 0.018, 0.014), (0.155, 0.032, 0.024)),  # deep crimson
            ((0.076, 0.016, 0.013), (0.128, 0.026, 0.020)),  # burgundy
        ]
        berry_col = (0.36, 0.045, 0.022)
        dead_dec_base = (0.072, 0.062, 0.056)
        dead_dec_tip  = (0.102, 0.088, 0.080)

    # --- Q0 (Top-Left): Highland Oak Main Leafy Spray ---
    q0_root = Vector((-0.50, 0.10, -0.02))
    q0_branches = [
        (q0_root, Vector((-0.52, 0.82, 0.02)), Vector((0.03, 0.0, 0.02))),
        (Vector((-0.50, 0.28, -0.01)), Vector((-0.82, 0.56, 0.02)), Vector((-0.03, 0.04, 0.02))),
        (Vector((-0.50, 0.30, -0.01)), Vector((-0.18, 0.58, 0.02)), Vector((0.03, 0.04, 0.02))),
        (Vector((-0.51, 0.52, 0.00)), Vector((-0.78, 0.78, 0.03)), Vector((-0.02, 0.03, 0.02))),
        (Vector((-0.51, 0.54, 0.00)), Vector((-0.22, 0.80, 0.03)), Vector((0.02, 0.03, 0.02))),
        (Vector((-0.50, 0.22, -0.01)), Vector((-0.74, 0.30, 0.01)), Vector((0.0, -0.03, 0.01))),
        (Vector((-0.50, 0.22, -0.01)), Vector((-0.26, 0.32, 0.01)), Vector((0.0, -0.03, 0.01))),
    ]
    for p0, p1, bend in q0_branches:
        pts = make_curve_pts(p0, p1, bend, 5)
        populate_oak_twig(b, pts, 0.011, 0.0035, rng, twig_col, oak_pal, leaf_scale=1.0, density=36)

    # --- Q1 (Top-Right): Highland Oak Dense Crown Cluster ---
    q1_c = Vector((0.50, 0.50, -0.02))
    for i in range(9):
        ang = (2.0 * math.pi * i) / 9.0 + rng.uniform(-0.18, 0.18)
        rad = rng.uniform(0.24, 0.34)
        tip = q1_c + Vector((math.cos(ang) * rad, math.sin(ang) * rad, rng.uniform(0.01, 0.05)))
        pts = make_curve_pts(q1_c, tip, Vector((rng.uniform(-0.03, 0.03), rng.uniform(-0.03, 0.03), 0.02)), 4)
        populate_oak_twig(b, pts, 0.008, 0.003, rng, twig_col, oak_pal, leaf_scale=0.98, density=40)

    # --- Q2 (Bottom-Left): Mountain Ash (Rowan) Pinnate Spray + Berries ---
    q2_root = Vector((-0.50, -0.90, -0.02))
    q2_tip = Vector((-0.50, -0.22, 0.01))
    stem_pts = make_curve_pts(q2_root, q2_tip, Vector((0.025, 0.0, 0.02)), 6)
    b.add_tube(stem_pts, [0.011, 0.009, 0.007, 0.006, 0.005, 0.0035], 6, twig_col, twig_col, smooth=0.14)
    frond_specs = [
        (0.14, -1.20, 0.34), (0.16, +1.16, 0.33),
        (0.26, -1.05, 0.38), (0.29, +1.02, 0.37),
        (0.40, -0.92, 0.40), (0.43, +0.90, 0.39),
        (0.54, -0.78, 0.38), (0.57, +0.76, 0.37),
        (0.68, -0.64, 0.35), (0.71, +0.62, 0.34),
        (0.82, -0.46, 0.31), (0.85, +0.44, 0.30),
        (0.94, -0.24, 0.27), (0.96, +0.22, 0.26),
        (0.98,  0.00, 0.27),
        # Central overlapping infill fronds for rich coverage
        (0.32, -0.35, 0.32), (0.50, +0.32, 0.32), (0.66, -0.25, 0.30),
    ]
    for u, ang, flen in frond_specs:
        fidx = u * (len(stem_pts) - 1)
        idx = min(len(stem_pts) - 2, int(fidx))
        orig = stem_pts[idx].lerp(stem_pts[idx + 1], fidx - idx)
        # Base direction is +Y
        fdir = Vector((math.sin(ang), math.cos(ang), rng.uniform(0.04, 0.18))).normalized()
        # Clamp length so leaflets stay inside quadrant [-0.94, -0.06] x [-0.94, -0.06]
        populate_rowan_frond(b, orig, fdir, flen * 0.92, rng, twig_col, ash_pal)
    add_rowan_berry_cluster(b, Vector((-0.56, -0.44, 0.04)), rng, berry_col, count=16)
    add_rowan_berry_cluster(b, Vector((-0.42, -0.30, 0.04)), rng, berry_col, count=14)

    # --- Q3 (Bottom-Right): Weathered Bare Deciduous Branch Fork (ZERO leaves!) ---
    # Used strictly on mountainAsh_shapeB (which is a bare weathered Highland tree in retail).
    def add_bare_ash_branch(p0, p1, r0, r1, depth):
        mid_off = Vector((rng.uniform(-0.04, 0.04), rng.uniform(-0.03, 0.03), rng.uniform(0.008, 0.025)))
        pts = make_curve_pts(p0, p1, mid_off, 5)
        rads = [r0 * (1.0 - t / 4.0) + r1 * (t / 4.0) for t in range(5)]
        b.add_tube(pts, rads, 6 if depth == 0 else 5, dead_dec_base, dead_dec_tip, smooth=0.11)
        if depth >= 2:
            return
        n_sub = 3 if depth == 0 else 2
        for k in range(n_sub):
            u = 0.30 + 0.58 * (k / max(1, n_sub - 1)) + rng.uniform(-0.04, 0.04)
            u = min(0.92, max(0.24, u))
            fi = u * 4.0
            idx = min(3, int(fi))
            orig = pts[idx].lerp(pts[idx + 1], fi - idx)
            d = (p1 - p0).normalized()
            sgn = -1.0 if (k % 2 == 0) else 1.0
            ang = sgn * rng.uniform(0.40, 0.90)
            ca, sa = math.cos(ang), math.sin(ang)
            sd = Vector((d.x * ca - d.y * sa, d.x * sa + d.y * ca, rng.uniform(-0.04, 0.08))).normalized()
            slen = (p1 - p0).length * rng.uniform(0.42, 0.62) * (0.72 ** depth)
            tip = orig + sd * slen
            tip.x = max(0.08, min(0.92, tip.x))
            tip.y = max(-0.92, min(-0.08, tip.y))
            add_bare_ash_branch(orig, tip, r0 * 0.60, max(0.0026, r1 * 0.65), depth + 1)

    q3_root = Vector((0.50, -0.90, -0.02))
    add_bare_ash_branch(q3_root, Vector((0.49, -0.14, 0.03)), 0.018, 0.0042, 0)
    add_bare_ash_branch(Vector((0.50, -0.74, -0.01)), Vector((0.18, -0.34, 0.02)), 0.013, 0.0036, 1)
    add_bare_ash_branch(Vector((0.50, -0.68, -0.01)), Vector((0.82, -0.32, 0.02)), 0.013, 0.0036, 1)
    add_bare_ash_branch(Vector((0.49, -0.46, 0.01)), Vector((0.24, -0.15, 0.03)), 0.010, 0.0030, 1)
    add_bare_ash_branch(Vector((0.49, -0.44, 0.01)), Vector((0.76, -0.14, 0.03)), 0.010, 0.0030, 1)

    return b.finalize_object(scene)


# ---------------------------------------------------------------------------
# Shader Builders for Each Cycles Bake Pass
# ---------------------------------------------------------------------------

def make_pass_material(pass_type):
    mat = bpy.data.materials.new(f"BakeMat_{pass_type}")
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    emit = nt.nodes.new("ShaderNodeEmission")
    nt.links.new(emit.outputs["Emission"], out.inputs["Surface"])

    if pass_type == "alb":
        attr = nt.nodes.new("ShaderNodeAttribute")
        attr.attribute_name = "AlbCol"
        nt.links.new(attr.outputs["Color"], emit.inputs["Color"])

    elif pass_type == "nrm":
        # OpenGL tangent-space normal for orthographic +Z camera:
        # World normal (nx, ny, nz) -> clamp nz >= 0.05 -> (n * 0.5 + 0.5)
        geom = nt.nodes.new("ShaderNodeNewGeometry")
        sep = nt.nodes.new("ShaderNodeSeparateXYZ")
        comb = nt.nodes.new("ShaderNodeCombineXYZ")
        nt.links.new(geom.outputs["Normal"], sep.inputs["Vector"])

        # Flip backfacing normal toward camera if needed (dot with +Z < 0)
        # Using Backfacing node to flip normal cleanly
        flip = nt.nodes.new("ShaderNodeVectorMath")
        flip.operation = "SCALE"
        flip.inputs["Scale"].default_value = -1.0
        nt.links.new(geom.outputs["Normal"], flip.inputs[0])

        mix_n = nt.nodes.new("ShaderNodeMix")
        mix_n.data_type = "VECTOR"
        nt.links.new(geom.outputs["Backfacing"], mix_n.inputs["Factor"])
        nt.links.new(geom.outputs["Normal"], mix_n.inputs["A"])
        nt.links.new(flip.outputs["Vector"], mix_n.inputs["B"])

        # Encode N * 0.5 + 0.5
        mul = nt.nodes.new("ShaderNodeVectorMath")
        mul.operation = "MULTIPLY_ADD"
        mul.inputs[1].default_value = (0.5, 0.5, 0.5)
        mul.inputs[2].default_value = (0.5, 0.5, 0.5)
        nt.links.new(mix_n.outputs["Result"], mul.inputs[0])
        nt.links.new(mul.outputs["Vector"], emit.inputs["Color"])

    elif pass_type == "amb":
        ao = nt.nodes.new("ShaderNodeAmbientOcclusion")
        ao.samples = 16
        ao.inputs["Distance"].default_value = 0.22
        ao.inputs["Color"].default_value = (1.0, 1.0, 1.0, 1.0)
        # Lift minimum AO slightly so foliage never crushes black
        ramp = nt.nodes.new("ShaderNodeMapRange")
        ramp.inputs["From Min"].default_value = 0.0
        ramp.inputs["From Max"].default_value = 1.0
        ramp.inputs["To Min"].default_value = 0.30
        ramp.inputs["To Max"].default_value = 1.0
        nt.links.new(ao.outputs["AO"], ramp.inputs["Value"])
        comb = nt.nodes.new("ShaderNodeCombineColor")
        nt.links.new(ramp.outputs["Result"], comb.inputs["Red"])
        nt.links.new(ramp.outputs["Result"], comb.inputs["Green"])
        nt.links.new(ramp.outputs["Result"], comb.inputs["Blue"])
        nt.links.new(comb.outputs["Color"], emit.inputs["Color"])

    elif pass_type == "pbr":
        # Render R = transmission, G = smoothness, B = 0 directly
        attr = nt.nodes.new("ShaderNodeAttribute")
        attr.attribute_name = "PbrData"
        nt.links.new(attr.outputs["Color"], emit.inputs["Color"])

    return mat


def load_png_rgba(path):
    img = bpy.data.images.load(path, check_existing=False)
    # CRITICAL: Read raw stored PNG bytes directly as [0..1] without sRGB->linear double-gamma!
    img.colorspace_settings.name = "Non-Color"
    w, h = img.size
    arr = np.empty(w * h * 4, dtype=np.float32)
    img.pixels.foreach_get(arr)
    bpy.data.images.remove(img)
    return arr.reshape((h, w, 4))


def save_png_rgba(path, arr, is_srgb=False):
    h, w, _ = arr.shape
    img = bpy.data.images.new("TmpSave", width=w, height=h, alpha=True, float_buffer=False)
    img.colorspace_settings.name = "sRGB" if is_srgb else "Non-Color"
    # Note: Blender's save_render / save converts from linear if colorspace is sRGB;
    # to write exact byte values without double gamma, tag image as Non-Color (raw bytes)
    # when `arr` is ALREADY in target encoding (sRGB for alb, linear for data maps)!
    img.colorspace_settings.name = "Non-Color"
    img.pixels.foreach_set(np.clip(arr, 0.0, 1.0).ravel())
    img.filepath_raw = path
    img.file_format = "PNG"
    img.save()
    bpy.data.images.remove(img)


def dilate_rgb(rgba, alpha_mask, iterations=32):
    """Iterative 8-neighbor RGB dilation into transparent pixels to prevent mipmap halos."""
    rgb = rgba[..., :3].copy()
    valid = (alpha_mask > 0.25).copy()
    for _ in range(iterations):
        if valid.all():
            break
        acc = np.zeros_like(rgb)
        cnt = np.zeros(valid.shape, dtype=np.float32)
        for dy in (-1, 0, 1):
            for dx in (-1, 0, 1):
                if dx == 0 and dy == 0:
                    continue
                v_s = np.roll(np.roll(valid, dy, axis=0), dx, axis=1)
                c_s = np.roll(np.roll(rgb, dy, axis=0), dx, axis=1)
                # Prevent wrap-around across atlas borders
                if dy == 1: v_s[0, :] = False
                elif dy == -1: v_s[-1, :] = False
                if dx == 1: v_s[:, 0] = False
                elif dx == -1: v_s[:, -1] = False
                acc += c_s * v_s[..., None]
                cnt += v_s.astype(np.float32)
        fill = (~valid) & (cnt > 0)
        if not fill.any():
            break
        rgb[fill] = acc[fill] / cnt[fill, None]
        valid[fill] = True
    out = rgba.copy()
    out[..., :3] = rgb
    return out


def render_pass(scene, obj, pass_type, out_path, samples, raw=False):
    mat = make_pass_material(pass_type)
    obj.data.materials.clear()
    obj.data.materials.append(mat)
    scene.cycles.samples = samples
    scene.view_settings.view_transform = "Raw" if raw else "Standard"
    scene.view_settings.look = "None"
    scene.view_settings.exposure = 0.0
    scene.view_settings.gamma = 1.0
    scene.render.filepath = out_path
    bpy.ops.render.render(write_still=True)
    bpy.data.materials.remove(mat)


def bake_atlas(kind, season):
    os.makedirs(TEX_DIR, exist_ok=True)
    prefix = f"ucuTxrTree_{kind}_highland_{season}"
    print(f"\n=== Baking 2K foliage atlas: {prefix} ===")
    scene = reset_scene()
    if kind == "conifer":
        obj = build_conifer_atlas_scene(scene, season)
    else:
        obj = build_deciduous_atlas_scene(scene, season)

    print(f"  3D botanical mesh: {len(obj.data.vertices)} verts, {len(obj.data.polygons)} polys")

    tmp_alb = os.path.join(TEX_DIR, f"_tmp_{prefix}_alb.png")
    tmp_nrm = os.path.join(TEX_DIR, f"_tmp_{prefix}_nrm.png")
    tmp_amb = os.path.join(TEX_DIR, f"_tmp_{prefix}_amb.png")
    tmp_pbr = os.path.join(TEX_DIR, f"_tmp_{prefix}_pbr.png")

    render_pass(scene, obj, "alb", tmp_alb, samples=6,  raw=False)
    render_pass(scene, obj, "nrm", tmp_nrm, samples=6,  raw=True)
    render_pass(scene, obj, "amb", tmp_amb, samples=12, raw=True)
    render_pass(scene, obj, "pbr", tmp_pbr, samples=6,  raw=True)

    # Load all passes and dilate RGB across transparent regions
    alb = load_png_rgba(tmp_alb)
    nrm = load_png_rgba(tmp_nrm)
    amb = load_png_rgba(tmp_amb)
    pbr = load_png_rgba(tmp_pbr)

    alpha = alb[..., 3].copy()
    coverage = float((alpha > 0.42).mean()) * 100.0
    print(f"  Alpha coverage (>0.42): {coverage:.1f}%")
    # Log per-quadrant calibrated sRGB/HSV against retail_profiles.json targets
    import colorsys
    h2, w2 = alb.shape[0] // 2, alb.shape[1] // 2
    # Note: Blender pixels array row 0 is bottom (V=0), row H-1 is top (V=1)
    q_slices = [
        ("Q0_TL", alb[h2:, :w2]),
        ("Q1_TR", alb[h2:, w2:]),
        ("Q2_BL", alb[:h2, :w2]),
        ("Q3_BR", alb[:h2, w2:]),
    ]
    for qn, qimg in q_slices:
        qm = qimg[..., 3] > 0.45
        if qm.sum() > 20:
            med = np.median(qimg[qm, :3], axis=0)
            hsv = colorsys.rgb_to_hsv(float(med[0]), float(med[1]), float(med[2]))
            print(f"    {qn}: cov={qm.mean()*100:4.1f}% med_sRGB=[{med[0]:.3f},{med[1]:.3f},{med[2]:.3f}] HSV=[{hsv[0]*360:5.1f}deg,{hsv[1]*100:4.1f}%,{hsv[2]*100:4.1f}%]")

    # Dilate albedo (keep crisp anti-aliased alpha!)
    alb_d = dilate_rgb(alb, alpha, iterations=32)
    alb_d[..., 3] = alpha
    save_png_rgba(os.path.join(TEX_DIR, f"{prefix}_alb.png"), alb_d)

    # Dilate normal (fill far background with flat normal 0.5, 0.5, 1.0)
    nrm_d = dilate_rgb(nrm, alpha, iterations=32)
    bg_mask = alpha <= 0.01
    # Keep dilated border around edges, set distant empty area to flat (0.5, 0.5, 1.0)
    nrm_d[..., 3] = 1.0
    # Renormalize dilated normals slightly
    nx = nrm_d[..., 0] * 2.0 - 1.0
    ny = nrm_d[..., 1] * 2.0 - 1.0
    nz = np.maximum(0.05, nrm_d[..., 2] * 2.0 - 1.0)
    inv_l = 1.0 / np.sqrt(nx * nx + ny * ny + nz * nz + 1e-8)
    nrm_d[..., 0] = nx * inv_l * 0.5 + 0.5
    nrm_d[..., 1] = ny * inv_l * 0.5 + 0.5
    nrm_d[..., 2] = nz * inv_l * 0.5 + 0.5
    # Replace pure zero-alpha undilated pixels (if any) with flat normal
    zero_n = (nrm_d[..., 0] < 0.01) & (nrm_d[..., 1] < 0.01) & (nrm_d[..., 2] < 0.05)
    nrm_d[zero_n] = (0.5, 0.5, 1.0, 1.0)
    save_png_rgba(os.path.join(TEX_DIR, f"{prefix}_nrm.png"), nrm_d)

    # Dilate AO
    amb_d = dilate_rgb(amb, alpha, iterations=32)
    amb_d[..., 3] = 1.0
    save_png_rgba(os.path.join(TEX_DIR, f"{prefix}_amb.png"), amb_d)

    # Dilate PBR (R=transmission, G=smoothness)
    pbr_d = dilate_rgb(pbr, alpha, iterations=32)

    # MetallicGloss: R=0, G=0, B=0, A=smoothness
    mtl = np.zeros_like(pbr_d)
    mtl[..., 3] = np.clip(pbr_d[..., 1], 0.08, 0.45)
    save_png_rgba(os.path.join(TEX_DIR, f"{prefix}_mtl.png"), mtl)

    # Transmission: R=transmission, G=transmission, B=transmission, A=1
    trs = np.ones_like(pbr_d)
    t_val = np.clip(pbr_d[..., 0], 0.0, 0.90)
    trs[..., 0] = t_val
    trs[..., 1] = t_val
    trs[..., 2] = t_val
    save_png_rgba(os.path.join(TEX_DIR, f"{prefix}_trs.png"), trs)

    for p in (tmp_alb, tmp_nrm, tmp_amb, tmp_pbr):
        if os.path.exists(p):
            os.remove(p)
    print(f"  Wrote {prefix}_{{alb,nrm,mtl,amb,trs}}.png")


if __name__ == "__main__":
    targets = [
        ("conifer", "spring"),
        ("conifer", "fall"),
        ("deciduous", "spring"),
        ("deciduous", "fall"),
    ]
    # Optional CLI filter: blender -b --python art/bake_foliage_atlas.py -- conifer spring
    if "--" in sys.argv:
        args = sys.argv[sys.argv.index("--") + 1:]
        if len(args) >= 2:
            targets = [(args[0], args[1])]
    for kind, season in targets:
        bake_atlas(kind, season)
    print("\nAll Highlands 2K foliage atlases baked successfully.")
