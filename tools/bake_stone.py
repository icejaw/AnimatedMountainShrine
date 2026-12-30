"""Rebuild the original pedestal maps with Python, NumPy and Pillow.

Coordinates are in model space and UV rows run bottom to top. The layout,
including the padding between faces, matches Pedestal.AtlasUV.
"""
from pathlib import Path
import numpy as np
from PIL import Image

OUT = Path(__file__).resolve().parents[1] / "Textures"
STONE = (73, 68, 65)
SHADOW = (55, 52, 49)
RECESS = (46, 44, 43)
CHIP = (86, 81, 78)


def lattice(x, y, z):
    h = x * 1664525 ^ y * 362437 ^ z * 900001
    h = (h ^ (h >> 13)) * 0x85ebca6b
    h = (h ^ (h >> 16)) * 0xc2b2ae35
    h ^= h >> 16
    return (h & 65535).astype(np.float32) / 32767.5 - 1


def noise(p):
    cell = np.floor(p)
    x, y, z = p - cell
    i, j, k = cell.astype(np.int32).astype(np.uint32)

    def row(b, c):
        return (1-x) * lattice(i, b, c) + x * lattice(i+1, b, c)

    return ((1-z) * ((1-y) * row(j, k) + y * row(j+1, k)) +
            z * ((1-y) * row(j, k+1) + y * row(j+1, k+1)))


def field(q):
    return .68 * noise(q*3.9) + .31 * noise(q*8.8) + .15 * noise(q*21)


def saturate(x):
    return np.clip(x, 0, 1)


def stone(x, y, z, shade, edge, side=None):
    """Sample one continuous rock pattern around corners and across the rim."""
    q = np.stack((x*.91 + y*.33 + 5.8, y*.93 - x*.33 + 6.2,
                  z*1.23 + y*.17 - x*.32 + 3.5)).astype(np.float32)
    f = field(q)
    grain, wear, grit = noise(q*12), noise(q*6.3), noise(q*37)
    mineral = saturate((f - .31 + grain*.11)*5)
    pits = saturate((-f - .24 + grit*.10)*6)
    polish = saturate(1 - edge / (.034 + .022*wear + .009*grit))
    flecks = saturate((grain*.7 + grit*.35 - .55)*9)
    dust = saturate((.5 - z + .09*wear)*5)
    strata = np.round(4*f)*.25
    value = (1 + .19*strata + .04*grain + .018*grit + .13*mineral - .1*pits
             + .09*flecks + .24*polish) * (1 - .15*dust)
    tint = mineral + .8*polish + .35*flecks
    rgb = value[..., None]*shade + tint[..., None]*(7, 3.6, 1)

    # Transform surface relief into the tangent frame for each island.
    dx, dy, dz = [-.66 * (field(q + v[:, None, None]) - f)
                  for v in np.eye(3, dtype=np.float32)*.023]
    if side is None:
        u, v = dx, dy
    else:
        u, v = (dx, dy, -dx, -dy)[side], dz
    scale = 127.5 / np.sqrt(1 + u*u + v*v)
    green = 127.5 + v*scale
    # Match the game's packed normals. X is stored in alpha and Y in green.
    normal = np.stack((np.full_like(u, 255), green, green, 127.5 + u*scale), axis=-1)
    return tuple(np.clip(np.rint(m), 0, 255).astype(np.uint8) for m in (rgb, normal))


def cap():
    y, x = (np.indices((512, 512), dtype=np.float32) - 255.5)/168
    r = np.maximum(abs(x), abs(y))
    # Wear follows the two exposed edges, including the raised seat's crest.
    rise = saturate((1.24 - r)/.045)
    z = 1.20 + .055*rise
    edge = np.minimum(np.hypot(r - 1.41, z - 1.20), np.hypot(r - 1.195, z - 1.255))
    return stone(x, y, z, STONE, edge)


def elevation(side, recessed):
    v, u = np.indices((128 if recessed else 256, 512), dtype=np.float32) + .5
    depth = (1.235 if side % 2 else 1.275)
    if recessed:
        along, z = (u - 202)/144, .5 + (v - 64)/144
        radius = np.full_like(u, depth - .055)
        shade = np.where((u < 400)[..., None], RECESS,
                         np.where((u < 456)[..., None], SHADOW, CHIP))
    else:
        slab = v >= 168
        along = (u - 256)/168
        z = np.where(slab, .965 + (v - 184)/168, .18 + (v - 20)/168)
        radius = np.where(slab, 1.41, depth).astype(np.float32)
        shade = STONE
    x, y = ((along, -radius), (radius, along), (-along, radius), (-radius, -along))[side]
    ax, ay = abs(x), abs(y)
    edge = np.minimum.reduce((np.hypot(ax-1.235, ay-1.275),
                              np.hypot(ax-.9324, ay-1.275),
                              np.hypot(ax-1.235, ay-.9626)))
    if not recessed:
        edge = np.where(slab, np.minimum.reduce((abs(1.20-z), abs(.965-z),
                                                abs(1.41-abs(along)))), edge)
    return stone(x, y, z, shade, edge, side)


def bake():
    maps = [np.empty((1024, 1024, c), np.uint8) for c in (3, 4)]

    def put(left, bottom, images):
        for atlas, tile in zip(maps, images):
            h, w = tile.shape[:2]
            atlas[bottom:bottom+h, left:left+w] = tile

    put(0, 512, cap())
    for side in range(4):
        put(512*(side % 2), 256*(side // 2), elevation(side, False))
        put(512, 512 + 128*side, elevation(side, True))
    OUT.mkdir(exist_ok=True)
    for name, atlas in zip(("Stone", "StoneNormal"), maps):
        Image.fromarray(atlas[::-1]).save(OUT / (name + ".png"))


if __name__ == "__main__":
    bake()
