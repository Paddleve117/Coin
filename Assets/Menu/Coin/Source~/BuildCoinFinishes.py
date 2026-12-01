"""Generate the satin-field PBR textures for Coin 1, 5, 10 and 160."""

from dataclasses import dataclass
from pathlib import Path

import numpy as np
from PIL import Image


SIZE = 1024
COIN_DIRECTORY = Path(__file__).resolve().parent.parent


@dataclass(frozen=True)
class SatinProfile:
    roughness: float
    length: float
    width: float
    angle: float
    height: float
    grain_variation: float


PROFILES = {
    # Titanium is fine and diffuse. Aluminium shows the longest machining marks.
    1: SatinProfile(0.365, 3.2, 1.55, -27, 0.075, 0.006),
    5: SatinProfile(0.325, 7.4, 1.45, -34, 0.115, 0.007),
    10: SatinProfile(0.308, 5.3, 1.55, -44, 0.096, 0.008),
    160: SatinProfile(0.282, 4.4, 1.5, -38, 0.079, 0.006),
}


def render_maps(value, profile):
    rng = np.random.default_rng(56100 + value)
    frequency = np.fft.fftfreq(SIZE)
    fx, fy = np.meshgrid(frequency, frequency)

    def grain(length, width, angle=0):
        angle = np.deg2rad(angle)
        along = fx * np.cos(angle) + fy * np.sin(angle)
        across = fy * np.cos(angle) - fx * np.sin(angle)
        kernel = np.exp(-2 * np.pi**2 * ((length * along)**2 + (width * across)**2))
        texture = np.fft.ifft2(np.fft.fft2(rng.standard_normal(fx.shape)) * kernel).real
        return (texture - texture.mean()) / texture.std()

    marks = grain(profile.length, profile.width, profile.angle)
    height = 0.070 * grain(2.25, 1.65) + profile.height * marks
    height += 0.033 * grain(3.6, 1.5, profile.angle + 24)

    # Height is in texels and used only for the derivative. PNG row zero is at +V.
    du = 0.5 * (np.roll(height, -1, axis=1) - np.roll(height, 1, axis=1))
    dv = 0.5 * (np.roll(height, 1, axis=0) - np.roll(height, -1, axis=0))
    normals = np.stack((-du, -dv, np.ones_like(height)), axis=-1)
    normals /= np.linalg.norm(normals, axis=-1, keepdims=True)
    encoded = np.rint((0.5 + 0.5 * normals) * 255).astype(np.uint8)

    roughness = profile.roughness + 0.008 * grain(38, 29)
    roughness += 0.007 * grain(13, 7, profile.angle) + profile.grain_variation * marks
    roughness = np.clip(roughness, profile.roughness - 0.065, profile.roughness + 0.065)
    packed = np.full((SIZE, SIZE, 4), 255, dtype=np.uint8)
    packed[..., 3] = np.rint((1 - roughness) * 255).astype(np.uint8)
    return encoded, packed


def main():
    for value, profile in PROFILES.items():
        normals, packed = render_maps(value, profile)
        if value == 160:
            normal_path = COIN_DIRECTORY / "Coin Normal.png"
            packed_path = COIN_DIRECTORY / "Coin Metallic Smoothness.png"
        else:
            folder = COIN_DIRECTORY / f"Coin_{value}"
            normal_path = folder / f"Coin_{value}_Normal.png"
            packed_path = folder / f"Coin_{value}_MetallicSmoothness.png"
        Image.fromarray(normals).save(normal_path)
        Image.fromarray(packed).save(packed_path)


if __name__ == "__main__":
    main()
