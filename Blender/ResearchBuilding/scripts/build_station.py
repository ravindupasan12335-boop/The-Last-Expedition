# Abandoned jungle research station - procedural low-poly builder.
# Run inside Blender: exec(open(path).read()); build_all()
import bpy, bmesh, math, random
from mathutils import Vector, Matrix, Euler

C, R, G, GL, V, CI = range(6)
MATS = ['M_Concrete', 'M_RustMetal', 'M_CorrugatedRust', 'M_GlassBroken', 'M_Vines', 'M_ConcreteInterior']
TILE = {C: 4.0, R: 2.0, G: 2.0, CI: 4.0}
SKIPV = {'-x': (-1, 0, 0), '+x': (1, 0, 0), '-y': (0, -1, 0), '+y': (0, 1, 0), '-z': (0, 0, -1), '+z': (0, 0, 1)}


class Builder:
    def __init__(s, lod=0, seed=7):
        s.bm = bmesh.new()
        s.uv = s.bm.loops.layers.uv.new('UVMap')
        s.lod = lod
        s.rng = random.Random(seed)

    def roff(s):
        return (round(s.rng.random(), 3), round(s.rng.random(), 3))

    def face(s, cos, mat, nrm=None, uvs=None, smooth=False, off=(0, 0), rot=False, tile=None):
        cos = [Vector(c) for c in cos]
        if nrm is not None:
            n = Vector((0, 0, 0))
            for i in range(len(cos)):
                a = cos[i]; b = cos[(i + 1) % len(cos)]
                n.x += (a.y - b.y) * (a.z + b.z)
                n.y += (a.z - b.z) * (a.x + b.x)
                n.z += (a.x - b.x) * (a.y + b.y)
            if n.dot(Vector(nrm)) < 0:
                cos = cos[::-1]
                if uvs:
                    uvs = uvs[::-1]
        vs = [s.bm.verts.new(c) for c in cos]
        f = s.bm.faces.new(vs)
        f.material_index = mat
        f.smooth = smooth
        f.normal_update()
        if uvs is None:
            n = f.normal
            ax = max(range(3), key=lambda i: abs(n[i]))
            t = tile or TILE.get(mat, 2.0)
            uvs = []
            for c in cos:
                if ax == 0:
                    u = c.y if n.x > 0 else -c.y; v = c.z
                elif ax == 1:
                    u = -c.x if n.y > 0 else c.x; v = c.z
                else:
                    u = c.x; v = c.y if n.z > 0 else -c.y
                if rot:
                    u, v = v, u
                uvs.append((u / t + off[0], v / t + off[1]))
        for l, uv in zip(f.loops, uvs):
            l[s.uv].uv = uv
        return f

    # parallelepiped from corner o and edge vectors a,b,c
    def para(s, o, a, b, c, mat, skip=(), off=None, rot=False, tile=None):
        o = Vector(o); a = Vector(a); b = Vector(b); c = Vector(c)
        P = lambda i, j, k: o + a * i + b * j + c * k
        ctr = o + (a + b + c) / 2
        quads = [[(0, 0, 0), (1, 0, 0), (1, 1, 0), (0, 1, 0)], [(0, 0, 1), (1, 0, 1), (1, 1, 1), (0, 1, 1)],
                 [(0, 0, 0), (1, 0, 0), (1, 0, 1), (0, 0, 1)], [(0, 1, 0), (1, 1, 0), (1, 1, 1), (0, 1, 1)],
                 [(0, 0, 0), (0, 1, 0), (0, 1, 1), (0, 0, 1)], [(1, 0, 0), (1, 1, 0), (1, 1, 1), (1, 0, 1)]]
        off = off or s.roff()
        skipv = [Vector(SKIPV[k]) if isinstance(k, str) else Vector(k).normalized() for k in skip]
        for q in quads:
            cos = [P(*v) for v in q]
            fc = sum(cos, Vector()) / 4
            n = (fc - ctr).normalized()
            if any(n.dot(sv) > 0.9 for sv in skipv):
                continue
            s.face(cos, mat, nrm=n, off=off, rot=rot, tile=tile)

    def box(s, mn, mx, mat, skip=(), **kw):
        x0, y0, z0 = mn; x1, y1, z1 = mx
        s.para((x0, y0, z0), (x1 - x0, 0, 0), (0, y1 - y0, 0), (0, 0, z1 - z0), mat, skip, **kw)

    def obox(s, ctr, size, eul, mat, skip=(), **kw):
        Rm = Euler(eul).to_matrix()
        a = Rm @ Vector((size[0], 0, 0)); b = Rm @ Vector((0, size[1], 0)); c = Rm @ Vector((0, 0, size[2]))
        o = Vector(ctr) - (a + b + c) / 2
        s.para(o, a, b, c, mat, skip, **kw)

    def frame(s, p0, p1, up=(0, 0, 1)):
        p0 = Vector(p0); p1 = Vector(p1)
        d = (p1 - p0).normalized()
        upv = Vector(up)
        if abs(d.dot(upv)) > 0.99:
            upv = Vector((0, 1, 0)) if abs(d.y) < 0.9 else Vector((1, 0, 0))
        side = d.cross(upv).normalized()
        upv = side.cross(d).normalized()
        return p0, p1, d, side, upv

    def bar(s, p0, p1, w, h, mat, up=(0, 0, 1), caps=True, **kw):
        p0, p1, d, side, upv = s.frame(p0, p1, up)
        o = p0 - side * w / 2 - upv * h / 2
        skip = () if caps else (tuple(d), tuple(-d))
        s.para(o, p1 - p0, side * w, upv * h, mat, skip, **kw)

    def cyl(s, p0, p1, r, mat, seg=8, caps=True, up=(0, 0, 1)):
        p0, p1, d, side, upv = s.frame(p0, p1, up)
        L = (p1 - p0).length
        t = TILE.get(mat, 2.0)
        off = s.roff()
        ring = lambda p, i: p + (side * math.cos(2 * math.pi * i / seg) + upv * math.sin(2 * math.pi * i / seg)) * r
        circ = 2 * math.pi * r
        for i in range(seg):
            a0, a1 = ring(p0, i), ring(p0, i + 1)
            b0, b1 = ring(p1, i), ring(p1, i + 1)
            mid = (a0 + a1 + b0 + b1) / 4
            n = (mid - (p0 + p1) / 2)
            n = n - d * n.dot(d)
            u0 = circ * i / seg / t + off[0]; u1 = circ * (i + 1) / seg / t + off[0]
            v0 = off[1]; v1 = L / t + off[1]
            s.face([a0, a1, b1, b0], mat, nrm=n, uvs=[(u0, v0), (u1, v0), (u1, v1), (u0, v1)], smooth=True)
        if caps:
            s.face([ring(p0, i) for i in range(seg)], mat, nrm=-d, off=off)
            s.face([ring(p1, i) for i in range(seg)], mat, nrm=d, off=off)

    # Wall with rectangular openings. origin = outer face at s=0,z=0. outn = outward normal (horizontal).
    def wall(s, origin, outn, L, T, ZG, openings, ends=True, trim_inner=True, inner_zmin=0.0, mat=C, glass_seed=0):
        origin = Vector(origin); outn = Vector(outn).normalized()
        ud = Vector((0, 0, 1)).cross(outn).normalized()
        up = Vector((0, 0, 1))
        O = lambda sv, z: origin + ud * sv + up * z
        I = lambda sv, z: origin + ud * sv + up * z - outn * T
        S = sorted(set([0.0, L] + ([T, L - T] if trim_inner else []) + [o[0] for o in openings] + [o[1] for o in openings]))
        Z = sorted(set(ZG))
        def in_open(s0, s1, z0, z1):
            for o in openings:
                if o[0] - 1e-4 <= s0 and s1 <= o[1] + 1e-4 and o[2] - 1e-4 <= z0 and z1 <= o[3] + 1e-4:
                    return True
            return False
        off = (0.0, 0.0)
        for i in range(len(S) - 1):
            s0, s1 = S[i], S[i + 1]
            for j in range(len(Z) - 1):
                z0, z1 = Z[j], Z[j + 1]
                if in_open(s0, s1, z0, z1):
                    continue
                s.face([O(s0, z0), O(s1, z0), O(s1, z1), O(s0, z1)], mat, nrm=outn, off=off)
                if trim_inner and (s0 < T - 1e-4 or s1 > L - T + 1e-4):
                    continue
                if z1 <= inner_zmin + 1e-4:
                    continue
                s.face([I(s0, z0), I(s1, z0), I(s1, z1), I(s0, z1)], CI, nrm=-outn, off=off)
        # reveals
        for o in openings:
            a, b, z0, z1 = o[0], o[1], o[2], o[3]
            zs = [z for z in Z if z0 - 1e-4 <= z <= z1 + 1e-4]
            ss = [x for x in S if a - 1e-4 <= x <= b + 1e-4]
            for k in range(len(zs) - 1):
                s.face([O(a, zs[k]), I(a, zs[k]), I(a, zs[k + 1]), O(a, zs[k + 1])], mat, nrm=ud, off=off)
                s.face([O(b, zs[k]), I(b, zs[k]), I(b, zs[k + 1]), O(b, zs[k + 1])], mat, nrm=-ud, off=off)
            for k in range(len(ss) - 1):
                if z0 > inner_zmin + 1e-4 or True:
                    s.face([O(ss[k], z0), O(ss[k + 1], z0), I(ss[k + 1], z0), I(ss[k], z0)], mat, nrm=up, off=off)
                s.face([O(ss[k], z1), O(ss[k + 1], z1), I(ss[k + 1], z1), I(ss[k], z1)], mat, nrm=-up, off=off)
            # glass
            if len(o) > 4 and o[4] == 'win':
                rng = random.Random(hash((round(a, 2), round(z0, 2), glass_seed)) & 0xffff)
                G0 = lambda sv, z: origin + ud * sv + up * z - outn * (T * 0.4)
                vh = rng.choice([(0.0, 0.5), (0.5, 1.0)])
                us = (0.0, 1.0) if rng.random() < 0.5 else (1.0, 0.0)
                s.face([G0(a, z0), G0(b, z0), G0(b, z1), G0(a, z1)], GL, nrm=outn,
                       uvs=[(us[0], vh[0]), (us[1], vh[0]), (us[1], vh[1]), (us[0], vh[1])])
            # sill ledge
            if len(o) > 4 and o[4] == 'win':
                sc = O(a - 0.08, z0 - 0.07)
                s.para(sc, ud * (b - a + 0.16), outn * 0.09, up * 0.07, mat, skip=(tuple(-outn),))
        if ends:
            for j in range(len(Z) - 1):
                z0, z1 = Z[j], Z[j + 1]
                s.face([O(0, z0), I(0, z0), I(0, z1), O(0, z1)], mat, nrm=-ud, off=off)
                s.face([O(L, z0), I(L, z0), I(L, z1), O(L, z1)], mat, nrm=ud, off=off)

    def card(s, top_left, right, h, nrm, u0=0.0):
        tl = Vector(top_left); r = Vector(right)
        w = r.length
        dn = Vector((0, 0, -h))
        vb = max(1.0 - h / 4.0, 0.02)
        uw = w / 2.0
        s.face([tl + dn, tl + r + dn, tl + r, tl], V, nrm=nrm,
               uvs=[(u0, vb), (u0 + uw, vb), (u0 + uw, 1.0), (u0, 1.0)])


def build(lod=0):
    b = Builder(lod)
    X, Y, T, HT = 10.0, 4.5, 0.25, 7.0
    ZG = [0.0, 0.6, 1.0, 2.6, 3.0, 4.4, 6.1, HT]
    detail = lod == 0

    # ---------------- walls ----------------
    win = lambda c, w, z0, z1: (c - w / 2, c + w / 2, z0, z1, 'win')
    front_open = [win(s, 3.0, 1.0, 2.6) for s in (2, 6, 14, 18)] + [(8.4, 11.6, 0.6, 3.0, 'door')] + \
                 [win(s, 3.0, 4.4, 6.1) for s in (2, 6, 10, 14, 18)]
    b.wall((-X, -Y, 0), (0, -1, 0), 2 * X, T, ZG, front_open, inner_zmin=0.6, glass_seed=1)
    back_open = [win(s, 2.4, 1.0, 2.6) for s in (4, 10, 16)] + [win(s, 2.4, 4.4, 6.1) for s in (4, 10, 16)]
    b.wall((X, Y, 0), (0, 1, 0), 2 * X, T, ZG, back_open, inner_zmin=0.6, glass_seed=2)
    side_open = [win(4.25, 2.4, 1.0, 2.6), win(4.25, 2.4, 4.4, 6.1)]
    b.wall((X, -Y + T, 0), (1, 0, 0), 2 * Y - 2 * T, T, ZG, side_open, ends=False, trim_inner=False, inner_zmin=0.6, glass_seed=3)
    b.wall((-X, Y - T, 0), (-1, 0, 0), 2 * Y - 2 * T, T, ZG, side_open, ends=False, trim_inner=False, inner_zmin=0.6, glass_seed=4)

    # interior floors / slab
    ix, iy = X - T, Y - T
    b.face([(-ix, -iy, 0.6), (ix, -iy, 0.6), (ix, iy, 0.6), (-ix, iy, 0.6)], CI, nrm=(0, 0, 1))
    # first-floor slab with a stairwell opening (5 quads per side, no T-junctions)
    HX0, HX1, HY0 = 2.4, 5.65, 2.85
    for zf, nz in ((3.6, 1), (3.45, -1)):
        for (x0, y0, x1, y1) in [(-ix, -iy, HX0, HY0), (-ix, HY0, HX0, iy), (HX1, -iy, ix, HY0),
                                 (HX1, HY0, ix, iy), (HX0, -iy, HX1, HY0)]:
            b.face([(x0, y0, zf), (x1, y0, zf), (x1, y1, zf), (x0, y1, zf)], CI, nrm=(0, 0, nz))
    b.face([(HX0, HY0, 3.45), (HX1, HY0, 3.45), (HX1, HY0, 3.6), (HX0, HY0, 3.6)], CI, nrm=(0, 1, 0))
    b.face([(HX0, HY0, 3.45), (HX0, iy, 3.45), (HX0, iy, 3.6), (HX0, HY0, 3.6)], CI, nrm=(1, 0, 0))
    b.face([(HX1, HY0, 3.45), (HX1, iy, 3.45), (HX1, iy, 3.6), (HX1, HY0, 3.6)], CI, nrm=(-1, 0, 0))

    # interior steel staircase: ground floor (0.6) -> first floor (3.6), along the back wall
    sx0, sx1, sz0, sz1 = 1.25, HX1, 0.6, 3.6
    sy0, sy1 = 2.95, iy - 0.04
    ns_ = 16
    itr = (sx1 - sx0) / ns_; iri = (sz1 - sz0) / ns_; isl = iri / itr
    for sy in (sy0, sy1):
        b.bar((sx0 - 0.05, sy, sz0 - 0.1), (sx1, sy, sz1 - 0.12), 0.05, 0.26, R)
    if lod == 0:
        for i in range(1, ns_):
            z = sz0 + i * iri
            b.box((sx0 + (i - 1) * itr, sy0 + 0.03, z - 0.04), (sx0 + i * itr + 0.03, sy1 - 0.03, z), R)
            b.box((sx0 + (i - 1) * itr, sy0 + 0.03, z - iri), (sx0 + (i - 1) * itr + 0.012, sy1 - 0.03, z - 0.04), R,
                  skip=('-z', '+z'))
    else:
        b.bar((sx0, (sy0 + sy1) / 2, sz0), (sx1, (sy0 + sy1) / 2, sz1), sy1 - sy0, 0.06, R)
    hy = sy0 - 0.02
    b.bar((sx0 + 0.05, hy, sz0 + 0.95), (sx1, hy, sz1 + 0.95), 0.045, 0.045, R)
    for tt in ((0.02, 0.5, 0.98) if lod == 0 else (0.02, 0.98)):
        px_ = sx0 + (sx1 - sx0) * tt
        pz_ = sz0 + (px_ - sx0) * isl
        b.bar((px_, hy, pz_), (px_, hy, pz_ + 0.97), 0.04, 0.04, R, up=(1, 0, 0), caps=False)
    # guard rail around the stairwell opening on the first floor
    gy = HY0 - 0.03; gx = HX0 + 0.03
    for (p0, p1) in [((gx, gy, 3.6), (gx, gy, 4.62)), ((HX1, gy, 3.6), (HX1, gy, 4.62)), ((gx, iy, 3.6), (gx, iy, 4.62)),
                     (((HX0 + HX1) / 2, gy, 3.6), ((HX0 + HX1) / 2, gy, 4.62))]:
        b.bar(p0, p1, 0.05, 0.05, R, up=(1, 0, 0), caps=False)
    b.bar((gx, gy, 4.6), (HX1, gy, 4.6), 0.05, 0.05, R)
    b.bar((gx, gy, 4.6), (gx, iy, 4.6), 0.05, 0.05, R)
    if lod == 0:
        b.bar((gx, gy, 4.1), (HX1, gy, 4.1), 0.035, 0.035, R, caps=False)
        b.bar((gx, gy, 4.1), (gx, iy, 4.1), 0.035, 0.035, R, caps=False)

    # roof slab with overhang (underside split: interior ceiling + exterior soffit ring)
    b.box((-X - 0.6, -Y - 0.6, HT), (X + 0.6, Y + 0.6, HT + 0.4), C, skip=('-z',))
    b.face([(-ix, -iy, HT), (ix, -iy, HT), (ix, iy, HT), (-ix, iy, HT)], CI, nrm=(0, 0, -1))
    ox, oy = X + 0.6, Y + 0.6
    for (a, bb, c, d) in [((-ox, -oy), (ox, -oy), (ix, -iy), (-ix, -iy)), ((ox, -oy), (ox, oy), (ix, iy), (ix, -iy)),
                          ((ox, oy), (-ox, oy), (-ix, iy), (ix, iy)), ((-ox, oy), (-ox, -oy), (-ix, -iy), (-ix, iy))]:
        b.face([(a[0], a[1], HT), (bb[0], bb[1], HT), (c[0], c[1], HT), (d[0], d[1], HT)], C, nrm=(0, 0, -1))
    RT = HT + 0.4
    # roof hut / stairwell box
    b.box((0.5, -4.3, RT), (3.5, -1.3, RT + 2.0), C, skip=('-z',))
    b.box((0.35, -4.45, RT + 2.0), (3.65, -1.15, RT + 2.15), C)
    b.box((1.6, -4.34, RT + 0.02), (2.5, -4.3, RT + 1.85), R, skip=('+y', '-z'))

    # ---------------- steel frame ----------------
    cols = [-10, -6, -2, 2, 6, 10]
    for cx in cols:
        corner = abs(cx) == 10
        b.box((cx - 0.15, -Y - 0.28, 0), (cx + 0.15, -Y, HT), R, skip=('-z', '+z') + (() if corner else ('+y',)))
    for cx in (-10, 10):
        b.box((cx - 0.15, Y, 0), (cx + 0.15, Y + 0.28, HT), R, skip=('-z', '+z'))
    # horizontal beams (front + sides)
    b.box((-X - 0.15, -Y - 0.3, 3.35), (X + 0.15, -Y, 3.6), R, skip=('+y',))
    b.box((-X - 0.15, -Y - 0.3, 6.75), (X + 0.15, -Y, HT), R, skip=('+y', '+z'))
    for sx in (-1, 1):
        x0, x1 = (X, X + 0.28) if sx > 0 else (-X - 0.28, -X)
        b.box((x0, -Y, 3.35), (x1, Y, 3.6), R, skip=(('-x',) if sx > 0 else ('+x',)))
        b.box((x0, -Y, 6.75), (x1, Y, HT), R, skip=(('-x', '+z') if sx > 0 else ('+x', '+z')))

    # ---------------- loading dock + shutter ----------------
    b.box((-2.6, -6.6, 0), (2.6, -Y, 0.6), C, skip=('-z', '+y'))
    b.box((-3.3, -6.0, 0), (-2.6, -Y, 0.3), C, skip=('-z', '+y', '+x'))  # step
    # shutter curtain (half open, bent bottom)
    ys = -Y + T * 0.45
    b.face([(-1.6, ys, 2.65), (1.6, ys, 2.65), (1.6, ys, 3.0), (-1.6, ys, 3.0)], G, nrm=(0, -1, 0), rot=True)
    b.face([(-1.6, ys - 0.04, 2.5), (1.6, ys - 0.18, 2.55), (1.6, ys, 2.65), (-1.6, ys, 2.65)], G, nrm=(0, -1, 0), rot=True)
    b.box((-1.85, -Y - 0.32, 3.0), (1.85, -Y, 3.35), R, skip=('+y',))  # roller housing

    # ---------------- walkway, railings, stairs ----------------
    WY0, WY1, WZ = -5.9, -Y - 0.3, 3.6
    b.box((-6.0, WY0, WZ - 0.08), (X + 0.15, WY1, WZ), R, skip=('+y',))
    b.box((-6.0, WY0 - 0.02, WZ - 0.22), (X + 0.15, WY0 + 0.06, WZ - 0.08), R)
    for cx in (-6, -2, 2, 6, 10):
        b.bar((cx, WY1, 2.55), (cx, WY0 + 0.05, WZ - 0.1), 0.08, 0.08, R, up=(1, 0, 0))
    ry = WY0 + 0.04
    posts = [-6, -4, -2, 0, 2, 4, 6, 8, 10.1]
    for px in posts:
        b.bar((px, ry, WZ), (px, ry, WZ + 1.05), 0.05, 0.05, R, up=(1, 0, 0), caps=False)
    b.bar((-6.0, ry, WZ + 1.02), (10.1, ry, WZ + 1.02), 0.05, 0.05, R, caps=False)
    if detail:
        b.bar((-6.0, ry, WZ + 0.52), (10.1, ry, WZ + 0.52), 0.035, 0.035, R, caps=False)
    b.bar((10.1, ry, WZ + 1.02), (10.1, WY1, WZ + 1.02), 0.05, 0.05, R, caps=False)
    if detail:
        b.bar((10.1, ry, WZ + 0.52), (10.1, WY1, WZ + 0.52), 0.035, 0.035, R, caps=False)

    xs, xe = -11.2, -6.0
    n = 18
    tread = (xe - xs) / n
    rise = WZ / n
    slope = rise / tread
    SY0, SY1 = WY0 + 0.05, -4.87
    for sy in (SY0, SY1):
        b.bar((xs, sy, -0.15), (xe, sy, WZ - 0.12), 0.05, 0.26, R, up=(0, 0, 1))
    if detail:
        for i in range(1, n):
            z = i * rise
            b.box((xs + (i - 1) * tread, SY0 + 0.03, z - 0.04), (xs + i * tread + 0.03, SY1 - 0.03, z), R)
    else:
        # LOD1: a single sloped plate instead of steps
        b.bar((xs, (SY0 + SY1) / 2, 0.0), (xe, (SY0 + SY1) / 2, WZ), SY1 - SY0, 0.06, R, up=(0, 0, 1))
    for sy in (SY0 - 0.02, SY1 + 0.02):
        b.bar((xs + 0.1, sy, 0.95 + 0.1 * slope), (xe, sy, WZ + 1.0), 0.045, 0.045, R)
        for t in ((0.1, 1.0), (0.5, 1.0), (0.9, 1.0)) if detail else ((0.1, 1.0), (0.9, 1.0)):
            px = xs + (xe - xs) * t[0]
            pz = (px - xs) * slope
            b.bar((px, sy, pz), (px, sy, pz + 0.97), 0.04, 0.04, R, up=(1, 0, 0), caps=False)

    # ladder to the roof
    LY = -5.25
    for lx in (1.75, 2.25):
        b.bar((lx, LY, WZ), (lx, LY, RT + 1.0), 0.05, 0.05, R, up=(1, 0, 0))
        b.bar((lx, LY, RT + 1.0), (lx, -4.75, RT), 0.05, 0.05, R, up=(1, 0, 0))
    if detail:
        z = WZ + 0.3
        while z < RT + 0.8:
            b.bar((1.75, LY, z), (2.25, LY, z), 0.03, 0.03, R, caps=False)
            z += 0.3
    else:
        b.face([(1.75, LY, WZ), (2.25, LY, WZ), (2.25, LY, RT + 0.9), (1.75, LY, RT + 0.9)], R, nrm=(0, -1, 0))

    # ---------------- roof ducts ----------------
    for dx in (7.2, 8.4):
        b.box((dx - 0.22, -0.45, RT), (dx + 0.22, 0.0, RT + 1.0), R, skip=('-z',))
        b.box((dx - 0.22, -5.6, RT + 0.55), (dx + 0.22, -0.45, RT + 1.0), R, skip=('+y',))
        b.box((dx - 0.22, -5.6, HT - 0.3), (dx + 0.22, -5.15, RT + 0.55), R, skip=('+z',))

    # ---------------- corrugated panels ----------------
    py = -Y - 0.03
    for (x0, x1, z0, z1) in [(-1.82, 1.82, 6.12, 6.74), (2.18, 5.82, 6.12, 6.74), (6.18, 9.82, 6.12, 6.74),
                             (7.5, 9.82, 4.2, 6.12), (-9.82, -8.3, 0.25, 2.9), (-5.82, -4.2, 3.7, 6.1)]:
        lean = 0.06 if (x1 - x0) < 3 else 0.0
        b.face([(x0, py, z0), (x1, py, z0), (x1, py - lean, z1), (x0, py - lean, z1)], G, nrm=(0, -1, 0))
    b.face([(-X - 0.03, 1.2, 3.75), (-X - 0.03, -1.9, 3.75), (-X - 0.03, -1.9, 6.5), (-X - 0.03, 1.2, 6.5)], G, nrm=(-1, 0, 0))
    b.face([(X + 0.03, -3.6, 0.2), (X + 0.03, -1.0, 0.2), (X + 0.03, -1.0, 2.8), (X + 0.03, -3.6, 2.8)], G, nrm=(1, 0, 0))

    # ---------------- generator ----------------
    b.box((6.35, -5.8, 0), (9.05, -4.6, 0.15), C, skip=('-z',))
    b.box((6.6, -5.55, 0.15), (8.8, -4.75, 1.7), R, skip=('-z',))
    b.box((8.8, -5.4, 0.15), (9.0, -4.9, 1.3), R, skip=('-z', '-x'))
    b.cyl((7.0, -5.15, 1.7), (7.0, -5.15, 2.35), 0.06, R, seg=6)
    b.cyl((8.3, -5.0, 1.7), (8.3, -5.0, 2.95), 0.1, R, seg=8, caps=False)
    b.cyl((8.2, -5.0, 2.95), (9.75, -5.0, 2.95), 0.1, R, seg=8, caps=False)
    b.cyl((9.75, -5.1, 2.95), (9.75, -Y, 2.95), 0.1, R, seg=8, caps=False)

    # ---------------- pipes, conduits, boxes ----------------
    b.cyl((-9.7, -Y - 0.1, HT), (-9.7, -Y - 0.1, 0.1), 0.07, R, seg=8)
    b.cyl((X + 0.1, 3.8, HT), (X + 0.1, 3.8, 0.1), 0.07, R, seg=8)
    if detail:
        for c in (-8, -4, 4, 8):
            for zc in (2.82, 2.93):
                b.cyl((c - 1.84, -Y - 0.07, zc), (c + 1.84, -Y - 0.07, zc), 0.03, R, seg=6, caps=False)
        for (bx, z0, z1) in [(-2.32, 1.3, 1.85), (2.33, 1.2, 1.8)]:
            b.box((bx - 0.14, -Y - 0.16, z0), (bx + 0.14, -Y, z1), R, skip=('+y',))
            b.cyl((bx, -Y - 0.08, z1), (bx, -Y - 0.08, 2.82), 0.025, R, seg=6, caps=False)
        b.box((X, -3.5, 1.0), (X + 0.18, -2.7, 2.0), R, skip=('-x',))
        b.cyl((X + 0.09, -3.1, 2.0), (X + 0.09, -3.1, 3.35), 0.03, R, seg=6, caps=False)
        b.box((-X - 0.16, 1.8, 1.4), (-X, 2.3, 2.1), R, skip=('+x',))

    # ---------------- fluorescent light bars under the roof edge ----------------
    if detail:
        for i, c in enumerate((-8, -4, 0, 4, 8)):
            tilt = (0, 0.35 if i == 1 else (-0.22 if i == 3 else 0.0), 0)
            zc = HT - 0.06 - (0.2 if tilt[1] else 0)
            b.obox((c, -4.92, zc), (1.25, 0.14, 0.07), tilt, C)

    # ---------------- interior props (seen through the shutter) ----------------
    if detail:
        for (bx, by) in ((-6.5, -0.4), (-3.4, -0.4), (7.3, -0.4)):
            b.box((bx - 1.1, by - 0.4, 1.45), (bx + 1.1, by + 0.4, 1.52), R)
            b.box((bx - 1.05, by - 0.35, 0.6), (bx + 1.05, by + 0.35, 1.45), R, skip=('-z', '+z'))

    # ---------------- debris & barrels ----------------
    if detail:
        rng = random.Random(42)
        for (bx, by) in [(-7.4, -6.6), (-6.7, -7.1), (5.6, -6.2), (-12.2, -5.5)]:
            b.cyl((bx, by, 0), (bx, by, 0.88), 0.29, R, seg=10)
        b.cyl((5.2, -7.0, 0.29), (6.1, -7.4, 0.29), 0.29, R, seg=10, up=(0, 0, 1))
        for k in range(12):
            cx = rng.uniform(-9.5, 9.5); cy = rng.uniform(-8.0, -6.8)
            if -2.8 < cx < 2.8 and cy > -7.0:
                cy -= 0.8
            sz = rng.uniform(0.2, 0.6)
            b.obox((cx, cy, sz * 0.25), (sz, sz * rng.uniform(0.6, 1.0), sz * rng.uniform(0.4, 0.8)),
                   (rng.uniform(-0.3, 0.3), rng.uniform(-0.3, 0.3), rng.uniform(0, 3.14)), C, skip=('-z',))

    # ---------------- vine / moss cards ----------------
    if True:
        fy = -Y - 0.32
        b.card((5.3, fy, HT), (1.4, 0, 0), 5.0, (0, -1, 0), u0=0.0)
        b.card((-6.6, fy, HT), (1.2, 0, 0), 3.6, (0, -1, 0), u0=0.31)
        b.card((8.6, fy - 0.02, HT), (1.7, 0, 0), 6.9, (0, -1, 0), u0=0.57)
        b.card((-10.5, fy, HT), (1.5, 0, 0), 5.2, (0, -1, 0), u0=0.12)
        b.card((-X - 0.6, -Y - 0.62, RT), (6.8, 0, 0), 1.6, (0, -1, 0), u0=0.0)
        b.card((3.2, -Y - 0.62, RT), (7.4, 0, 0), 1.3, (0, -1, 0), u0=0.4)
        b.card((X + 0.32, -1.5, HT), (0, 3.6, 0), 5.8, (1, 0, 0), u0=0.2)
        b.card((-X - 0.32, 3.0, HT), (0, -2.4, 0), 4.2, (-1, 0, 0), u0=0.7)
    return b.bm


def build_col():
    b = Builder(1)
    X, Y = 10.0, 4.5
    T = 0.25
    ix, iy = X - T, Y - T
    b.box((-X, -Y, 0), (X, Y, 0.6), C)                       # ground-floor slab
    b.box((-X, -Y, 0.6), (-1.6, -Y + T, 7.0), C)             # front wall, left of shutter
    b.box((1.6, -Y, 0.6), (X, -Y + T, 7.0), C)               # front wall, right of shutter
    b.box((-1.6, -Y, 2.5), (1.6, -Y + T, 7.0), C)            # above the shutter gap
    b.box((-X, Y - T, 0.6), (X, Y, 7.0), C)                  # back wall
    b.box((-X, -iy, 0.6), (-ix, iy, 7.0), C)                 # side walls
    b.box((ix, -iy, 0.6), (X, iy, 7.0), C)
    HX0, HX1, HY0 = 2.4, 5.65, 2.85
    b.box((-ix, -iy, 3.45), (HX0, iy, 3.6), C)               # first-floor slab around the stairwell
    b.box((HX1, -iy, 3.45), (ix, iy, 3.6), C)
    b.box((HX0, -iy, 3.45), (HX1, HY0, 3.6), C)
    b.box((HX0, HY0 - 0.06, 3.6), (HX1, HY0, 4.65), C)        # stairwell guard rails
    b.box((HX0, HY0, 3.6), (HX0 + 0.06, iy, 4.65), C)
    Li = math.hypot(HX1 - 1.25, 3.0); ai = math.atan2(3.0, HX1 - 1.25)
    b.obox(((1.25 + HX1) / 2, (2.95 + iy) / 2, 2.1 - 0.05), (Li, iy - 2.95, 0.12), (0, -ai, 0), C)  # interior stair ramp
    b.box((-X - 0.6, -Y - 0.6, 7.0), (X + 0.6, Y + 0.6, 7.4), C)
    b.box((0.5, -4.3, 7.4), (3.5, -1.3, 9.55), C)
    b.box((-2.6, -6.6, 0), (2.6, -Y, 0.6), C)
    b.box((6.35, -5.8, 0), (9.05, -4.6, 1.7), C)
    b.box((-6.0, -5.92, 3.38), (10.15, -Y, 3.6), C)
    b.box((-6.0, -5.92, 3.6), (10.15, -5.82, 4.7), C)
    L = math.hypot(5.2, 3.6)
    ang = math.atan2(3.6, 5.2)
    b.obox(((-11.2 - 6.0) / 2, -5.38, 1.8 - 0.05), (L, 1.05, 0.12), (0, -ang, 0), C)
    return b.bm


def get_mat(name):
    m = bpy.data.materials.get(name)
    if m is None:
        m = bpy.data.materials.new(name)
        m.use_nodes = True
        col = {'M_Concrete': (0.45, 0.45, 0.42, 1), 'M_RustMetal': (0.3, 0.12, 0.05, 1),
               'M_CorrugatedRust': (0.35, 0.16, 0.07, 1), 'M_GlassBroken': (0.3, 0.35, 0.33, 1),
               'M_Vines': (0.1, 0.25, 0.05, 1), 'M_ConcreteInterior': (0.12, 0.12, 0.11, 1)}[name]
        bsdf = m.node_tree.nodes.get('Principled BSDF')
        if bsdf:
            bsdf.inputs['Base Color'].default_value = col
    return m


def make_obj(name, bm, coll, mats=True):
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=0.0005)
    old = bpy.data.objects.get(name)
    if old:
        me_old = old.data
        bpy.data.objects.remove(old)
        if me_old and me_old.users == 0:
            bpy.data.meshes.remove(me_old)
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    if mats:
        for m in MATS:
            me.materials.append(get_mat(m))
    ob = bpy.data.objects.new(name, me)
    coll.objects.link(ob)
    return ob


def get_coll(name, parent=None):
    c = bpy.data.collections.get(name)
    if c is None:
        c = bpy.data.collections.new(name)
        (parent or bpy.context.scene.collection).children.link(c)
    return c


def tri_count(ob):
    return sum(len(p.vertices) - 2 for p in ob.data.polygons)


def build_all():
    coll = get_coll('ResearchStation')
    lod0 = make_obj('SM_ResearchStation', build(0), coll)
    lod1 = make_obj('SM_ResearchStation_LOD1', build(1), coll)
    col = make_obj('SM_ResearchStation_COL', build_col(), coll, mats=False)
    col.display_type = 'WIRE'
    col.hide_render = True
    lod1.hide_set(True)
    lod1.hide_render = True
    return {'LOD0': tri_count(lod0), 'LOD1': tri_count(lod1), 'COL': tri_count(col)}
