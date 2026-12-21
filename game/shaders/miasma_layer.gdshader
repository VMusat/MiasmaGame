// Provisional 3D view of the miasma (Milestone 2, until the volumetric fog of Milestone 3): a grid of vertices over
// the terrain lifted to ground + thickness, grey and translucent, more opaque and slightly violet where it is thick.
shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_never, cull_disabled, shadows_disabled;

// Per cell, one float each (Image.Format.Rf): what the miasma lies on, and its thickness. Cell (x, z) = texel (x, z).
uniform sampler2D ground_height : filter_linear, repeat_disable;
uniform sampler2D thickness : filter_linear, repeat_disable;
// Size of the grid in metres (cells of 1 m), to map the mesh's local position to texture coordinates.
uniform float grid_size = 128.0;
uniform vec4 mist_color : source_color = vec4(0.78, 0.8, 0.84, 1.0);
uniform vec4 heart_color : source_color = vec4(0.62, 0.52, 0.78, 1.0);
// Thickness (m) at which the layer is as opaque as it gets, and that opacity.
uniform float full_thickness = 1.5;
uniform float max_alpha = 0.75;

varying float layer_thickness;

void vertex() {
	vec2 uv = (VERTEX.xz + vec2(grid_size * 0.5)) / grid_size;
	float ground = textureLod(ground_height, uv, 0.0).r;
	layer_thickness = textureLod(thickness, uv, 0.0).r;
	// A few centimetres above the ground where there is none, so it hides under the terrain.
	VERTEX.y = ground + max(layer_thickness, 0.0) - (layer_thickness < 0.02 ? 0.1 : 0.0);
}

void fragment() {
	float t = clamp(layer_thickness / full_thickness, 0.0, 1.0);
	ALBEDO = mix(mist_color.rgb, heart_color.rgb, smoothstep(0.5, 1.0, t));
	ALPHA = max_alpha * smoothstep(0.0, 1.0, t) * step(0.02, layer_thickness);
}
