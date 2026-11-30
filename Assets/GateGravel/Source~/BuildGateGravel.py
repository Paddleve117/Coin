"""Generate the Gate Gravel Blender source, FBX and two Unity texture maps.

Run in Blender with the asset directory after --. The Blender file packs both
maps for editing and includes this script as a text block.
"""

from pathlib import Path
import math
import sys

import bpy
import numpy as np


SIZE = 512
# X and Z in the tabletop's local space, in order around the marked area.
CORNERS = np.array([[-5.1627, -5.0122], [-3.0824, -5.2906],
                    [-3.0592, -3.0832], [-5.3676, -2.7742]])
CENTER = np.array([-4.21, -4.04])
# Leave enough matching color around the last grain to survive mip filtering.
PADDING = 0.03
GROUND_RGB = np.array([187.0, 146.0, 91.0])


def smoothstep(low, high, values):
    t = np.clip((values - low) / (high - low), 0, 1)
    return t * t * (3 - 2 * t)


def srgb_to_linear(rgb):
    return np.where(rgb <= 0.04045, rgb / 12.92, ((rgb + 0.055) / 1.055) ** 2.4)


def linear_to_srgb(rgb):
    return np.where(rgb <= 0.0031308, rgb * 12.92, 1.055 * rgb ** (1 / 2.4) - 0.055)


def gravel_maps(uv_min, span):
    rng = np.random.default_rng(564)
    xs, zs = [(np.arange(SIZE) + 0.5) / SIZE * axis_span + origin
              for axis_span, origin in zip(span, uv_min)]
    x, z = np.meshgrid(xs, zs)
    height = np.zeros_like(x)
    pigment = np.zeros_like(x)
    warmth = np.zeros_like(x)
    for count, radius_range, lift_range, pigment_range in (
        (3450, (0.009, 0.028), (0.0019, 0.0067), (-0.16, 0.19)),
        (760, (0.022, 0.054), (0.0042, 0.015), (-0.25, 0.27)),
        (125, (0.045, 0.083), (0.008, 0.025), (-0.28, 0.32)),
    ):
        for _ in range(count):
            cx, cz = rng.uniform(uv_min, uv_min + span)
            radius = rng.uniform(*radius_range)
            aspect = rng.uniform(0.55, 1)
            angle, phase = rng.uniform(0, math.tau, size=2)
            lift = rng.uniform(*lift_range)
            color = rng.uniform(*pigment_range)
            temperature = rng.uniform(-0.06, 0.08)
            extent = radius * 1.19
            ix = slice(*np.searchsorted(xs, [cx - extent, cx + extent]))
            iz = slice(*np.searchsorted(zs, [cz - extent, cz + extent]))
            dx = x[iz, ix] - cx
            dz = z[iz, ix] - cz
            u = (dx * math.cos(angle) + dz * math.sin(angle)) / radius
            v = (-dx * math.sin(angle) + dz * math.cos(angle)) / (radius * aspect)
            theta = np.arctan2(v, u)
            outline = 1 + .11 * np.cos(3 * theta + phase) + .07 * np.cos(5 * theta - phase)
            distance = np.hypot(u, v) / outline
            shape = np.sqrt(np.clip(1 - distance ** 2, 0, 1))
            coverage = 1 - smoothstep(.72, 1, distance)
            surface = lift * shape * (1 + .19 * u - .12 * v)
            exposed = surface > height[iz, ix]
            height[iz, ix] = np.maximum(height[iz, ix], surface)
            pigment[iz, ix] = np.where(exposed, color * coverage, pigment[iz, ix])
            warmth[iz, ix] = np.where(exposed, temperature * coverage, warmth[iz, ix])

    edge = np.full_like(x, np.inf)
    for a, b in zip(CORNERS, np.roll(CORNERS, -1, axis=0)):
        vector = b - a
        distance = (vector[0] * (z - a[1]) - vector[1] * (x - a[0])) / np.linalg.norm(vector)
        edge = np.minimum(edge, distance)
    irregularity = .045 * np.sin(16 * x + 2 * np.cos(11 * z)) * np.sin(13 * z - 5 * x)
    # Feather staggered deposits so the gravel thins into the existing ground.
    shoulders = np.hypot((x + 4.38) / .89, (z + 3.81) / .82)
    center = np.hypot((x + 4.13) / .88, (z + 4.25) / 1.02)
    spill = np.hypot((x + 4.53) / .68, (z + 4.55) / .72)
    deposit = np.minimum(np.minimum(shoulders, center), spill) + 1.5 * irregularity
    weight = smoothstep(.09, .38, edge + irregularity) * (1 - smoothstep(.48, 1.20, deposit))
    relief = height * weight
    dz, dx = np.gradient(relief, span[1] / SIZE, span[0] / SIZE)
    normal = np.stack((-dx, -dz, np.ones_like(dx)), axis=-1)
    normal /= np.linalg.norm(normal, axis=-1, keepdims=True)
    ground = srgb_to_linear(GROUND_RGB / 255)
    organic = .014 * np.sin(19 * x + 15 * z) * np.cos(13 * z - 15 * x) * np.sin(6 * x)
    chroma = warmth[..., None] * np.array([.28, .07, -.58])
    albedo = ground * (1 + weight[..., None] * ((pigment + organic)[..., None] + chroma))
    return albedo, normal * .5 + .5


def packed_image(name, values, path, data=False):
    image = bpy.data.images.new(name, width=SIZE, height=SIZE, alpha=False)
    image.colorspace_settings.name = 'Non-Color' if data else 'sRGB'
    pixels = np.ones((SIZE, SIZE, 4), dtype=np.float32)
    pixels[:, :, :3] = values if data else linear_to_srgb(values)
    image.pixels.foreach_set(pixels.ravel())
    image.filepath_raw = str(path)
    image.file_format = 'PNG'
    image.save()
    image.pack()
    image.filepath = '//' + path.name
    return image


def main(destination):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    uv_min = CORNERS.min(axis=0) - PADDING
    span = CORNERS.max(axis=0) + PADDING - uv_min
    albedo, normal = gravel_maps(uv_min, span)
    base_image = packed_image("Gate Gravel Base Color", albedo, destination / "GateGravel_BaseColor.png")
    normal_image = packed_image("Gate Gravel Normal", normal, destination / "GateGravel_Normal.png", data=True)

    mesh = bpy.data.meshes.new("GateGravelPatch")
    # Export axes and Unity axis baking map this ground plane from XY to XZ.
    mesh.from_pydata([(x, z, 0) for x, z in CORNERS - CENTER], [], [(0, 1, 2, 3)])
    mesh.update()
    uv = mesh.uv_layers.new(name="Ground XZ")
    for loop in mesh.loops:
        uv.data[loop.index].uv = (CORNERS[loop.vertex_index] - uv_min) / span

    patch = bpy.data.objects.new("GateGravelPatch", mesh)
    bpy.context.collection.objects.link(patch)
    patch.select_set(True)
    bpy.context.view_layer.objects.active = patch

    material = bpy.data.materials.new("Gate Gravel")
    material.diffuse_color = (*srgb_to_linear(GROUND_RGB / 255), 1)
    material.use_nodes = True
    nodes = material.node_tree.nodes
    links = material.node_tree.links
    surface = nodes.get("Principled BSDF")
    surface.inputs["Roughness"].default_value = .84
    base_texture = nodes.new("ShaderNodeTexImage")
    base_texture.image = base_image
    base_texture.location = (-530, 260)
    normal_texture = nodes.new("ShaderNodeTexImage")
    normal_texture.image = normal_image
    normal_texture.location = (-530, -80)
    normal_node = nodes.new("ShaderNodeNormalMap")
    normal_node.location = (-235, -80)
    links.new(base_texture.outputs["Color"], surface.inputs["Base Color"])
    links.new(normal_texture.outputs["Color"], normal_node.inputs["Color"])
    links.new(normal_node.outputs["Normal"], surface.inputs["Normal"])
    patch.data.materials.append(material)
    bpy.data.texts.load(str(Path(__file__).resolve()))
    bpy.context.scene.unit_settings.system = 'METRIC'
    bpy.context.preferences.filepaths.save_version = 0
    bpy.ops.wm.save_as_mainfile(filepath=str(destination / "Source~" / "GateGravel.blend"), compress=True)
    bpy.ops.export_scene.fbx(filepath=str(destination / "GateGravelPatch.fbx"),
                             use_selection=True, object_types={'MESH'},
                             axis_forward='-Z', axis_up='Y', apply_unit_scale=True,
                             apply_scale_options='FBX_SCALE_UNITS', bake_space_transform=True,
                             bake_anim=False, use_triangles=True)


if __name__ == "__main__":
    main(Path(sys.argv[sys.argv.index("--") + 1]).resolve())
