"""Rebuild the Coin 20 satin-field textures. Requires NumPy and Pillow."""

from pathlib import Path

import numpy as np
from PIL import Image


SIZE = 1024
OUTPUT = Path(__file__).resolve().parent.parent


def filtered_grain(rng, along, across, angle_degrees=0):
    """Generate a repeatable grain with separate lengths along and across the tool marks."""
    frequency = np.fft.fftfreq(SIZE)
    fx, fy = np.meshgrid(frequency, frequency)
    angle = np.deg2rad(angle_degrees)
    tangent = fx * np.cos(angle) + fy * np.sin(angle)
    bitangent = -fx * np.sin(angle) + fy * np.cos(angle)
    kernel = np.exp(-2 * np.pi**2 * ((along * tangent) ** 2 + (across * bitangent) ** 2))
    grain = np.fft.ifft2(np.fft.fft2(rng.standard_normal((SIZE, SIZE))) * kernel).real
    return (grain - grain.mean()) / grain.std()


def main():
    rng = np.random.default_rng(56120)
    fine = filtered_grain(rng, 2.2, 1.55)
    short_marks = filtered_grain(rng, 4.8, 1.35, -39)
    crossing_marks = filtered_grain(rng, 4.2, 1.4, -12)
    mottling = filtered_grain(rng, 46, 35)
    variation = filtered_grain(rng, 11, 7, -33)

    # Height is expressed in texels for slope calculation. It never displaces the model.
    satin_height = 0.08 * fine + 0.095 * short_marks + 0.04 * crossing_marks
    slope_u = (np.roll(satin_height, -1, axis=1) - np.roll(satin_height, 1, axis=1)) / 2
    slope_v = (np.roll(satin_height, 1, axis=0) - np.roll(satin_height, -1, axis=0)) / 2
    normal = np.stack((-slope_u, -slope_v, np.ones_like(satin_height)), axis=-1)
    normal /= np.linalg.norm(normal, axis=-1, keepdims=True)
    Image.fromarray(np.rint((normal * 0.5 + 0.5) * 255).astype(np.uint8)).save(
        OUTPUT / "Coin_20_Normal.png"
    )

    roughness = np.clip(0.30 + 0.009 * mottling + 0.008 * variation + 0.006 * short_marks,
                        0.24, 0.37)
    metallic_smoothness = np.full((SIZE, SIZE, 4), 255, dtype=np.uint8)
    metallic_smoothness[..., 3] = np.rint((1 - roughness) * 255).astype(np.uint8)
    Image.fromarray(metallic_smoothness).save(OUTPUT / "Coin_20_MetallicSmoothness.png")


if __name__ == "__main__":
    main()
