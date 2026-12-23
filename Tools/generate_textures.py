#!/usr/bin/env python3
"""Generate BlockFall's detailed sprite textures with PIL.

Output: Assets/Resources/Textures/*.png (+ Unity .meta files), loaded at
runtime via Resources.Load<Texture2D>("Textures/<name>") from
BlockFallMaterials.MakeTextured. Regenerate any time with:

    python3 Tools/generate_textures.py

Design rules (match the existing fake light rig in BlockFallMaterials):
  * warm key light from the top-left, cool rim/shade toward bottom-right,
    baked into every texture as a diagonal gradient;
  * channels capped at 240 so nothing blows out to white (the 0.94 cap);
  * "tinted" textures (wall/floor/steel/shirt/pants/leather) are light
    neutral luminance maps multiplied by the material colour in code, so
    the existing palette, Shade() variants and flash colours still work;
  * box/vest/skin/hat textures are full colour and used with a white tint;
  * no readable text (cube -Z face mirroring is not guaranteed): stencil
    arrows, bars and symbols only, all mirror-safe;
  * deterministic: every texture has its own seeded RNG.
"""
import hashlib
import math
import os
import random

from PIL import Image, ImageChops, ImageDraw, ImageFilter

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OUT = os.path.join(ROOT, "Assets", "Resources", "Textures")
CAP = 240  # 0.94 * 255, the project's below-white cap
SS = 2     # supersample factor for antialiased shapes


# ---------------------------------------------------------------- helpers

def rng(name):
    return random.Random(int(hashlib.md5(name.encode()).hexdigest()[:8], 16))


def canvas(w, h, base):
    """Supersampled RGB canvas; finish() downscales it."""
    return Image.new("RGB", (w * SS, h * SS), base)


def overlay(img):
    return Image.new("RGBA", img.size, (0, 0, 0, 0))


def composite(img, ov):
    return Image.alpha_composite(img.convert("RGBA"), ov).convert("RGB")


def finish(img, name, wrap_repeat=True, alpha=False):
    img = img.resize((img.width // SS, img.height // SS), Image.LANCZOS)
    if alpha:
        r, g, b, a = img.split()
        img = Image.merge("RGBA", tuple(
            ch.point(lambda v: min(v, CAP)) for ch in (r, g, b)) + (a,))
    else:
        img = img.point(lambda v: min(v, CAP))
    path = os.path.join(OUT, name + ".png")
    img.save(path, optimize=True)
    write_meta(path, name, wrap_repeat, alpha)
    print(f"{name}.png  {img.width}x{img.height}  {os.path.getsize(path)//1024} KB")


def write_meta(png_path, name, wrap_repeat, alpha):
    guid = hashlib.md5(("blockfall-texture-" + name).encode()).hexdigest()
    wrap = 0 if wrap_repeat else 1  # 0 = Repeat (tiling), 1 = Clamp
    meta = f"""fileFormatVersion: 2
guid: {guid}
TextureImporter:
  internalIDToNameTable: []
  externalObjects: {{}}
  serializedVersion: 13
  mipmaps:
    mipMapMode: 0
    enableMipMap: 1
    sRGBTexture: 1
    linearTexture: 0
    fadeOut: 0
    borderMipMap: 0
    mipMapsPreserveCoverage: 0
    alphaTestReferenceValue: 0.5
    mipMapFadeDistanceStart: 1
    mipMapFadeDistanceEnd: 3
  bumpmap:
    convertToNormalMap: 0
    externalNormalMap: 0
    heightScale: 0.25
    normalMapFilter: 0
    flipGreenChannel: 0
  isReadable: 0
  streamingMipmaps: 0
  streamingMipmapsPriority: 0
  vTOnly: 0
  ignoreMasterTextureLimit: 0
  grayScaleToAlpha: 0
  generateCubemap: 6
  cubemapConvolution: 0
  seamlessCubemap: 0
  textureFormat: 1
  maxTextureSize: 2048
  textureSettings:
    serializedVersion: 2
    filterMode: 1
    aniso: 4
    mipBias: 0
    wrapU: {wrap}
    wrapV: {wrap}
    wrapW: {wrap}
  nPOTScale: 1
  lightmap: 0
  compressionQuality: 50
  spriteMode: 0
  spriteExtrude: 1
  spriteMeshType: 1
  alignment: 0
  spritePivot: {{x: 0.5, y: 0.5}}
  spritePixelsToUnits: 100
  spriteBorder: {{x: 0, y: 0, z: 0, w: 0}}
  spriteGenerateFallbackPhysicsShape: 1
  alphaUsage: 1
  alphaIsTransparency: {1 if alpha else 0}
  spriteTessellationDetail: -1
  textureType: 0
  textureShape: 1
  singleChannelComponent: 0
  flipbookRows: 1
  flipbookColumns: 1
  maxTextureSizeSet: 0
  compressionQualitySet: 0
  textureFormatSet: 0
  ignorePngGamma: 0
  applyGammaDecoding: 0
  swizzle: 50462976
  cookieLightType: 0
  platformSettings:
  - serializedVersion: 3
    buildTarget: DefaultTexturePlatform
    maxTextureSize: 2048
    resizeAlgorithm: 0
    textureFormat: -1
    textureCompression: 1
    compressionQuality: 50
    crunchedCompression: 0
    allowsAlphaSplitting: 0
    overridden: 0
    ignorePlatformSupport: 0
    androidETC2FallbackOverride: 0
    forceMaximumCompressionQuality_BC6H_BC7: 0
  spriteSheet:
    serializedVersion: 2
    sprites: []
    outline: []
    physicsShape: []
    bones: []
    spriteID:
    internalID: 0
    vertices: []
    indices:
    edges: []
    weights: []
    secondaryTextures: []
    nameFileIdTable: {{}}
  spritePackingTag:
  pSDRemoveMatte: 0
  pSDShowRemoveMatteOption: 0
  userData:
  assetBundleName:
  assetBundleVariant:
"""
    with open(png_path + ".meta", "w") as f:
        f.write(meta)


def folder_meta(path, name):
    guid = hashlib.md5(("blockfall-folder-" + name).encode()).hexdigest()
    with open(path + ".meta", "w") as f:
        f.write(f"""fileFormatVersion: 2
guid: {guid}
folderAsset: yes
DefaultImporter:
  externalObjects: {{}}
  userData:
  assetBundleName:
  assetBundleVariant:
""")


def key_light(img, strength=0.16, warm=(255, 238, 205), cool=(165, 190, 230)):
    """Diagonal fake light: warm/bright top-left -> cool/dark bottom-right."""
    w, h = img.size
    small = Image.new("RGB", (64, 64))
    px = small.load()
    for y in range(64):
        for x in range(64):
            t = (x + y) / 126.0              # 0 top-left, 1 bottom-right
            f = 1.0 + strength * (1.0 - 2.0 * t)
            tint = [warm[i] + (cool[i] - warm[i]) * t for i in range(3)]
            px[x, y] = tuple(max(0, min(255, int(255 * f * tint[i] / 255.0)))
                             for i in range(3))
    grad = small.resize((w, h), Image.BILINEAR).filter(ImageFilter.GaussianBlur(8))
    return ImageChops.multiply(img, grad)


def v_gradient(img, top_f, bottom_f):
    w, h = img.size
    strip = Image.new("L", (1, 64))
    for y in range(64):
        strip.putpixel((0, y), int(255 * (top_f + (bottom_f - top_f) * y / 63.0)))
    grad = strip.resize((w, h), Image.BILINEAR).convert("RGB")
    return ImageChops.multiply(img, grad)


def add_noise(img, sigma=7, blend=0.35):
    noise = Image.effect_noise(img.size, sigma).convert("RGB")
    return Image.blend(img, ImageChops.multiply(img, noise.point(
        lambda v: 128 + (v - 128) // 2)), blend)


def speckle(d, r, w, h, n, colors, rmin=1, rmax=3, alpha=(25, 80)):
    for _ in range(n):
        x, y = r.uniform(0, w), r.uniform(0, h)
        rad = r.uniform(rmin, rmax) * SS
        c = r.choice(colors)
        d.ellipse([x - rad, y - rad, x + rad, y + rad],
                  fill=c + (r.randint(*alpha),))


def scratches(d, r, w, h, n, color, alpha=(30, 90), length=(20, 120)):
    for _ in range(n):
        x, y = r.uniform(0, w), r.uniform(0, h)
        ang = r.uniform(0, math.tau)
        ln = r.uniform(*length) * SS
        d.line([x, y, x + math.cos(ang) * ln, y + math.sin(ang) * ln],
               fill=color + (r.randint(*alpha),), width=max(1, SS))


def grime_streaks(d, r, w, h, n, color=(20, 18, 16), alpha=(18, 55)):
    for _ in range(n):
        x = r.uniform(0, w)
        y0 = r.uniform(0, h * 0.5)
        ln = r.uniform(h * 0.15, h * 0.55)
        wid = r.uniform(3, 14) * SS
        d.rectangle([x - wid / 2, y0, x + wid / 2, y0 + ln],
                    fill=color + (r.randint(*alpha),))


def rivet(d, x, y, rad, dark=(30, 32, 38), light=(235, 238, 242)):
    d.ellipse([x - rad, y - rad, x + rad, y + rad], fill=dark + (200,))
    d.ellipse([x - rad * 0.72, y - rad * 0.72, x + rad * 0.72, y + rad * 0.72],
              fill=(150, 158, 168, 255))
    d.ellipse([x - rad * 0.45, y - rad * 0.55, x + rad * 0.05, y - rad * 0.05],
              fill=light + (230,))


def rivet_row(d, x0, y0, x1, y1, n, rad):
    for i in range(n):
        t = i / max(1, n - 1)
        rivet(d, x0 + (x1 - x0) * t, y0 + (y1 - y0) * t, rad)


def bevel_frame(d, box, width, light, dark, alpha=170):
    """Inset-panel bevel: light top/left, dark bottom/right."""
    x0, y0, x1, y1 = box
    d.line([x0, y1, x0, y0, x1, y0], fill=light + (alpha,), width=width)
    d.line([x1, y0, x1, y1, x0, y1], fill=dark + (alpha,), width=width)


def edge_ao(img, width_frac=0.045, alpha=95):
    w, h = img.size
    ov = overlay(img)
    d = ImageDraw.Draw(ov)
    wid = int(min(w, h) * width_frac)
    d.rectangle([0, 0, w - 1, h - 1], outline=(8, 10, 16, alpha), width=wid)
    ov = ov.filter(ImageFilter.GaussianBlur(wid * 0.7))
    return composite(img, ov)


def weave(img, step=3, alpha=26):
    """Fabric weave: alternating warp/weft lines (tileable if size % step)."""
    ov = overlay(img)
    d = ImageDraw.Draw(ov)
    w, h = img.size
    s = step * SS
    for x in range(0, w, s):
        d.line([x, 0, x, h], fill=(0, 0, 0, alpha), width=SS)
        d.line([x + s // 2, 0, x + s // 2, h], fill=(255, 255, 255, alpha // 2),
               width=SS)
    for y in range(0, h, s):
        d.line([0, y, w, y], fill=(0, 0, 0, alpha), width=SS)
    return composite(img, ov)


def brushed_metal(img, r, n=260, alpha=(14, 42)):
    ov = overlay(img)
    d = ImageDraw.Draw(ov)
    w, h = img.size
    for _ in range(n):
        y = r.uniform(0, h)
        x = r.uniform(-w * 0.2, w * 0.6)
        ln = r.uniform(w * 0.25, w * 0.9)
        c = (255, 255, 255) if r.random() < 0.5 else (0, 0, 0)
        d.line([x, y, x + ln, y], fill=c + (r.randint(*alpha),), width=SS)
    return composite(img, ov)


def wood_planks(img, r, planks=4, base=(196, 152, 102), dark=(120, 84, 48),
                light=(232, 196, 146), vertical=False):
    """Plank seams + wavy grain + knots. Light warm wood (tint-friendly)."""
    ov = overlay(img)
    d = ImageDraw.Draw(ov)
    w, h = img.size
    span = w if vertical else h
    for p in range(planks):
        a0 = span * p / planks
        a1 = span * (p + 1) / planks
        tone = r.uniform(-14, 14)
        rect = [a0, 0, a1, h] if vertical else [0, a0, w, a1]
        d.rectangle(rect, fill=tuple(max(0, min(255, int(base[i] + tone)))
                                     for i in range(3)) + (255,))
        # grain: wavy lines along the plank
        for _ in range(26):
            off = r.uniform(a0 + 4 * SS, a1 - 4 * SS)
            amp = r.uniform(1.5, 5) * SS
            phase = r.uniform(0, math.tau)
            pts = []
            steps = 28
            for i in range(steps + 1):
                t = i / steps
                along = t * (h if vertical else w)
                wob = math.sin(phase + t * r.uniform(4, 9)) * amp
                pts.append((off + wob, along) if vertical else (along, off + wob))
            c = dark if r.random() < 0.65 else light
            d.line(pts, fill=c + (r.randint(35, 95),), width=SS)
        # knot
        if r.random() < 0.8:
            kx = r.uniform(a0 + span / planks * 0.25, a1 - span / planks * 0.25)
            ky = r.uniform((h if vertical else w) * 0.15,
                           (h if vertical else w) * 0.85)
            cx, cy = (kx, ky) if vertical else (ky, kx)
            for rad in (9, 6, 3):
                rr = rad * SS
                d.ellipse([cx - rr, cy - rr * 0.7, cx + rr, cy + rr * 0.7],
                          outline=dark + (150,), width=SS)
        # seam + highlight under it
        if p > 0:
            if vertical:
                d.line([a0, 0, a0, h], fill=dark + (220,), width=3 * SS)
                d.line([a0 + 3 * SS, 0, a0 + 3 * SS, h],
                       fill=light + (120,), width=SS)
            else:
                d.line([0, a0, w, a0], fill=dark + (220,), width=3 * SS)
                d.line([0, a0 + 3 * SS, w, a0 + 3 * SS],
                       fill=light + (120,), width=SS)
    return composite(img, ov)


def batten_frame(img, frac=0.11, base=(168, 124, 78), dark=(104, 72, 40),
                 light=(220, 182, 130), nails=True):
    """Crate edge battens with a diagonal brace, nails at the corners."""
    ov = overlay(img)
    d = ImageDraw.Draw(ov)
    w, h = img.size
    bw = int(min(w, h) * frac)
    d.rectangle([0, 0, w - 1, bw], fill=base + (255,))
    d.rectangle([0, h - bw, w - 1, h - 1], fill=base + (255,))
    d.rectangle([0, 0, bw, h - 1], fill=base + (255,))
    d.rectangle([w - bw, 0, w - 1, h - 1], fill=base + (255,))
    d.line([bw, h - bw, w - bw, bw], fill=base + (235,), width=int(bw * 0.8))
    bevel_frame(d, (bw, bw, w - bw, h - bw), 3 * SS, light, dark, 190)
    bevel_frame(d, (2 * SS, 2 * SS, w - 2 * SS, h - 2 * SS), 3 * SS,
                light, dark, 170)
    if nails:
        for cx in (bw // 2, w - bw // 2):
            for cy in (bw // 2, h - bw // 2):
                rivet(d, cx, cy, 5 * SS, dark=(60, 44, 28))
    return composite(img, ov)


def stencil_arrow(d, cx, cy, size, color, alpha=200):
    s = size
    d.polygon([(cx, cy - s), (cx + s * 0.55, cy - s * 0.1),
               (cx + s * 0.22, cy - s * 0.1), (cx + s * 0.22, cy + s),
               (cx - s * 0.22, cy + s), (cx - s * 0.22, cy - s * 0.1),
               (cx - s * 0.55, cy - s * 0.1)], fill=color + (alpha,))


def hazard_band(d, x0, y0, x1, y1, c1, c2, stripe=26):
    """Diagonal hazard stripes clipped to a rectangle (drawn, then masked
    by overpainting is overkill: stripes are drawn as clipped polygons)."""
    d.rectangle([x0, y0, x1, y1], fill=c1 + (255,))
    hgt = y1 - y0
    x = x0 - hgt
    while x < x1:
        d.polygon([(x, y1), (x + stripe * SS, y1),
                   (x + stripe * SS + hgt, y0), (x + hgt, y0)],
                  fill=c2 + (255,))
        x += stripe * 2 * SS
    # clip overflow with destination-out style: redraw outside is caller's
    # problem only at texture edges, where overflow is off-canvas anyway.


def cracks(d, r, w, h, n, color, alpha=(90, 170), width=SS):
    for _ in range(n):
        x, y = r.uniform(0, w), r.uniform(0, h)
        ang = r.uniform(0, math.tau)
        pts = [(x, y)]
        for _ in range(r.randint(5, 12)):
            ang += r.uniform(-0.7, 0.7)
            step = r.uniform(14, 42) * SS
            x += math.cos(ang) * step
            y += math.sin(ang) * step
            pts.append((x, y))
        d.line(pts, fill=color + (r.randint(*alpha),), width=width)


# ------------------------------------------------------- warehouse surfaces

def tex_wall_panel():
    """Neutral panel map (tinted by wall colour in code). 1024x512 so a
    tile stays ~2:1 on the wide, short wall bands."""
    r = rng("wall_panel")
    img = canvas(1024, 512, (214, 219, 226))
    w, h = img.size
    ov = overlay(img)
    d = ImageDraw.Draw(ov)
    # corrugated ribs: vertical light/shadow pairs
    rib = w // 16
    for i in range(16):
        x = i * rib
        d.rectangle([x, 0, x + rib // 2, h], fill=(255, 255, 255, 22))
        d.rectangle([x + rib // 2, 0, x + rib, h], fill=(70, 84, 104, 32))
        d.line([x, 0, x, h], fill=(52, 64, 82, 120), width=2 * SS)
    # panel seams: one vertical centre seam + horizontal seam
    d.line([w // 2, 0, w // 2, h], fill=(40, 50, 66, 200), width=4 * SS)
    d.line([0, h // 2, w, h // 2], fill=(40, 50, 66, 170), width=4 * SS)
    d.line([0, 3 * SS, w, 3 * SS], fill=(255, 255, 255, 90), width=2 * SS)
    # rivets along seams and edges
    rivet_row(d, 26 * SS, 26 * SS, w - 26 * SS, 26 * SS, 9, 6 * SS)
    rivet_row(d, 26 * SS, h - 26 * SS, w - 26 * SS, h - 26 * SS, 9, 6 * SS)
    rivet_row(d, w // 2, 40 * SS, w // 2, h - 40 * SS, 5, 6 * SS)
    # stencil bay marker: chevrons + bars (mirror-safe), faded paint
    for i in range(3):
        cx = w * 0.25
        cy = h * (0.30 + i * 0.20)
        d.line([cx - 42 * SS, cy + 16 * SS, cx, cy - 16 * SS,
                cx + 42 * SS, cy + 16 * SS],
               fill=(240, 244, 248, 66), width=11 * SS)
    for i in range(4):
        d.rectangle([w * 0.68, h * (0.24 + i * 0.15),
                     w * (0.68 + 0.10 + 0.05 * ((i * 7) % 3)),
                     h * (0.24 + i * 0.15) + 13 * SS],
                    fill=(240, 244, 248, 52))
    grime_streaks(d, r, w, h, 18, alpha=(10, 34))
    scratches(d, r, w, h, 40, (240, 244, 248))
    scratches(d, r, w, h, 30, (50, 60, 76))
    speckle(d, r, w, h, 500, [(60, 72, 90), (235, 240, 246)], 1, 2.4)
    img = composite(img, ov)
    img = add_noise(img, 6, 0.30)
    img = v_gradient(img, 1.0, 0.82)          # grime toward the floor
    img = key_light(img, 0.07)
    finish(img, "wall_panel", wrap_repeat=True)


def tex_floor_concrete():
    """Neutral concrete (tinted per floor strip). Squashed vertically by
    the perspective floor band, which reads as foreshortening."""
    r = rng("floor_concrete")
    img = canvas(512, 512, (206, 211, 218))
    w, h = img.size
    ov = overlay(img)
    d = ImageDraw.Draw(ov)
    # large tonal patches / stains
    for _ in range(26):
        x, y = r.uniform(0, w), r.uniform(0, h)
        rad = r.uniform(50, 190) * SS
        c = r.choice([(150, 158, 170), (228, 232, 238), (128, 136, 150)])
        d.ellipse([x - rad, y - rad * 0.6, x + rad, y + rad * 0.6],
                  fill=c + (r.randint(22, 52),))
    # expansion joints (cross) with worn paint line beside one
    d.line([w // 2, 0, w // 2, h], fill=(56, 62, 72, 210), width=5 * SS)
    d.line([0, h // 2, w, h // 2], fill=(56, 62, 72, 210), width=5 * SS)
    d.line([w // 2 + 16 * SS, 0, w // 2 + 16 * SS, h],
           fill=(226, 196, 110, 90), width=7 * SS)
    # tyre scuff arcs
    for _ in range(9):
        x, y = r.uniform(0, w), r.uniform(0, h)
        rad = r.uniform(70, 220) * SS
        a0 = r.uniform(0, 360)
        d.arc([x - rad, y - rad, x + rad, y + rad], a0, a0 + r.uniform(30, 90),
              fill=(40, 44, 52, r.randint(45, 95)), width=r.randint(4, 9) * SS)
    cracks(d, r, w, h, 7, (70, 76, 88), (80, 150))
    speckle(d, r, w, h, 2600, [(90, 98, 110), (238, 242, 246), (140, 148, 160)],
            0.8, 2.2, (40, 110))
    img = composite(img, ov)
    img = img.filter(ImageFilter.GaussianBlur(SS * 0.6))
    img = add_noise(img, 8, 0.38)
    img = key_light(img, 0.06)
    finish(img, "floor_concrete", wrap_repeat=True)


def tex_steel_diamond():
    """Neutral diamond-plate steel (tinted): floor edge, conveyor, pads."""
    r = rng("steel_diamond")
    img = canvas(256, 256, (198, 204, 212))
    w, h = img.size
    ov = overlay(img)
    d = ImageDraw.Draw(ov)
    step = 32 * SS
    for row, y in enumerate(range(step // 2, h, step)):
        off = step // 2 if row % 2 else 0
        for x in range(-step, w + step, step):
            cx = x + off
            # raised lozenge: light top-left facet, dark bottom-right
            d.polygon([(cx, y - 11 * SS), (cx + 13 * SS, y),
                       (cx, y + 11 * SS), (cx - 13 * SS, y)],
                      fill=(226, 232, 240, 255))
            d.polygon([(cx, y - 11 * SS), (cx + 13 * SS, y), (cx, y)],
                      fill=(240, 244, 248, 255))
            d.polygon([(cx, y + 11 * SS), (cx - 13 * SS, y), (cx, y)],
                      fill=(150, 160, 174, 255))
    speckle(d, r, w, h, 350, [(90, 100, 114), (238, 242, 246)], 0.8, 2)
    scratches(d, r, w, h, 22, (240, 244, 248), (40, 100), (16, 70))
    img = composite(img, ov)
    img = brushed_metal(img, r, 120, (10, 30))
    img = add_noise(img, 6, 0.28)
    img = key_light(img, 0.08)
    finish(img, "steel_diamond", wrap_repeat=True)


def tex_crate_wood():
    """Racking/back-wall crate: light planks + battens, tint-lerped in code
    toward each crate's haze colour."""
    r = rng("crate_wood")
    img = canvas(512, 512, (196, 152, 102))
    img = wood_planks(img, r, planks=4)
    img = batten_frame(img)
    ov = overlay(img)
    d = ImageDraw.Draw(ov)
    w, h = img.size
    # faded stencil: up arrows + handling bars in the open centre
    stencil_arrow(d, w * 0.40, h * 0.46, 34 * SS, (84, 60, 36), 130)
    stencil_arrow(d, w * 0.60, h * 0.46, 34 * SS, (84, 60, 36), 130)
    for i in range(3):
        d.rectangle([w * 0.36, h * (0.60 + i * 0.055),
                     w * (0.64 - i * 0.05), h * (0.60 + i * 0.055) + 9 * SS],
                    fill=(84, 60, 36, 110))
    speckle(d, r, w, h, 500, [(110, 78, 44), (236, 204, 156)], 0.8, 2.2)
    img = composite(img, ov)
    img = add_noise(img, 7, 0.30)
    img = key_light(img, 0.13)
    img = edge_ao(img)
    finish(img, "crate_wood", wrap_repeat=False)


# ------------------------------------------------------------- box textures
# Full colour, white tint in code. Each bakes: material detail, an inset
# panel (replacing the old flat FrontPanel cube), corner wear, warm key
# top-left / cool shade bottom-right, edge AO. The geometry symbol plate
# sits in the centre, so centre detail stays quiet and edges carry it.

def box_base(name, base):
    img = canvas(512, 512, base)
    return img, rng(name)


def box_finish(img, name, r, inset_light, inset_dark):
    w, h = img.size
    ov = overlay(img)
    d = ImageDraw.Draw(ov)
    m = int(w * 0.085)
    bevel_frame(d, (m, m, w - m, h - m), 4 * SS, inset_light, inset_dark, 150)
    bevel_frame(d, (m + 10 * SS, m + 10 * SS, w - m - 10 * SS, h - m - 10 * SS),
                2 * SS, inset_dark, inset_light, 80)
    # corner wear: pale scuffs top-left, dark knocks bottom-right
    for cx, cy, c in [(m, m, inset_light), (w - m, m, inset_light),
                      (m, h - m, inset_dark), (w - m, h - m, inset_dark)]:
        for _ in range(7):
            x = cx + r.uniform(-26, 26) * SS
            y = cy + r.uniform(-26, 26) * SS
            ln = r.uniform(8, 34) * SS
            ang = r.uniform(0, math.tau)
            d.line([x, y, x + math.cos(ang) * ln, y + math.sin(ang) * ln],
                   fill=c + (r.randint(60, 140),), width=2 * SS)
    img = composite(img, ov)
    img = key_light(img, 0.14)
    img = edge_ao(img)
    finish(img, name, wrap_repeat=False)


def tex_box_useful():
    img, r = box_base("box_useful", (178, 132, 82))     # cardboard
    w, h = img.size
    ov = overlay(img)
    d = ImageDraw.Draw(ov)
    # corrugated fibre streaks + flap seams near the top
    for _ in range(240):
        y = r.uniform(0, h)
        x = r.uniform(-w * 0.1, w * 0.7)
        c = (150, 108, 62) if r.random() < 0.6 else (208, 166, 112)
        d.line([x, y, x + r.uniform(w * 0.15, w * 0.45), y],
               fill=c + (r.randint(26, 70),), width=SS)
    d.line([0, h * 0.16, w, h * 0.16], fill=(122, 88, 50, 190), width=4 * SS)
    d.line([0, h * 0.16 + 5 * SS, w, h * 0.16 + 5 * SS],
           fill=(222, 184, 128, 130), width=2 * SS)
    d.line([w * 0.5, 0, w * 0.5, h * 0.16], fill=(122, 88, 50, 160),
           width=3 * SS)
    # printed handling marks, corners (geometry label covers the centre)
    stencil_arrow(d, w * 0.17, h * 0.86, 26 * SS, (96, 66, 38), 170)
    stencil_arrow(d, w * 0.27, h * 0.86, 26 * SS, (96, 66, 38), 170)
    d.rectangle([w * 0.76, h * 0.80, w * 0.90, h * 0.92],
                outline=(96, 66, 38, 170), width=4 * SS)
    d.line([w * 0.76, h * 0.86, w * 0.90, h * 0.86],
           fill=(96, 66, 38, 150), width=3 * SS)
    for i in range(3):  # fake print bars top-right
        d.rectangle([w * 0.72, h * (0.05 + i * 0.045),
                     w * (0.92 - i * 0.05), h * (0.05 + i * 0.045) + 8 * SS],
                    fill=(96, 66, 38, 130))
    speckle(d, r, w, h, 700, [(130, 94, 54), (224, 188, 134)], 0.8, 2.2)
    img = composite(img, ov)
    img = add_noise(img, 7, 0.32)
    box_finish(img, "box_useful", r, (226, 190, 138), (110, 78, 44))


def tex_box_light():
    img, r = box_base("box_light", (226, 188, 52))      # painted yellow wood
    img = wood_planks(img, r, planks=4, base=(226, 188, 52),
                      dark=(166, 130, 30), light=(246, 220, 120))
    w, h = img.size
    ov = overlay(img)
    d = ImageDraw.Draw(ov)
    # pale foam corner protectors
    m = int(w * 0.13)
    for cx, cy in [(0, 0), (w, 0), (0, h), (w, h)]:
        d.rectangle([min(cx, w - m) if cx else 0, min(cy, h - m) if cy else 0,
                     m if not cx else w, m if not cy else h],
                    fill=(238, 230, 206, 235))
        bevel_frame(d, (2 * SS, 2 * SS, w - 2 * SS, h - 2 * SS), 3 * SS,
                    (250, 246, 228), (150, 140, 110), 160)
    # stencil feather chevrons top/bottom edges
    for i in range(3):
        cy = h * (0.10 + i * 0.045)
        d.line([w * 0.38, cy + 12 * SS, w * 0.5, cy - 12 * SS,
                w * 0.62, cy + 12 * SS], fill=(120, 92, 22, 150), width=7 * SS)
    speckle(d, r, w, h, 450, [(170, 134, 34), (248, 226, 140)], 0.8, 2.2)
    scratches(d, r, w, h, 26, (250, 236, 170), (50, 110), (14, 70))
    img = composite(img, ov)
    img = add_noise(img, 6, 0.26)
    box_finish(img, "box_light", r, (250, 230, 150), (146, 112, 26))


def tex_box_medium():
    img, r = box_base("box_medium", (34, 140, 143))     # teal metal crate
    img = brushed_metal(img, r, 300)
    w, h = img.size
    ov = overlay(img)
    d = ImageDraw.Draw(ov)
    # pressed panel ribs
    for fx in (0.22, 0.78):
        d.line([w * fx, h * 0.08, w * fx, h * 0.92],
               fill=(16, 84, 88, 170), width=6 * SS)
        d.line([w * fx + 6 * SS, h * 0.08, w * fx + 6 * SS, h * 0.92],
               fill=(110, 210, 208, 120), width=3 * SS)
    # vent slots bottom edge
    for i in range(6):
        x = w * (0.30 + i * 0.08)
        d.rounded_rectangle([x, h * 0.885, x + w * 0.045, h * 0.925],
                            radius=6 * SS, fill=(12, 62, 66, 220))
    rivet_row(d, 30 * SS, 30 * SS, w - 30 * SS, 30 * SS, 6, 7 * SS)
    rivet_row(d, 30 * SS, h - 30 * SS, w - 30 * SS, h - 30 * SS, 6, 7 * SS)
    grime_streaks(d, r, w, h, 12, (10, 40, 42), (16, 44))
    scratches(d, r, w, h, 34, (190, 240, 238), (40, 100), (16, 90))
    speckle(d, r, w, h, 400, [(18, 92, 96), (140, 224, 220)], 0.8, 2)
    img = composite(img, ov)
    img = add_noise(img, 6, 0.28)
    box_finish(img, "box_medium", r, (130, 222, 218), (14, 70, 74))


def tex_box_heavy():
    img, r = box_base("box_heavy", (62, 66, 76))        # dark iron
    img = brushed_metal(img, r, 340, (18, 52))
    w, h = img.size
    ov = overlay(img)
    d = ImageDraw.Draw(ov)
    # cast plate seams (cross, under the geometry bands)
    d.line([w * 0.5, 0, w * 0.5, h], fill=(26, 28, 34, 200), width=5 * SS)
    d.line([0, h * 0.5, w, h * 0.5], fill=(26, 28, 34, 200), width=5 * SS)
    # rust bloom + streaks, heavier at the bottom
    for _ in range(60):
        x = r.uniform(0, w)
        y = h * (0.35 + 0.65 * r.random() ** 0.6)
        rad = r.uniform(8, 46) * SS
        c = r.choice([(138, 82, 44), (104, 58, 32), (160, 104, 56)])
        d.ellipse([x - rad, y - rad * 0.55, x + rad, y + rad * 0.55],
                  fill=c + (r.randint(16, 55),))
    grime_streaks(d, r, w, h, 20, (96, 54, 30), (30, 80))
    # worn hazard ticks along the bottom edge
    for i in range(8):
        x = w * (0.04 + i * 0.12)
        d.polygon([(x, h), (x + w * 0.055, h), (x + w * 0.085, h * 0.93),
                   (x + w * 0.03, h * 0.93)], fill=(214, 158, 40, 150))
    rivet_row(d, 34 * SS, 34 * SS, w - 34 * SS, 34 * SS, 5, 9 * SS)
    rivet_row(d, 34 * SS, h - 34 * SS, w - 34 * SS, h - 34 * SS, 5, 9 * SS)
    scratches(d, r, w, h, 44, (196, 206, 220), (50, 120), (18, 110))
    speckle(d, r, w, h, 700, [(30, 32, 40), (150, 158, 172)], 0.8, 2.4)
    img = composite(img, ov)
    img = add_noise(img, 8, 0.34)
    box_finish(img, "box_heavy", r, (168, 178, 194), (22, 24, 30))


def tex_box_fire():
    img, r = box_base("box_fire", (168, 44, 30))        # scorched red metal
    img = brushed_metal(img, r, 220, (14, 40))
    w, h = img.size
    img = v_gradient(img, 0.92, 0.62)                   # soot toward bottom
    ov = overlay(img)
    d = ImageDraw.Draw(ov)
    # glowing ember cracks (bright core + warm halo)
    for _ in range(16):
        x, y = r.uniform(0, w), h * (0.25 + 0.75 * r.random())
        ang = r.uniform(0, math.tau)
        pts = [(x, y)]
        for _ in range(r.randint(4, 9)):
            ang += r.uniform(-0.8, 0.8)
            step = r.uniform(16, 44) * SS
            x += math.cos(ang) * step
            y += math.sin(ang) * step
            pts.append((x, y))
        d.line(pts, fill=(240, 110, 30, 110), width=7 * SS)
        d.line(pts, fill=(240, 190, 80, 220), width=3 * SS)
    # char patches + ash speckle
    for _ in range(34):
        x, y = r.uniform(0, w), h * (0.3 + 0.7 * r.random())
        rad = r.uniform(10, 42) * SS
        d.ellipse([x - rad, y - rad * 0.6, x + rad, y + rad * 0.6],
                  fill=(24, 14, 12, r.randint(22, 62)))
    speckle(d, r, w, h, 500, [(30, 18, 16), (240, 150, 60), (210, 200, 190)],
            0.8, 2.4, (40, 130))
    rivet_row(d, 30 * SS, 30 * SS, w - 30 * SS, 30 * SS, 6, 7 * SS)
    img = composite(img, ov)
    img = add_noise(img, 8, 0.34)
    box_finish(img, "box_fire", r, (240, 150, 90), (52, 18, 14))


def tex_box_ice():
    img, r = box_base("box_ice", (150, 205, 228))       # pale ice
    w, h = img.size
    img = v_gradient(img, 1.04, 0.86)
    ov = overlay(img)
    d = ImageDraw.Draw(ov)
    # deep blue veins + white fracture cracks
    cracks(d, r, w, h, 10, (52, 122, 178), (90, 170), 3 * SS)
    cracks(d, r, w, h, 14, (240, 248, 252), (120, 210), 2 * SS)
    # trapped bubbles
    for _ in range(120):
        x, y = r.uniform(0, w), r.uniform(0, h)
        rad = r.uniform(2, 9) * SS
        d.ellipse([x - rad, y - rad, x + rad, y + rad],
                  outline=(240, 250, 252, r.randint(70, 160)), width=SS)
        d.ellipse([x - rad * 0.4, y - rad * 0.5, x, y - rad * 0.1],
                  fill=(240, 250, 252, 150))
    # frost ferns in the corners: branching strokes
    for cx, cy, sx, sy in [(0, 0, 1, 1), (w, 0, -1, 1), (0, h, 1, -1),
                           (w, h, -1, -1)]:
        for i in range(7):
            ang = math.atan2(sy, sx) + r.uniform(-0.55, 0.55)
            ln = r.uniform(60, 170) * SS
            x1, y1 = cx + math.cos(ang) * ln, cy + math.sin(ang) * ln
            d.line([cx, cy, x1, y1], fill=(240, 250, 252, 150), width=3 * SS)
            for t in (0.35, 0.55, 0.75):
                bx, by = cx + (x1 - cx) * t, cy + (y1 - cy) * t
                bl = ln * 0.22 * (1 - t)
                for sgn in (-1, 1):
                    ba = ang + sgn * 0.8
                    d.line([bx, by, bx + math.cos(ba) * bl,
                            by + math.sin(ba) * bl],
                           fill=(240, 250, 252, 120), width=2 * SS)
    speckle(d, r, w, h, 600, [(240, 250, 252), (90, 160, 205)], 0.8, 2.2)
    img = composite(img, ov)
    img = add_noise(img, 5, 0.22)
    box_finish(img, "box_ice", r, (240, 250, 252), (70, 140, 190))


def tex_box_radiation():
    img, r = box_base("box_radiation", (224, 182, 34))  # hazard yellow
    img = brushed_metal(img, r, 240)
    w, h = img.size
    ov = overlay(img)
    d = ImageDraw.Draw(ov)
    # worn black hazard border (geometry stripes sit on top/bottom edges)
    bw = int(h * 0.085)
    hazard_band(d, 0, 0, w, bw, (224, 182, 34), (26, 26, 26), 30)
    hazard_band(d, 0, h - bw, w, h, (224, 182, 34), (26, 26, 26), 30)
    # ghost trefoil behind the geometry plate
    cx, cy, rad = w / 2, h / 2, w * 0.30
    for i in range(3):
        a0 = -90 + i * 120 - 30
        d.pieslice([cx - rad, cy - rad, cx + rad, cy + rad], a0, a0 + 60,
                   fill=(40, 90, 40, 62))
    d.ellipse([cx - rad * 0.22, cy - rad * 0.22, cx + rad * 0.22,
               cy + rad * 0.22], fill=(40, 90, 40, 70))
    # acid-green drip stains + scuffs
    grime_streaks(d, r, w, h, 14, (52, 110, 44), (26, 70))
    scratches(d, r, w, h, 36, (60, 52, 30), (50, 120), (16, 90))
    speckle(d, r, w, h, 550, [(150, 118, 24), (246, 220, 120), (70, 130, 60)],
            0.8, 2.4)
    rivet_row(d, 30 * SS, bw + 26 * SS, w - 30 * SS, bw + 26 * SS, 6, 7 * SS)
    img = composite(img, ov)
    img = add_noise(img, 7, 0.30)
    box_finish(img, "box_radiation", r, (248, 226, 140), (130, 102, 20))


def tex_box_magnetic():
    img, r = box_base("box_magnetic", (116, 66, 178))   # purple machine casing
    img = brushed_metal(img, r, 260)
    w, h = img.size
    ov = overlay(img)
    d = ImageDraw.Draw(ov)
    # coil windings: horizontal bands top and bottom
    for band_y in (h * 0.06, h * 0.86):
        for i in range(5):
            y = band_y + i * 13 * SS
            d.line([w * 0.08, y, w * 0.92, y], fill=(66, 34, 110, 190),
                   width=6 * SS)
            d.line([w * 0.08, y + 4 * SS, w * 0.92, y + 4 * SS],
                   fill=(196, 158, 240, 130), width=2 * SS)
    # circuit traces with pads, running in from the sides
    for side in (0, 1):
        for i in range(4):
            y = h * (0.28 + i * 0.15)
            x0 = 0 if side == 0 else w
            x1 = w * (0.20 + 0.05 * ((i * 3) % 3)) * (1 if side == 0 else -1) \
                + (0 if side == 0 else w)
            d.line([x0, y, x1, y], fill=(206, 176, 248, 170), width=4 * SS)
            d.line([x1, y, x1, y + h * 0.07], fill=(206, 176, 248, 170),
                   width=4 * SS)
            rad = 8 * SS
            d.ellipse([x1 - rad, y + h * 0.07 - rad, x1 + rad,
                       y + h * 0.07 + rad], fill=(226, 206, 252, 220))
            d.ellipse([x1 - 3 * SS, y + h * 0.07 - 3 * SS, x1 + 3 * SS,
                       y + h * 0.07 + 3 * SS], fill=(70, 38, 118, 255))
    # polarity marks (mirror-safe + and -)
    d.line([w * 0.13, h * 0.13, w * 0.21, h * 0.13],
           fill=(240, 236, 248, 210), width=8 * SS)
    d.line([w * 0.17, h * 0.09, w * 0.17, h * 0.17],
           fill=(240, 236, 248, 210), width=8 * SS)
    d.line([w * 0.79, h * 0.13, w * 0.87, h * 0.13],
           fill=(240, 236, 248, 210), width=8 * SS)
    speckle(d, r, w, h, 420, [(72, 40, 122), (204, 170, 246)], 0.8, 2.2)
    img = composite(img, ov)
    img = add_noise(img, 6, 0.28)
    box_finish(img, "box_magnetic", r, (206, 176, 248), (58, 30, 98))


# ---------------------------------------------------------- Sorter textures

def tex_sorter_vest():
    """Hi-vis orange fabric, full colour / white tint. Geometry keeps the
    silver reflective stripes; this bakes weave, seams, shading."""
    r = rng("sorter_vest")
    img = canvas(256, 256, (238, 108, 22))
    img = weave(img, step=3, alpha=30)
    w, h = img.size
    ov = overlay(img)
    d = ImageDraw.Draw(ov)
    # stitched seams: centre zip tape + side seams + hem
    d.rectangle([w * 0.475, 0, w * 0.525, h], fill=(150, 62, 14, 200))
    for fx in (0.06, 0.94):
        for y in range(6 * SS, h, 16 * SS):
            d.line([w * fx, y, w * fx, y + 8 * SS],
                   fill=(252, 220, 170, 170), width=2 * SS)
    d.rectangle([0, h * 0.93, w, h], fill=(168, 70, 16, 200))
    # soft fold shading: vertical darker folds
    for fx, a in [(0.22, 28), (0.38, 18), (0.66, 32), (0.82, 44)]:
        d.rectangle([w * fx, 0, w * fx + 12 * SS, h], fill=(120, 48, 10, a))
    speckle(d, r, w, h, 320, [(180, 76, 16), (252, 170, 90)], 0.7, 1.8)
    img = composite(img, ov)
    img = img.filter(ImageFilter.GaussianBlur(SS * 0.5))
    img = add_noise(img, 6, 0.24)
    img = key_light(img, 0.15)
    img = edge_ao(img, 0.03, 70)
    finish(img, "sorter_vest", wrap_repeat=True)


def tex_sorter_shirt():
    """Neutral fabric weave (tinted teal in code) with fold shading."""
    r = rng("sorter_shirt")
    img = canvas(256, 256, (222, 226, 230))
    img = weave(img, step=3, alpha=34)
    w, h = img.size
    ov = overlay(img)
    d = ImageDraw.Draw(ov)
    for fx, a in [(0.18, 52), (0.42, 34), (0.70, 58), (0.88, 76)]:
        d.rectangle([w * fx, 0, w * fx + 14 * SS, h], fill=(96, 108, 122, a))
    for fy, a in [(0.30, 26), (0.72, 40)]:
        d.rectangle([0, h * fy, w, h * fy + 10 * SS], fill=(96, 108, 122, a))
    speckle(d, r, w, h, 260, [(150, 160, 172), (244, 247, 250)], 0.7, 1.8)
    img = composite(img, ov)
    img = img.filter(ImageFilter.GaussianBlur(SS * 0.5))
    img = add_noise(img, 6, 0.24)
    img = key_light(img, 0.10)
    finish(img, "sorter_shirt", wrap_repeat=True)


def tex_sorter_pants():
    """Neutral denim twill (tinted navy): diagonal weave, seams, fading."""
    r = rng("sorter_pants")
    img = canvas(256, 256, (216, 220, 228))
    w, h = img.size
    ov = overlay(img)
    d = ImageDraw.Draw(ov)
    for i in range(-h, w, 5 * SS):   # twill diagonal
        d.line([i, 0, i + h, h], fill=(120, 130, 146, 66), width=2 * SS)
    # faded thigh patches + crease lines
    for cx in (w * 0.28, w * 0.72):
        d.ellipse([cx - w * 0.16, h * 0.18, cx + w * 0.16, h * 0.62],
                  fill=(244, 247, 250, 26))
        d.line([cx, h * 0.06, cx, h * 0.94], fill=(110, 120, 138, 48),
               width=3 * SS)
    # stitched outseams
    for fx in (0.04, 0.96):
        for y in range(6 * SS, h, 15 * SS):
            d.line([w * fx, y, w * fx, y + 7 * SS],
                   fill=(240, 214, 150, 190), width=2 * SS)
    speckle(d, r, w, h, 300, [(140, 150, 166), (242, 245, 249)], 0.7, 1.8)
    img = composite(img, ov)
    img = img.filter(ImageFilter.GaussianBlur(SS * 0.4))
    img = add_noise(img, 6, 0.26)
    img = key_light(img, 0.10)
    finish(img, "sorter_pants", wrap_repeat=True)


def tex_sorter_skin():
    """Full-colour skin for head/jaw/ears/forearms: vertical gradient
    (forehead light, jaw shade), pores, faint freckles. Orientation-safe
    on spheres (no left/right features baked in)."""
    r = rng("sorter_skin")
    img = canvas(256, 256, (206, 138, 92))
    img = v_gradient(img, 1.10, 0.88)
    w, h = img.size
    ov = overlay(img)
    d = ImageDraw.Draw(ov)
    # warm cheek band + cooler jaw shadow
    d.ellipse([-w * 0.2, h * 0.34, w * 1.2, h * 0.78],
              fill=(224, 128, 84, 46))
    d.rectangle([0, h * 0.84, w, h], fill=(140, 92, 66, 60))
    speckle(d, r, w, h, 900, [(176, 112, 70), (232, 168, 118)], 0.6, 1.6,
            (26, 70))
    speckle(d, r, w, h, 90, [(150, 92, 56)], 0.8, 1.8, (50, 110))  # freckles
    img = composite(img, ov)
    img = img.filter(ImageFilter.GaussianBlur(SS * 0.7))
    img = add_noise(img, 5, 0.20)
    img = key_light(img, 0.10)
    finish(img, "sorter_skin", wrap_repeat=True)


def tex_sorter_face():
    """Transparent face-detail overlay quad: stubble, cheek shading,
    forehead creases, chin shadow. Geometry eyes/brows/nose/mouth sit
    in front of it. Symmetric, so quad mirroring cannot break it."""
    r = rng("sorter_face")
    img = Image.new("RGBA", (512 * SS, 512 * SS), (0, 0, 0, 0))
    w, h = img.size
    d = ImageDraw.Draw(img)
    # cheek shade (cool, right) + warm blush (left key side)
    d.ellipse([w * 0.58, h * 0.42, w * 0.98, h * 0.86], fill=(96, 74, 78, 30))
    d.ellipse([w * 0.04, h * 0.48, w * 0.40, h * 0.80], fill=(214, 110, 74, 26))
    # forehead creases under the brim
    for i in range(2):
        y = h * (0.13 + i * 0.045)
        d.arc([w * 0.24, y - h * 0.05, w * 0.76, y + h * 0.09], 15, 165,
              fill=(120, 76, 52, 84), width=3 * SS)
    # nose side shadow + under-lip shadow
    d.line([w * 0.545, h * 0.44, w * 0.565, h * 0.60],
           fill=(120, 76, 52, 70), width=5 * SS)
    d.ellipse([w * 0.38, h * 0.92, w * 0.62, h * 0.96], fill=(110, 70, 50, 56))
    # stubble: dense dots over jaw/chin/upper lip, fading upward
    for _ in range(5200):
        x = r.gauss(w * 0.5, w * 0.20)
        y = h * (0.70 + 0.30 * r.random() ** 0.7)
        if not (0 <= x < w and y < h):
            continue
        fade = (y / h - 0.70) / 0.30
        rad = r.uniform(0.8, 1.9) * SS
        d.ellipse([x - rad, y - rad, x + rad, y + rad],
                  fill=(52, 40, 34, int(26 + 78 * fade * r.random())))
    for _ in range(700):  # moustache shadow above the mouth line
        x = r.gauss(w * 0.5, w * 0.11)
        y = r.gauss(h * 0.82, h * 0.014)
        rad = r.uniform(0.8, 1.7) * SS
        d.ellipse([x - rad, y - rad, x + rad, y + rad],
                  fill=(52, 40, 34, r.randint(50, 130)))
    img = img.filter(ImageFilter.GaussianBlur(SS * 1.1))
    finish(img, "sorter_face", wrap_repeat=False, alpha=True)


def tex_sorter_hat():
    """Hard-hat yellow, full colour: scuffs, dust, moulded ribs shading."""
    r = rng("sorter_hat")
    img = canvas(256, 256, (238, 184, 24))
    img = v_gradient(img, 1.06, 0.88)
    w, h = img.size
    ov = overlay(img)
    d = ImageDraw.Draw(ov)
    for fx in (0.18, 0.38, 0.62, 0.82):   # moulded rib shading
        d.rectangle([w * fx, 0, w * fx + 7 * SS, h], fill=(176, 128, 14, 74))
        d.rectangle([w * fx + 7 * SS, 0, w * fx + 11 * SS, h],
                    fill=(252, 226, 130, 90))
    scratches(d, r, w, h, 40, (252, 240, 190), (60, 140), (10, 60))
    scratches(d, r, w, h, 26, (140, 100, 20), (50, 120), (10, 54))
    speckle(d, r, w, h, 420, [(190, 140, 22), (252, 228, 140)], 0.7, 2)
    grime_streaks(d, r, w, h, 5, (120, 92, 30), (10, 32))
    img = composite(img, ov)
    img = add_noise(img, 6, 0.24)
    img = key_light(img, 0.12)
    finish(img, "sorter_hat", wrap_repeat=True)


def tex_sorter_leather():
    """Neutral leather grain (tinted boot brown / glove tan)."""
    r = rng("sorter_leather")
    img = canvas(256, 256, (214, 208, 200))
    w, h = img.size
    ov = overlay(img)
    d = ImageDraw.Draw(ov)
    # creases
    cracks(d, r, w, h, 16, (120, 110, 98), (34, 78), 2 * SS)
    cracks(d, r, w, h, 14, (246, 242, 234), (60, 120), SS)
    speckle(d, r, w, h, 1500, [(150, 140, 126), (240, 236, 228)], 0.6, 1.8,
            (36, 100))
    # stitched seam near one edge
    for x in range(6 * SS, w, 15 * SS):
        d.line([x, h * 0.90, x + 7 * SS, h * 0.90],
               fill=(246, 228, 180, 200), width=2 * SS)
    img = composite(img, ov)
    img = add_noise(img, 7, 0.30)
    img = key_light(img, 0.10)
    finish(img, "sorter_leather", wrap_repeat=True)


def main():
    os.makedirs(OUT, exist_ok=True)
    folder_meta(os.path.join(ROOT, "Assets", "Resources"), "Resources")
    folder_meta(OUT, "Resources/Textures")
    tex_wall_panel()
    tex_floor_concrete()
    tex_steel_diamond()
    tex_crate_wood()
    tex_box_useful()
    tex_box_light()
    tex_box_medium()
    tex_box_heavy()
    tex_box_fire()
    tex_box_ice()
    tex_box_radiation()
    tex_box_magnetic()
    tex_sorter_vest()
    tex_sorter_shirt()
    tex_sorter_pants()
    tex_sorter_skin()
    tex_sorter_face()
    tex_sorter_hat()
    tex_sorter_leather()
    print("done ->", OUT)


if __name__ == "__main__":
    main()
