// Grey silhouette of a mesh, drawn only where other geometry hides it (as a material's next pass).
// Compares the fragment's depth with the opaque scene's depth: drawn when something is clearly in front, so the
// character's own parts (the visor over the body) do not show it.
shader_type spatial;
render_mode unshaded, depth_draw_never, depth_test_disabled, cull_back, shadows_disabled;
// Not where the body itself is in sight (body.gdshader writes 1): an arm behind the chest is not hidden by anything.
stencil_mode read, compare_not_equal, 1;

uniform sampler2D depth_texture : hint_depth_texture, filter_nearest;
uniform vec4 silhouette_color : source_color = vec4(0.62, 0.64, 0.68, 0.55);
// Something must be at least this much nearer (m) to count as hiding the mesh.
uniform float min_gap = 0.25;

void fragment() {
	float depth = texture(depth_texture, SCREEN_UV).r;
	vec4 view = INV_PROJECTION_MATRIX * vec4(SCREEN_UV * 2.0 - 1.0, depth, 1.0);
	float scene_distance = -view.z / view.w;
	float own_distance = -VERTEX.z;
	if (own_distance - scene_distance < min_gap) {
		discard;
	}
	ALBEDO = silhouette_color.rgb;
	ALPHA = silhouette_color.a;
}
