# /// script
# requires-python = ">=3.11"
# dependencies = ["numpy>=1.26,<3", "pillow>=10,<13"]
# ///
"""Rebuild the close-up stone swatch from three registered Poly Haven maps."""

import argparse
from pathlib import Path

import numpy as np
from PIL import Image, PngImagePlugin

TILE_PIXELS = 1280
OVERLAP_PIXELS = 192
CROP_LEFT, CROP_TOP = 3350, 1700
OUTPUT_SIZE = 1024
LINEAR_TINT = (0.70, 0.76, 0.81)
ROUGHNESS_CENTER = 0.68
ROUGHNESS_VARIATION = 0.8
NORMAL_STRENGTH = 1.1


def source_crop(folder: Path, channel: str, mode: str) -> np.ndarray:
    extent = TILE_PIXELS + OVERLAP_PIXELS
    bounds = (CROP_LEFT, CROP_TOP, CROP_LEFT + extent, CROP_TOP + extent)
    path = folder / f"granite_tile_{channel}_8k.jpg"
    with Image.open(path) as image:
        if image.size != (8192, 8192):
            raise ValueError(f"Expected the registered 8192×8192 map at {path}")
        crop = image.crop(bounds).convert(mode)
    pixels = np.asarray(crop, dtype=np.float32) / 255.0
    return pixels.reshape(extent, extent, -1)


def wrap_axis(pixels: np.ndarray, axis: int) -> np.ndarray:
    # The extra strip continues from the last pixel across the repeat boundary.
    strips = np.moveaxis(pixels, axis, 0)
    tile = strips[:TILE_PIXELS].copy()
    t = np.linspace(0, 1, OVERLAP_PIXELS, dtype=np.float32)
    weight = (t * t * (3 - 2 * t))[:, None, None]
    tile[:OVERLAP_PIXELS] = (
        weight * tile[:OVERLAP_PIXELS] + (1 - weight) * strips[TILE_PIXELS:]
    )
    return np.moveaxis(tile, 0, axis)


def repeat_and_resize(pixels: np.ndarray) -> np.ndarray:
    seamless = wrap_axis(wrap_axis(pixels, axis=1), axis=0)
    padding = 8
    padded = np.pad(seamless, ((padding, padding), (padding, padding), (0, 0)), mode="wrap")
    bounds = (padding, padding, padding + TILE_PIXELS, padding + TILE_PIXELS)
    planes = [
        np.asarray(
            Image.fromarray(plane).resize(
                (OUTPUT_SIZE, OUTPUT_SIZE), Image.Resampling.LANCZOS, box=bounds
            )
        )
        for plane in np.moveaxis(padded, -1, 0)
    ]
    return np.stack(planes, axis=-1)


def srgb_to_linear(rgb: np.ndarray) -> np.ndarray:
    return np.where(rgb <= 0.04045, rgb / 12.92, ((rgb + 0.055) / 1.055) ** 2.4)


def linear_to_srgb(rgb: np.ndarray) -> np.ndarray:
    rgb = rgb.clip(0, 1)
    return np.where(rgb <= 0.0031308, rgb * 12.92, 1.055 * rgb ** (1 / 2.4) - 0.055)


def encode(pixels: np.ndarray) -> np.ndarray:
    return np.rint(pixels.clip(0, 1) * 255).astype(np.uint8)


def bake(source: Path, output: Path) -> None:
    output.mkdir(parents=True, exist_ok=True)

    diffuse = srgb_to_linear(source_crop(source, "diff", "RGB"))
    base_color = linear_to_srgb(repeat_and_resize(diffuse) * LINEAR_TINT)
    color_metadata = PngImagePlugin.PngInfo()
    color_metadata.add(b"sRGB", b"\x00")
    Image.fromarray(encode(base_color)).save(
        output / "HonedGranite_BaseColor.png", pnginfo=color_metadata
    )

    normal = repeat_and_resize(source_crop(source, "nor_gl", "RGB") * 2 - 1)
    normal[..., :2] *= NORMAL_STRENGTH
    normal /= np.linalg.norm(normal, axis=-1, keepdims=True)
    Image.fromarray(encode(normal * 0.5 + 0.5)).save(output / "HonedGranite_NormalGL.png")

    rough = repeat_and_resize(source_crop(source, "rough", "L"))[..., 0]
    rough = ROUGHNESS_CENTER + (rough - 136 / 255) * ROUGHNESS_VARIATION
    roughness = encode(rough)
    Image.fromarray(roughness).save(output / "HonedGranite_Roughness.png")

    # URP Lit Metallic workflow reads Smoothness from the map's alpha.
    metallic_smoothness = np.zeros((*roughness.shape, 4), dtype=np.uint8)
    metallic_smoothness[..., 3] = 255 - roughness
    Image.fromarray(metallic_smoothness).save(output / "HonedGranite_MetallicSmoothness.png")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("source", type=Path, help="Directory containing the three original 8K JPEGs")
    parser.add_argument("--output", type=Path, default=Path(__file__).resolve().parent)
    args = parser.parse_args()
    bake(args.source, args.output)
