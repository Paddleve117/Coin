"""Bake a periodic linear RG slope map for the pressed glass."""
from pathlib import Path

import numpy as np
from PIL import Image


def rounded_cells(size, period, rng):
    y, x = np.mgrid[:size, :size] * (period / size)
    ix, iy = x.astype(int), y.astype(int)
    sites = rng.uniform(0.14, 0.86, (period, period, 2))
    nearest = np.full((size, size), 3.0)
    second = nearest.copy()
    for dy in (-1, 0, 1):
        for dx in (-1, 0, 1):
            offset = sites[(iy + dy) % period, (ix + dx) % period]
            distance = np.hypot(ix + dx + offset[:, :, 0] - x,
                                iy + dy + offset[:, :, 1] - y)
            second = np.minimum(second, np.maximum(nearest, distance))
            nearest = np.minimum(nearest, distance)

    blend = np.maximum(0.19 - (second - nearest), 0.0) / 0.19
    rounded_distance = nearest - blend**2 * 0.0475
    return np.cos(np.minimum(rounded_distance, 1) * np.pi)


def main():
    size = 256
    rng = np.random.default_rng(569)
    height = rounded_cells(size, 12, rng) + 0.18 * rounded_cells(size, 31, rng)
    slopes = [(np.roll(height, -1, axis) - np.roll(height, 1, axis)) / 2
              for axis in (1, 0)]
    rgb = np.stack([0.5 + 2.3 * slope for slope in slopes] + [np.ones_like(height)], axis=-1)
    path = Path(__file__).resolve().parents[1] / "OrangePeelSlopes.png"
    Image.fromarray(np.rint(rgb.clip(0, 1) * 255).astype(np.uint8)).save(path)


if __name__ == "__main__":
    main()
