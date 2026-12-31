#!/usr/bin/env python3
"""Writes blank (fully transparent) PNG templates, one per kind of TinyLib art, at the size the game uses.

Run: python3 make_templates.py [output folder]   (default: the folder this script is in)
Standard library only. The sizes and where they come from are in README.md next to this script.
"""
import os
import struct
import sys
import zlib

# file name -> (width, height). Keep in step with the table in README.md.
TEMPLATES = {
    "item_16x16.png": (16, 16),             # CustomItemDefinition.Texture, seed bags, crops, grade stars
    "item_wide_32x16.png": (32, 16),        # the few wide game items
    "item_large_48x32.png": (48, 32),       # the largest game items
    "plant_stage_16x32.png": (16, 32),      # CustomPlantDefinition.GrowthTextures (crops)
    "tree_stage_32x64.png": (32, 64),       # GrowthTextures for trees
    "tree_trunk_32x64.png": (32, 64),       # TrunkTexture: same canvas as the stages that show it
    "tree_shadow_32x64.png": (32, 64),      # ShadowTexture: same canvas, black at partial alpha
    "machine_32x32.png": (32, 32),          # CustomMachineDefinition.Texture / AnimationTextures (cooking pot base)
    "animal_frame_16x16.png": (16, 16),     # CustomAnimalDefinition.AnimationTextures (one per frame)
}


def blank_png(width, height):
    """RGBA, every pixel (0, 0, 0, 0)."""
    def chunk(kind, data):
        body = kind + data
        return struct.pack(">I", len(data)) + body + struct.pack(">I", zlib.crc32(body) & 0xFFFFFFFF)

    rows = b"".join(b"\x00" + b"\x00" * (width * 4) for _ in range(height))  # filter byte 0 per row
    header = struct.pack(">IIBBBBB", width, height, 8, 6, 0, 0, 0)  # 8-bit RGBA
    return b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", header) + chunk(b"IDAT", zlib.compress(rows, 9)) + chunk(b"IEND", b"")


def main():
    out = sys.argv[1] if len(sys.argv) > 1 else os.path.dirname(os.path.abspath(__file__))
    os.makedirs(out, exist_ok=True)
    for name, (w, h) in TEMPLATES.items():
        data = blank_png(w, h)
        assert data[16:24] == struct.pack(">II", w, h), name  # self-check: the header says the size we asked for
        with open(os.path.join(out, name), "wb") as f:
            f.write(data)
        print(f"{name}  {w}x{h}")


if __name__ == "__main__":
    main()
