"""Re-export the eight prop models from the adjacent Blender source (Blender 5.2)."""
from pathlib import Path

import bpy
from io_scene_fbx import export_fbx_bin as fbx
from mathutils import Matrix, Vector


def write_mesh_with_cylindrical_tangents(root, obj, scene_data, done):
    _, mesh, _ = scene_data.data_meshes[obj]
    side_chart = mesh.attributes.get("Cylindrical Side")
    if side_chart is None:
        return write_mesh(root, obj, scene_data, done)

    basis_transform = Matrix.Identity(3)
    if obj.use_bake_space_transform(scene_data):
        basis_transform = scene_data.settings.global_matrix_inv_transposed.to_3x3()
        basis_transform.normalize()

    # MikkTSpace sees one-sided chords at a UV split. Use the cylindrical chart's
    # analytic U direction so the two corners at the rear have the same basis.
    tangents = {}
    binormals = {}
    for face in mesh.polygons:
        if not side_chart.data[face.index].value:
            continue
        for loop_index in face.loop_indices:
            point = mesh.vertices[mesh.loops[loop_index].vertex_index].co
            normal = mesh.corner_normals[loop_index].vector
            tangent = Vector((point.y, -point.x, 0))
            tangent = (tangent - normal * tangent.dot(normal)).normalized()
            binormal = tangent.cross(normal).normalized()
            tangents[loop_index] = basis_transform @ tangent
            binormals[loop_index] = basis_transform @ binormal

    def write_cylindrical_array(element, name, values):
        vectors = {b"Tangents": tangents, b"Binormals": binormals}.get(name)
        if vectors is not None:
            directions = values.reshape(-1, 3)
            for index, vector in vectors.items():
                directions[index] = vector
        return write_float_array(element, name, values)

    fbx.elem_data_single_float64_array = write_cylindrical_array
    try:
        return write_mesh(root, obj, scene_data, done)
    finally:
        fbx.elem_data_single_float64_array = write_float_array


def relative_media_path(image, scene_data):
    _, relative = media_path(image, scene_data)
    return relative, relative


def portable_properties(element, name, *args, **kwargs):
    add_property = properties(element, name, *args, **kwargs)

    def add_portable_property(value_type, key, value, *args, **kwargs):
        if key == b"ApplicationNativeFile":
            value = "DisplayProps.blend"
        return add_property(value_type, key, value, *args, **kwargs)

    return add_portable_property


def export_all():
    source = Path(__file__).resolve().parent
    bpy.ops.wm.open_mainfile(filepath=str(source / "DisplayProps.blend"))
    fbx.fbx_data_mesh_elements = write_mesh_with_cylindrical_tangents
    fbx._gen_vid_path = relative_media_path
    fbx.elem_props_compound = portable_properties
    try:
        for scene in bpy.data.scenes:
            bpy.context.window.scene = scene
            bpy.ops.export_scene.fbx(
                filepath=str(source.parent / "Models" / f"{scene.name}.fbx"),
                object_types={"MESH"},
                axis_forward="-Z",
                axis_up="Y",
                apply_scale_options="FBX_SCALE_UNITS",
                bake_anim=False,
                mesh_smooth_type="OFF",
                use_tspace=True,
                bake_space_transform=True,
                path_mode="RELATIVE",
            )
    finally:
        fbx.fbx_data_mesh_elements = write_mesh
        fbx._gen_vid_path = media_path
        fbx.elem_props_compound = properties


write_mesh = fbx.fbx_data_mesh_elements
write_float_array = fbx.elem_data_single_float64_array
media_path = fbx._gen_vid_path
properties = fbx.elem_props_compound

if __name__ == "__main__":
    export_all()
