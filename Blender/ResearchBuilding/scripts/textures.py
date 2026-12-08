# Procedural PBR texture recipes + bake to 2048 PNGs (tileable via 4D torus mapping).
import bpy, math, os
import numpy as np

TAU = 2 * math.pi
RES = 2048
TEX_DIR = r"G:\G_Mora\The Last Expedition\Blender\ResearchBuilding\textures"


class NB:
    def __init__(s, mat):
        mat.use_nodes = True
        s.nt = mat.node_tree; s.N = s.nt.nodes; s.L = s.nt.links
        s.N.clear()
        s.out = s.N.new('ShaderNodeOutputMaterial')
        s.emis = s.N.new('ShaderNodeEmission')
        s.L.new(s.emis.outputs[0], s.out.inputs['Surface'])
        tc = s.N.new('ShaderNodeTexCoord')
        sp = s.N.new('ShaderNodeSeparateXYZ')
        s.L.new(tc.outputs['UV'], sp.inputs[0])
        s.u, s.v = sp.outputs[0], sp.outputs[1]
        s._trig = None

    @staticmethod
    def sock(coll, name):
        for x in coll:
            if x.name == name and getattr(x, 'enabled', True):
                return x
        for x in coll:
            if x.name == name:
                return x
        raise KeyError(name)

    def put(s, insock, val):
        if isinstance(val, bpy.types.NodeSocket):
            s.L.new(val, insock)
        else:
            if isinstance(val, (tuple, list)) and len(val) == 3 and len(insock.default_value) == 4:
                val = tuple(val) + (1.0,)
            insock.default_value = val

    def math(s, op, a, b=0.0, c=0.0, clamp=False):
        n = s.N.new('ShaderNodeMath'); n.operation = op; n.use_clamp = clamp
        s.put(n.inputs[0], a); s.put(n.inputs[1], b); s.put(n.inputs[2], c)
        return n.outputs[0]

    def add(s, a, b): return s.math('ADD', a, b)
    def sub(s, a, b): return s.math('SUBTRACT', a, b)
    def mul(s, a, b): return s.math('MULTIPLY', a, b)
    def mx(s, a, b): return s.math('MAXIMUM', a, b)
    def mn(s, a, b): return s.math('MINIMUM', a, b)
    def lt(s, a, b): return s.math('LESS_THAN', a, b)
    def clamp(s, a): return s.math('ADD', a, 0.0, clamp=True)

    def lin(s, *terms, base=0.0, clamp=True):
        # base + sum(k*x)
        acc = base
        for k, x in terms:
            acc = s.math('MULTIPLY_ADD', x, k, acc)
        return s.clamp(acc) if clamp else acc

    def comb(s, x, y, z):
        n = s.N.new('ShaderNodeCombineXYZ')
        s.put(n.inputs[0], x); s.put(n.inputs[1], y); s.put(n.inputs[2], z)
        return n.outputs[0]

    def trig(s):
        if s._trig is None:
            a = s.mul(s.u, TAU); b = s.mul(s.v, TAU)
            s._trig = (s.math('COSINE', a), s.math('SINE', a), s.math('COSINE', b), s.math('SINE', b))
        return s._trig

    def torus(s, kx, ky, ox=0.0):
        ca, sa, cb, sb = s.trig()
        Rx = kx / TAU; Ry = ky / TAU
        vec = s.comb(s.math('MULTIPLY_ADD', ca, Rx, ox), s.math('MULTIPLY_ADD', sa, Rx, ox * 0.73),
                     s.math('MULTIPLY_ADD', cb, Ry, ox * 0.37))
        w = s.math('MULTIPLY_ADD', sb, Ry, ox * 0.61)
        return vec, w

    def noise(s, vw, scale, detail=4.0, rough=0.5, dist=0.0, out='Factor'):
        n = s.N.new('ShaderNodeTexNoise')
        vec, w = vw if isinstance(vw, tuple) else (vw, None)
        n.noise_dimensions = '4D' if w is not None else '3D'
        s.put(s.sock(n.inputs, 'Vector'), vec)
        if w is not None:
            s.put(s.sock(n.inputs, 'W'), w)
        s.sock(n.inputs, 'Scale').default_value = scale
        s.sock(n.inputs, 'Detail').default_value = detail
        s.sock(n.inputs, 'Roughness').default_value = rough
        s.sock(n.inputs, 'Distortion').default_value = dist
        return s.sock(n.outputs, out)

    def voronoi(s, vw, scale, feature='F1', rnd=1.0):
        n = s.N.new('ShaderNodeTexVoronoi')
        vec, w = vw if isinstance(vw, tuple) else (vw, None)
        n.voronoi_dimensions = '4D' if w is not None else '3D'
        n.feature = feature
        s.put(s.sock(n.inputs, 'Vector'), vec)
        if w is not None:
            s.put(s.sock(n.inputs, 'W'), w)
        s.sock(n.inputs, 'Scale').default_value = scale
        s.sock(n.inputs, 'Randomness').default_value = rnd
        return n

    def white(s, vec):
        n = s.N.new('ShaderNodeTexWhiteNoise'); n.noise_dimensions = '3D'
        s.put(s.sock(n.inputs, 'Vector'), vec)
        return n

    def mr(s, x, a, b, c=0.0, d=1.0, smooth=True):
        n = s.N.new('ShaderNodeMapRange'); n.data_type = 'FLOAT'
        n.interpolation_type = 'SMOOTHSTEP' if smooth else 'LINEAR'; n.clamp = True
        s.put(s.sock(n.inputs, 'Value'), x)
        s.sock(n.inputs, 'From Min').default_value = a
        s.sock(n.inputs, 'From Max').default_value = b
        s.sock(n.inputs, 'To Min').default_value = c
        s.sock(n.inputs, 'To Max').default_value = d
        return s.sock(n.outputs, 'Result')

    def mixc(s, f, a, b, blend='MIX'):
        n = s.N.new('ShaderNodeMix'); n.data_type = 'RGBA'; n.blend_type = blend; n.clamp_result = True
        ins = [x for x in n.inputs if getattr(x, 'enabled', True)]
        fac = [x for x in ins if x.name == 'Factor'][0]
        A = [x for x in ins if x.name == 'A'][0]; B = [x for x in ins if x.name == 'B'][0]
        s.put(fac, f); s.put(A, a); s.put(B, b)
        return [x for x in n.outputs if x.name == 'Result' and getattr(x, 'enabled', True)][0]

    def lerp(s, f, a, b):
        # a + (b-a)*f
        if isinstance(a, bpy.types.NodeSocket) or isinstance(b, bpy.types.NodeSocket):
            return s.math('MULTIPLY_ADD', s.sub(b, a), f, a)
        return s.math('MULTIPLY_ADD', f, b - a, a)

    def ramp(s, f, stops):
        n = s.N.new('ShaderNodeValToRGB')
        el = n.color_ramp.elements
        while len(el) < len(stops):
            el.new(0.5)
        for e, (p, c) in zip(el, stops):
            e.position = p; e.color = tuple(c) + (1.0,)
        s.put(n.inputs[0], f)
        return n.outputs[0]


# ---------------------------------------------------------------- recipes
def concrete(s, interior=False):
    t = lambda ox, ky=1.0: s.torus(1, ky, ox)
    large = s.mr(s.noise(t(0.0), 2.5, 3, 0.5), 0.3, 0.7)
    med = s.mr(s.noise(t(5.3), 14, 6, 0.6), 0.3, 0.7)
    fine = s.noise(t(8.1), 350, 2, 0.5)
    sand = s.noise(t(9.7), 900, 1, 0.5)
    # air pores / pitting
    pv = s.voronoi(t(12.9), 120, 'F1', 1.0)
    pc = s.N.new('ShaderNodeSeparateColor'); s.L.new(s.sock(pv.outputs, 'Color'), pc.inputs[0])
    pore = s.mul(s.mr(s.sock(pv.outputs, 'Distance'), 0.05, 0.13, 1, 0), s.math('GREATER_THAN', pc.outputs[0], 0.7))
    # formwork panels 2 m x 1 m: seams + per-panel tone
    fu = s.math('FRACT', s.mul(s.u, 2.0)); fv = s.math('FRACT', s.mul(s.v, 4.0))
    du = s.mn(fu, s.sub(1.0, fu)); dv = s.mn(fv, s.sub(1.0, fv))
    seam = s.mx(s.mr(du, 0.0, 0.0035, 1, 0), s.mr(dv, 0.0, 0.007, 1, 0))
    pid = s.white(s.comb(s.math('FLOOR', s.mul(s.u, 2.0)), s.math('FLOOR', s.mul(s.v, 4.0)), 3.0))
    ptone = s.sock(pid.outputs, 'Value')
    # tie holes on a 1 m grid with rust drips below some of them
    hid = s.white(s.comb(s.math('FLOOR', s.mul(s.u, 4.0)), s.math('FLOOR', s.mul(s.v, 4.0)), 7.0))
    hu = s.sub(s.math('FRACT', s.mul(s.u, 4.0)), 0.5)
    hv = s.sub(s.math('FRACT', s.mul(s.v, 4.0)), 0.5)
    hd = s.math('SQRT', s.add(s.math('POWER', hu, 2.0), s.math('POWER', hv, 2.0)))
    hole = s.mr(hd, 0.011, 0.017, 1, 0)
    halo = s.mr(hd, 0.017, 0.05, 1, 0)
    wob = s.lin((0.02, s.noise(t(14.2, 0.2), 30, 2, 0.5)), base=-0.01, clamp=False)
    drip = s.mul(s.mul(s.mr(s.math('ABSOLUTE', s.add(hu, wob)), 0.003, 0.016, 1, 0),
                       s.mul(s.mr(hv, -0.42, -0.02), s.lt(hv, 0.0))),
                 s.math('GREATER_THAN', s.sock(hid.outputs, 'Value'), 0.45))
    # water streaks / damp
    sm = s.mr(s.noise(t(29.3, 0.0), 5, 2, 0.5), 0.35, 0.65)
    thin = s.mul(s.mr(s.noise(t(19.7, 0.04), 70, 3, 0.5), 0.52, 0.7), sm)
    broad = s.mr(s.noise(t(17.1, 0.12), 10, 4, 0.55), 0.45, 0.75)
    damp = s.lin((0.75, broad), (0.8, thin), base=0.0)
    if interior:
        # no rain inside: isotropic damp/mould patches, no rust drips (also reads right on floors/ceilings)
        damp = s.mul(s.mr(s.noise(t(17.1), 4, 8, 0.66), 0.4, 0.72), s.lin((0.5, sand), base=0.6))
        broad = damp
        drip = 0.0
    vec, w = t(47.0)
    dcol = s.noise((vec, w), 4, 3, 0.5, out='Color')
    vn = s.N.new('ShaderNodeVectorMath'); vn.operation = 'MULTIPLY_ADD'
    s.L.new(dcol, vn.inputs[0]); vn.inputs[1].default_value = (0.08, 0.08, 0.08); vn.inputs[2].default_value = (-0.04, -0.04, -0.04)
    va = s.N.new('ShaderNodeVectorMath'); va.operation = 'ADD'
    s.L.new(vn.outputs[0], va.inputs[0]); s.L.new(vec, va.inputs[1])
    vor = s.voronoi((va.outputs[0], w), 4, 'DISTANCE_TO_EDGE')
    crack = s.mul(s.mr(s.sock(vor.outputs, 'Distance'), 0.0, 0.0035, 1, 0),
                  s.mr(s.noise(t(59.0), 3, 3, 0.5), 0.55, 0.62))
    # colour
    base = (0.215, 0.21, 0.195) if interior else (0.175, 0.17, 0.155)
    tone = s.lin((0.12, large), (0.10, med), (0.16, fine), (0.08, sand), (0.07, ptone), base=0.72, clamp=False)
    col = s.mixc(1.0, base, tone, 'MULTIPLY')
    col = s.mixc(s.mul(pore, 0.75), col, (0.04, 0.04, 0.038))
    col = s.mixc(s.mul(seam, 0.55), col, (0.07, 0.07, 0.065))
    col = s.mixc(s.mul(halo, 0.35), col, (0.12, 0.09, 0.06))
    col = s.mixc(s.mul(drip, 0.75), col, (0.19, 0.085, 0.035))
    col = s.mixc(hole, col, (0.025, 0.025, 0.025))
    grime = s.mr(s.noise(t(11.7), 3, 6, 0.62), 0.42, 0.72)
    col = s.mixc(s.mul(grime, 0.75 if interior else 0.55), col, (0.06, 0.055, 0.045))
    col = s.mixc(s.mul(damp, 0.8 if interior else 0.85), col, (0.04, 0.045, 0.034))
    col = s.mixc(s.mul(crack, 0.85), col, (0.03, 0.03, 0.028))
    moss = 0.0
    if not interior:
        rs = s.mul(s.mr(s.noise(t(23.9, 0.06), 30, 3, 0.5), 0.66, 0.8),
                   s.mr(s.noise(t(31.1, 0.0), 3, 2, 0.5), 0.56, 0.66))
        col = s.mixc(s.mul(rs, 0.55), col, (0.21, 0.1, 0.045))
        mn = s.noise(t(41.3), 5, 10, 0.7)
        moss = s.mul(s.mr(s.lin((1.0, mn), (0.12, sand), base=-0.06, clamp=False), 0.56, 0.64),
                     s.lin((0.7, broad), base=0.3))
        mosscol = s.mixc(s.mr(fine, 0.3, 0.7), (0.03, 0.045, 0.015), (0.075, 0.1, 0.03))
        col = s.mixc(s.mul(moss, 0.9), col, mosscol)
    else:
        eff = s.mul(s.mr(s.noise(t(61.0), 6, 6, 0.6), 0.62, 0.75), s.lin((0.6, sand), base=0.4))
        col = s.mixc(s.mul(eff, 0.35), col, (0.5, 0.49, 0.46))
    terms = [(0.12, fine), (0.06, sand), (0.04, med), (-0.5, pore), (-0.35, seam), (-0.6, hole), (-0.4, crack)]
    if not interior:
        terms.append((0.15, moss))
    height = s.lin(*terms, base=0.5)
    rterms = [(0.1, fine), (0.05, sand), (-0.18, damp)]
    if not interior:
        rterms.append((0.08, moss))
    rough = s.lin(*rterms, base=0.82)
    return dict(color=col, rough=rough, metal=0.0, height=height, depth=0.004, tile=4.0)


def rust_layers(s, o):
    t = lambda ox, ky=1.0: s.torus(1, ky, ox)
    n1 = s.noise(t(o + 0.0), 10, 10, 0.65)
    grain = s.noise(t(o + 3.1), 450, 2, 0.6)
    cv = s.voronoi(t(o + 4.4), 160, 'F1', 1.0)
    bump = s.mr(s.sock(cv.outputs, 'Distance'), 0.0, 0.6, 1, 0)
    rc = s.ramp(n1, [(0.25, (0.03, 0.016, 0.011)), (0.45, (0.085, 0.038, 0.017)),
                     (0.62, (0.16, 0.066, 0.026)), (0.8, (0.26, 0.11, 0.038))])
    tone = s.lin((0.4, grain), (0.15, bump), base=0.62, clamp=False)
    rustcol = s.mixc(1.0, rc, tone, 'MULTIPLY')
    drips = s.mul(s.mr(s.noise(t(o + 19.1, 0.1), 30, 3, 0.5), 0.6, 0.8),
                  s.mr(s.noise(t(o + 21.7, 0.0), 5, 2, 0.5), 0.5, 0.6))
    return n1, grain, rustcol, drips, bump


def rust_metal(s):
    t = lambda ox, ky=1.0: s.torus(1, ky, ox)
    n1, grain, rustcol, drips, bump = rust_layers(s, 0.0)
    pv = s.noise(t(7.7), 6, 12, 0.72, dist=0.3)
    paint = s.mr(pv, 0.56, 0.566, smooth=False)
    bloom = s.clamp(s.sub(s.mr(pv, 0.49, 0.56), paint))
    pn = s.noise(t(9.9), 40, 4, 0.6)
    paintcol = s.mixc(s.mr(pn, 0.3, 0.7), (0.055, 0.065, 0.055), (0.11, 0.12, 0.1))
    steel = s.mul(s.mr(s.noise(t(13.3), 18, 6, 0.65), 0.7, 0.73, smooth=False), s.sub(1.0, paint))
    col = s.mixc(paint, rustcol, paintcol)
    col = s.mixc(s.mul(bloom, 0.55), col, (0.2, 0.085, 0.028))
    col = s.mixc(steel, col, s.mixc(grain, (0.12, 0.115, 0.11), (0.22, 0.21, 0.2)))
    col = s.mixc(s.mul(drips, 0.55), col, (0.035, 0.022, 0.014))
    rough = s.lerp(paint, s.lin((0.08, grain), base=0.86), s.lin((0.1, pn), base=0.55))
    rough = s.lerp(steel, rough, 0.4)
    metal = s.mul(steel, 0.9)
    height = s.lin((0.2, grain), (0.15, bump), (0.25, paint), (0.05, n1), (-0.05, drips), base=0.3)
    return dict(color=col, rough=rough, metal=metal, height=height, depth=0.003, tile=2.0)


def corrugated(s):
    t = lambda ox, ky=1.0: s.torus(1, ky, ox)
    n1, grain, rustcol, drips, bump = rust_layers(s, 100.0)
    prof = s.lin((0.5, s.math('SINE', s.mul(s.u, TAU * 14))), base=0.5)
    dents = s.noise(t(102.2), 3, 2, 0.5)
    gv = s.noise(t(105.5), 4, 10, 0.72, dist=0.2)
    galv = s.mr(gv, 0.58, 0.585, smooth=False)
    bloom = s.clamp(s.sub(s.mr(gv, 0.52, 0.58), galv))
    streak = s.mul(s.mr(s.noise(t(107.3, 0.08), 45, 3, 0.5), 0.55, 0.75),
                   s.mr(s.noise(t(109.9, 0.0), 6, 2, 0.5), 0.4, 0.6))
    col = s.mixc(galv, rustcol, s.mixc(grain, (0.17, 0.17, 0.16), (0.27, 0.27, 0.25)))
    col = s.mixc(s.mul(bloom, 0.5), col, (0.22, 0.09, 0.03))
    col = s.mixc(s.mul(streak, 0.6), col, (0.24, 0.1, 0.035))
    col = s.mixc(s.mul(drips, 0.5), col, (0.035, 0.022, 0.014))
    col = s.mixc(1.0, col, s.lin((0.4, prof), base=0.6, clamp=False), 'MULTIPLY')
    rough = s.lerp(galv, s.lin((0.08, grain), base=0.86), 0.45)
    metal = s.mul(galv, 0.75)
    height = s.lin((0.8, prof), (0.06, grain), (0.04, bump), (0.12, dents), base=0.0)
    return dict(color=col, rough=rough, metal=metal, height=height, depth=0.02, tile=2.0)


def glass(s):
    u4 = s.mul(s.u, 4.0); v4 = s.mul(s.v, 4.0)
    fu = s.math('FRACT', u4); fv = s.math('FRACT', v4)
    iu = s.math('FLOOR', u4); iv = s.math('FLOOR', v4)
    wn = s.white(s.comb(iu, iv, 0.0))
    rnd = s.sock(wn.outputs, 'Value')
    rcol = s.sock(wn.outputs, 'Color')
    sep = s.N.new('ShaderNodeSeparateColor'); s.L.new(rcol, sep.inputs[0])
    rr, rg, rb = sep.outputs[0], sep.outputs[1], sep.outputs[2]
    dx = s.mn(fu, s.sub(1.0, fu)); dy = s.mn(fv, s.sub(1.0, fv))
    bw = 0.045
    outer_u = s.mn(s.u, s.sub(1.0, s.u))
    hv = s.math('FRACT', s.mul(s.v, 2.0))
    outer_v = s.mn(hv, s.sub(1.0, hv))
    frame = s.mx(s.mx(s.lt(dx, bw), s.lt(dy, bw)), s.mx(s.lt(outer_u, 0.022), s.lt(outer_v, 0.04)))
    uvv = s.comb(s.u, s.v, 0.0)
    j = s.noise(uvv, 30, 2, 0.5)
    j2 = s.noise(uvv, 90, 2, 0.5)
    lx = s.sub(fu, 0.5); ly = s.sub(fv, 0.5)
    e = s.sub(0.5, s.mx(s.math('ABSOLUTE', lx), s.math('ABSOLUTE', ly)))
    # rim present where e + jitter < ~0.06
    rim = s.lt(s.lin((1.0, e), (0.3, j), (0.08, j2), base=-0.19, clamp=False), 0.1)
    cx = s.lin((0.3, rg), base=-0.15, clamp=False); cy = s.lin((0.3, rb), base=-0.15, clamp=False)
    r = s.math('SQRT', s.add(s.math('POWER', s.sub(lx, cx), 2.0), s.math('POWER', s.sub(ly, cy), 2.0)))
    r = s.lin((1.0, r), (0.35, j), (0.08, j2), base=-0.21, clamp=False)
    holed_present = s.math('GREATER_THAN', r, s.lin((0.12, rr), base=0.2, clamp=False))
    gone = s.lt(rnd, 0.22)
    holed = s.mul(s.sub(1.0, gone), s.lt(rnd, 0.62))
    intact = s.sub(1.0, s.mx(gone, holed))
    present = s.lin((1.0, s.mul(gone, rim)), (1.0, s.mul(holed, holed_present)), (1.0, intact), base=0.0)
    crk = s.mul(s.mr(s.sock(s.voronoi(s.comb(s.mul(s.u, 1.0), s.v, s.mul(rr, 7.0)), 9, 'DISTANCE_TO_EDGE').outputs, 'Distance'), 0.0, 0.01, 1, 0),
                s.mr(s.noise(uvv, 4, 2, 0.5, dist=0.0), 0.5, 0.6))
    dirt = s.noise(uvv, 6, 6, 0.6)
    gcol = s.mixc(s.mr(dirt, 0.4, 0.7), (0.16, 0.2, 0.18), (0.30, 0.27, 0.19))
    gcol = s.mixc(s.mul(crk, 0.8), gcol, (0.6, 0.62, 0.6))
    fn = s.noise(uvv, 40, 4, 0.6)
    fcol = s.ramp(fn, [(0.35, (0.07, 0.04, 0.025)), (0.65, (0.28, 0.12, 0.045))])
    col = s.mixc(frame, gcol, fcol)
    galpha = s.lin((0.4, s.mr(dirt, 0.4, 0.7)), (0.3, crk), base=0.42)
    alpha = s.mx(frame, s.mul(present, galpha))
    rough = s.lerp(frame, s.lin((0.45, s.mr(dirt, 0.4, 0.7)), base=0.12), s.lin((0.1, fn), base=0.72))
    metal = s.mul(frame, 0.3)
    height = s.lin((1.0, frame), (0.25, present), base=0.0)
    return dict(color=col, rough=rough, metal=metal, height=height, alpha=alpha, depth=0.004, tile=3.0)


def vines(s):
    Ru = 2.0 / TAU
    a = s.mul(s.u, TAU)
    ca, sa = s.math('COSINE', a), s.math('SINE', a)
    z = s.mul(s.v, 4.0)
    P = s.comb(s.mul(ca, Ru), s.mul(sa, Ru), z)
    P2 = s.comb(s.mul(ca, Ru), s.mul(sa, Ru), s.mul(z, 0.1))
    P0 = s.comb(s.math('MULTIPLY_ADD', ca, Ru, 7.3), s.math('MULTIPLY_ADD', sa, Ru, 1.1), 0.0)
    strands = s.mr(s.noise(P2, 3.0, 3, 0.5), 0.40, 0.50)
    ln = s.mr(s.noise(P0, 2.5, 2, 0.5), 0.3, 0.7, smooth=False)
    L = s.lin((3.4, ln), base=0.5, clamp=False)
    depth = s.sub(4.0, z)
    hang = s.mr(s.sub(depth, L), -0.4, 0.0, 1.0, 0.0)
    top = s.mr(s.v, 0.84, 0.96)
    cov = s.mx(s.mul(strands, hang), top)
    vor = s.voronoi(P, 6.5, 'F1', 1.0)
    dist = s.sock(vor.outputs, 'Distance')
    sepc = s.N.new('ShaderNodeSeparateColor'); s.L.new(s.sock(vor.outputs, 'Color'), sepc.inputs[0])
    vr = sepc.outputs[0]; vg = sepc.outputs[1]
    vor2 = s.voronoi(s.comb(s.mul(ca, Ru), s.mul(sa, Ru), s.add(z, 3.7)), 5.0, 'F1', 1.0)
    dist2 = s.sock(vor2.outputs, 'Distance')
    leaf1 = s.mr(dist, 0.40, 0.48, 1, 0)
    leaf2 = s.mr(dist2, 0.36, 0.44, 1, 0)
    mask = s.mr(s.lin((1.0, cov), (0.5, vr), base=-0.12, clamp=False), 0.5, 0.53)
    mask2 = s.mr(s.lin((1.0, cov), (0.5, vg), base=-0.2, clamp=False), 0.5, 0.53)
    l1 = s.mul(leaf1, mask); l2 = s.mul(leaf2, mask2)
    alpha = s.mx(l1, l2)
    greens = s.ramp(vr, [(0.0, (0.03, 0.07, 0.015)), (0.45, (0.07, 0.15, 0.025)), (0.85, (0.14, 0.23, 0.05)), (1.0, (0.24, 0.21, 0.07))])
    greens2 = s.ramp(vg, [(0.0, (0.02, 0.05, 0.012)), (0.6, (0.06, 0.12, 0.02)), (1.0, (0.12, 0.19, 0.04))])
    col = s.mixc(s.lt(l1, 0.5), greens, greens2)
    shade = s.lin((-0.6, s.mx(s.mul(dist, s.math('GREATER_THAN', l1, 0.5)), 0.0)), base=1.1, clamp=False)
    col = s.mixc(1.0, col, shade, 'MULTIPLY')
    height = s.lin((1.0, s.mul(s.sub(1.0, dist), l1)), (0.6, s.mul(s.sub(1.0, dist2), l2)), base=0.0)
    rough = s.lin((0.2, vr), base=0.55)
    return dict(color=col, rough=rough, metal=0.0, height=height, alpha=alpha, depth=0.01, tile=2.0)


SETS = [('Concrete', 'M_Concrete', concrete), ('ConcreteInterior', 'M_ConcreteInterior', lambda s: concrete(s, True)), ('RustMetal', 'M_RustMetal', rust_metal),
        ('CorrugatedRust', 'M_CorrugatedRust', corrugated), ('GlassBroken', 'M_GlassBroken', glass),
        ('Vines', 'M_Vines', vines)]


# ---------------------------------------------------------------- baking
def bake_plane():
    ob = bpy.data.objects.get('__BakePlane')
    if ob is None:
        me = bpy.data.meshes.new('__BakePlane')
        me.from_pydata([(0, 0, 0), (1, 0, 0), (1, 1, 0), (0, 1, 0)], [], [(0, 1, 2, 3)])
        uv = me.uv_layers.new(name='UVMap')
        for i, l in enumerate(me.loops):
            uv.data[i].uv = [(0, 0), (1, 0), (1, 1), (0, 1)][l.vertex_index]
        ob = bpy.data.objects.new('__BakePlane', me)
        bpy.context.scene.collection.objects.link(ob)
    return ob


def img_new(name, float_buf, noncolor, alpha=True):
    im = bpy.data.images.get(name)
    if im:
        bpy.data.images.remove(im)
    im = bpy.data.images.new(name, RES, RES, alpha=alpha, float_buffer=float_buf)
    im.colorspace_settings.name = 'Non-Color' if noncolor else 'sRGB'
    return im


def px(im):
    a = np.empty(RES * RES * 4, np.float32)
    im.pixels.foreach_get(a)
    return a.reshape(RES, RES, 4)


def save(name, arr, noncolor):
    im = img_new(name, False, noncolor)
    im.pixels.foreach_set(np.ascontiguousarray(arr, dtype=np.float32).ravel())
    path = os.path.join(TEX_DIR, name + '.png')
    im.filepath_raw = path
    im.file_format = 'PNG'
    im.save()
    bpy.data.images.remove(im)
    return path


def bake_set(key, matname, recipe):
    sc = bpy.context.scene
    sc.render.engine = 'CYCLES'
    sc.cycles.device = 'GPU'
    sc.cycles.samples = 1
    sc.render.bake.margin = 0
    sc.render.bake.use_clear = True
    tmp = bpy.data.materials.get('__bake_' + key) or bpy.data.materials.new('__bake_' + key)
    s = NB(tmp)
    d = recipe(s)
    plane = bake_plane()
    plane.data.materials.clear(); plane.data.materials.append(tmp)
    for o in bpy.context.view_layer.objects:
        o.select_set(False)
    plane.hide_set(False)
    plane.select_set(True)
    bpy.context.view_layer.objects.active = plane
    tn = s.N.new('ShaderNodeTexImage')
    s.N.active = tn
    def bake(sock, im):
        for l in list(s.emis.inputs['Color'].links):
            s.L.remove(l)
        s.put(s.emis.inputs['Color'], sock)
        tn.image = im
        bpy.ops.object.bake(type='EMIT')
    col_im = img_new('__c_' + key, False, False)
    bake(d['color'], col_im)
    dat_im = img_new('__d_' + key, True, True)
    bake(s.comb(d['rough'], d['metal'], d['height']), dat_im)
    C = px(col_im).copy()
    D = px(dat_im)
    rough, metal, h = D[..., 0].copy(), D[..., 1].copy(), D[..., 2].copy()
    if 'alpha' in d:
        al_im = img_new('__a_' + key, True, True)
        bake(s.comb(d['alpha'], 0.0, 0.0), al_im)
        C[..., 3] = np.clip(px(al_im)[..., 0], 0, 1)
        bpy.data.images.remove(al_im)
    else:
        C[..., 3] = 1.0
    bpy.data.images.remove(col_im); bpy.data.images.remove(dat_im)
    # normal from height (wrap-around => tileable)
    pxs = d['tile'] / RES
    k = d['depth'] / pxs
    dx = (np.roll(h, -1, axis=1) - np.roll(h, 1, axis=1)) * 0.5 * k
    dy = (np.roll(h, -1, axis=0) - np.roll(h, 1, axis=0)) * 0.5 * k
    nz = np.ones_like(h)
    ln = np.sqrt(dx * dx + dy * dy + nz)
    N = np.stack([-dx / ln * 0.5 + 0.5, -dy / ln * 0.5 + 0.5, nz / ln * 0.5 + 0.5, np.ones_like(h)], -1)
    g = lambda m: np.stack([m, m, m, np.ones_like(m)], -1)
    rough = np.clip(rough, 0, 1); metal = np.clip(metal, 0, 1)
    paths = {}
    paths['BaseColor'] = save('T_%s_BaseColor' % key, C, False)
    paths['Normal'] = save('T_%s_Normal' % key, N, True)
    paths['Roughness'] = save('T_%s_Roughness' % key, g(rough), True)
    if metal.max() > 0.001:
        paths['Metallic'] = save('T_%s_Metallic' % key, g(metal), True)
    ms = np.stack([metal, metal, metal, 1.0 - rough], -1)
    paths['MetallicSmoothness'] = save('T_%s_MetallicSmoothness' % key, ms, True)
    bpy.data.materials.remove(tmp)
    return paths


def bake_all(keys=None):
    os.makedirs(TEX_DIR, exist_ok=True)
    out = {}
    for key, mat, rec in SETS:
        if keys and key not in keys:
            continue
        out[key] = bake_set(key, mat, rec)
    pl = bpy.data.objects.get('__BakePlane')
    if pl:
        me = pl.data; bpy.data.objects.remove(pl); bpy.data.meshes.remove(me)
    return out


# ---------------------------------------------------------------- final game materials
def load(path, noncolor):
    name = os.path.basename(path)
    im = bpy.data.images.get(name)
    if im:
        im.filepath = path; im.reload()
    else:
        im = bpy.data.images.load(path)
    im.colorspace_settings.name = 'Non-Color' if noncolor else 'sRGB'
    return im


def build_material(key, matname):
    m = bpy.data.materials.get(matname) or bpy.data.materials.new(matname)
    m.use_nodes = True
    nt = m.node_tree; N = nt.nodes; L = nt.links
    N.clear()
    out = N.new('ShaderNodeOutputMaterial'); out.location = (500, 0)
    bs = N.new('ShaderNodeBsdfPrincipled'); bs.location = (200, 0)
    L.new(bs.outputs[0], out.inputs['Surface'])
    def tex(suffix, noncolor, y):
        p = os.path.join(TEX_DIR, 'T_%s_%s.png' % (key, suffix))
        if not os.path.exists(p):
            return None
        t = N.new('ShaderNodeTexImage'); t.image = load(p, noncolor); t.location = (-400, y)
        return t
    bc = tex('BaseColor', False, 300)
    L.new(bc.outputs['Color'], bs.inputs['Base Color'])
    alpha = key in ('GlassBroken', 'Vines')
    if alpha:
        L.new(bc.outputs['Alpha'], bs.inputs['Alpha'])
    rg = tex('Roughness', True, 0)
    L.new(rg.outputs['Color'], bs.inputs['Roughness'])
    mt = tex('Metallic', True, -300)
    if mt:
        L.new(mt.outputs['Color'], bs.inputs['Metallic'])
    else:
        bs.inputs['Metallic'].default_value = 0.0
    nm = tex('Normal', True, -600)
    nmap = N.new('ShaderNodeNormalMap'); nmap.location = (-100, -500)
    L.new(nm.outputs['Color'], nmap.inputs['Color'])
    L.new(nmap.outputs['Normal'], bs.inputs['Normal'])
    if alpha:
        try:
            m.surface_render_method = 'DITHERED'
        except Exception:
            pass
        m.use_backface_culling = False
    else:
        m.use_backface_culling = True
    return m


def build_materials():
    for key, mat, rec in SETS:
        build_material(key, mat)
