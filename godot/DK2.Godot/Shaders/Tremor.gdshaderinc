// The shaking inside a Tremor (TremorField): the offset DK2's second lattice adds at a point of the world, blended from the
// eight lattice points around it (0x0058F030). A texel is a point's offset, east, south and down; the bounds are the first
// and last half-tile column and row that shake, the last before the first when nothing does. Godot's
// world has DK2's x and y as x and z.
global uniform sampler2D dk2_tremor_field;
global uniform ivec4 dk2_tremor_bounds;

vec3 dk2_tremor_point(ivec2 at, int level) {
    if (level < 1 || level > 3 || any(lessThan(at, dk2_tremor_bounds.xy)) || any(greaterThan(at, dk2_tremor_bounds.zw))) return vec3(0.0);
    return texelFetch(dk2_tremor_field, ivec2(at.x + 2, (at.y + 2) * 3 + level - 1), 0).xyz;
}

vec3 dk2_tremor(vec3 world) {
    if (dk2_tremor_bounds.z < dk2_tremor_bounds.x) return vec3(0.0);
    vec3 grid = vec3(2.0 * world.x, 2.0 * world.z, 5.0 - 2.0 * world.y);
    ivec3 cell = ivec3(floor(grid));
    if (cell.z < 0 || cell.z > 3) return vec3(0.0);
    vec3 part = grid - vec3(cell);
    vec3 sum = vec3(0.0);
    for (int i = 0; i < 4; i++) {
        ivec2 corner = ivec2(i & 1, i >> 1);
        vec2 share = mix(1.0 - part.xy, part.xy, vec2(corner));
        sum += share.x * share.y * mix(dk2_tremor_point(cell.xy + corner, cell.z), dk2_tremor_point(cell.xy + corner, cell.z + 1), part.z);
    }
    return vec3(sum.x, -sum.z, sum.y);
}
