// Shared PointTrails cells, one additive MultiMesh instance a cell: the instance's columns are its corners, its colour the
// newer row's and its custom data the older row's (stored bytes, as the camera buffer holds them).
shader_type spatial;
render_mode unshaded, cull_disabled, depth_draw_never, blend_add, skip_vertex_transform, fog_disabled;

varying vec3 row_colour;

void vertex() {
    row_colour = VERTEX.x > 0.5 ? INSTANCE_CUSTOM.rgb : COLOR.rgb;
    VERTEX = (VIEW_MATRIX * vec4(MODEL_MATRIX[int(VERTEX.z)].xyz, 1.0)).xyz;
}

void fragment() {
    ALBEDO = row_colour;
    ALPHA = 1.0;
}
