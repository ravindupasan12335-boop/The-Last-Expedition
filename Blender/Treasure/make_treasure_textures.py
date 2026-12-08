"""
Makes the URP textures for the treasure models (run after build_treasure.py):
  python -I Blender/Treasure/make_treasure_textures.py

For each material: <name>_BaseColor.png, <name>_Normal.png (8-bit) and <name>_MetallicSmoothness.png
(R = metallic, A = smoothness = 1 - roughness, as URP Lit reads it). Max 2048 px.
"""
import os
import numpy as np
from PIL import Image

SRC = "G:/Gmora-game Assets/temple prop"
HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.abspath(os.path.join(HERE, "..", "..", "Assets", "Environment", "Treasure", "Textures"))
os.makedirs(OUT, exist_ok=True)
MAX = 2048


def load(path, mode):
    im = Image.open(path)
    if im.mode.startswith("I;16") or im.mode == "I":
        a = np.asarray(im, dtype=np.float32) / 65535.0
        im = Image.fromarray((a * 255).clip(0, 255).astype(np.uint8))
    elif im.mode not in ("RGB", "RGBA", "L"):
        # 16-bit RGB PNGs: Pillow opens them as RGB already scaled on new versions; fall back to convert
        im = im.convert("RGB")
    im = im.convert(mode)
    if max(im.size) > MAX:
        im = im.resize((MAX, MAX), Image.LANCZOS)
    return im


def load_rgb16_safe(path):
    """Normal maps here are 16-bit RGB; read the raw bytes with numpy so nothing is clipped."""
    im = Image.open(path)
    if im.mode in ("RGB", "RGBA"):
        return load(path, "RGB")
    return load(path, "RGB")


def save(im, name):
    p = os.path.join(OUT, name)
    im.save(p, optimize=True)
    print("WROTE", p, im.size, im.mode)


def metal_smooth(metal_l, rough_l):
    m = np.asarray(metal_l, dtype=np.uint8)
    r = np.asarray(rough_l.resize(metal_l.size, Image.LANCZOS), dtype=np.uint8)
    rgba = np.stack([m, m, m, 255 - r], axis=-1)
    return Image.fromarray(rgba, "RGBA")


def substance(folder, prefix, name):
    d = os.path.join(SRC, folder)
    f = lambda kind: next(os.path.join(d, x) for x in os.listdir(d) if x.startswith(prefix) and x.endswith(f"_{kind}.png"))
    save(load(f("BaseColor"), "RGB"), f"{name}_BaseColor.png")
    save(load_rgb16_safe(f("Normal")), f"{name}_Normal.png")
    save(metal_smooth(load(f("Metallic"), "L"), load(f("Roughness"), "L")), f"{name}_MetallicSmoothness.png")


substance("texture/chest", "low chest", "T_TreasureChest")
substance("texture/gold", "alt", "T_TreasureGold")

sc = os.path.join(SRC, "Wall_Sconce_Textures_4k", "Wall_Sconce_Textures_4k")
save(load(os.path.join(sc, "Wall_Sconce_BaseColor_4k.png"), "RGB"), "T_WallSconce_BaseColor.png")
save(load(os.path.join(sc, "Wall_Sconce_Normal_4k.png"), "RGB"), "T_WallSconce_Normal.png")
save(metal_smooth(load(os.path.join(sc, "Wall_Sconce_Metallic_4k.png"), "L"),
                  load(os.path.join(sc, "Wall_Sconce_Roughness_4k.png"), "L")), "T_WallSconce_MetallicSmoothness.png")

# coin pile: glTF textures saved by build_treasure.py (metal = B, rough = G)
ct = os.path.join(HERE, "tex_coin")
save(load(os.path.join(ct, "coin_Base.png"), "RGB"), "T_CoinPile_BaseColor.png")
save(load(os.path.join(ct, "coin_Normal.png"), "RGB"), "T_CoinPile_Normal.png")
mr = load(os.path.join(ct, "coin_MetalRough.png"), "RGB")
_, g, b = mr.split()
save(metal_smooth(b, g), "T_CoinPile_MetallicSmoothness.png")
