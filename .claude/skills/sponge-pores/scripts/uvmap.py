"""Rasterise a mesh's UV islands: island id per texel, world size per texel, and per-island stats.

Usage: python uvmap.py <mesh.txt> <BaseColor.png> <out.npz> [--split R,G,B,TOL ...]

mesh.txt is the dump written by the C# snippet in SKILL.md (vertex count, triangle count, then x y z u v nx ny nz per
vertex, then triangles). --split gives texels within TOL (max channel difference) of colour R,G,B a new island id per
source island, for one UV island that holds two colour zones (flower: pink petals + yellow centre on one front face),
so regen_pores.py treats them as separate zones and never stamps a pore across the colour edge.
"""
import argparse
import numpy as np
from PIL import Image, ImageDraw


def load_mesh(path):
    with open(path) as f:
        nv, nt = map(int, f.readline().split())
        V = np.array([list(map(float, f.readline().split())) for _ in range(nv)])
        T = np.array([list(map(int, f.readline().split())) for _ in range(nt)])
    return V[:, :3], V[:, 3:5], V[:, 5:8], T


def islands(T, nv):
    parent = list(range(nv))

    def find(a):
        while parent[a] != a:
            parent[a] = parent[parent[a]]
            a = parent[a]
        return a
    for a, b, c in T:
        for x, y in ((a, b), (b, c)):
            rx, ry = find(x), find(y)
            if rx != ry:
                parent[rx] = ry
    roots = np.array([find(t[0]) for t in T])
    _, tri_island = np.unique(roots, return_inverse=True)
    return tri_island


def rasterise(P, UV, T, size):
    """island map (-1 = none) and texel world size (world units per pixel) map."""
    tri_island = islands(T, len(P))
    isl = Image.new('I', (size, size), -1 + 0)
    isl = np.full((size, size), -1, np.int32)
    scale = np.zeros((size, size), np.float32)
    n_isl = tri_island.max() + 1
    for k in range(n_isl):
        img = Image.new('L', (size, size), 0)
        simg = Image.new('F', (size, size), 0.0)
        d = ImageDraw.Draw(img)
        ds = ImageDraw.Draw(simg)
        for ti in np.where(tri_island == k)[0]:
            a, b, c = T[ti]
            pts = [(UV[i, 0] * size, (1 - UV[i, 1]) * size) for i in (a, b, c)]
            wa = 0.5 * np.linalg.norm(np.cross(P[b] - P[a], P[c] - P[a]))
            (x0, y0), (x1, y1), (x2, y2) = pts
            ua = 0.5 * abs((x1 - x0) * (y2 - y0) - (x2 - x0) * (y1 - y0))
            s = np.sqrt(wa / ua) if ua > 1e-6 else 0
            d.polygon(pts, fill=255)
            ds.polygon(pts, fill=float(s))
        m = np.array(img) > 0
        isl[m] = k
        sv = np.array(simg)
        scale[m] = sv[m]
    return isl, scale, tri_island


def split_by_colour(isl, base, splits):
    """Give texels near each split colour a new island id inside every island they occur in."""
    b = base.astype(np.int32)
    next_id = isl.max() + 1
    for spec in splits:
        r, g, bl, tol = (int(v) for v in spec.split(','))
        near = np.abs(b - np.array([r, g, bl])).max(2) <= tol
        for k in np.unique(isl[near & (isl >= 0)]):
            m = (isl == k) & near
            if m.sum() < 50 or m.sum() == (isl == k).sum():
                continue
            isl[m] = next_id
            print('split island', k, 'colour', (r, g, bl), 'px', m.sum(), '->', next_id)
            next_id += 1
    return isl


if __name__ == '__main__':
    ap = argparse.ArgumentParser()
    ap.add_argument('mesh')
    ap.add_argument('base')
    ap.add_argument('out')
    ap.add_argument('--split', action='append', default=[], help='R,G,B,TOL: split this colour into its own island')
    args = ap.parse_args()
    mesh, base, out = args.mesh, args.base, args.out
    P, UV, N, T = load_mesh(mesh)
    b = np.array(Image.open(base).convert('RGB'))
    size = b.shape[0]
    isl, scale, ti = rasterise(P, UV, T, size)
    if args.split:
        isl = split_by_colour(isl, b, args.split)
    np.savez_compressed(out, isl=isl, scale=scale)
    print('islands', isl.max() + 1, 'covered', (isl >= 0).mean().round(3))
    for k in range(isl.max() + 1):
        m = isl == k
        if m.sum() < 50:
            continue
        ys, xs = np.where(m)
        print(k, 'px', m.sum(), 'bbox', xs.min(), ys.min(), xs.max(), ys.max(),
              'col', np.median(b[m], 0).astype(int), 'world/px', np.median(scale[m]).round(5))
