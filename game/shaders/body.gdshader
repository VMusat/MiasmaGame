// The provisional bodies (Milestone 6, block B). The mesh brings its colours; the clothes (vertex alpha 1) are dyed with
// `tint`. It writes the stencil, so that the silhouette seen through trees is not drawn over the body's own arms.
shader_type spatial;
render_mode cull_back;
stencil_mode write, 1;

uniform vec4 tint : source_color = vec4(0.9, 0.5, 0.15, 1.0);
// Fades (dithered) between these distances from the camera, so that nobody hides the way. 0 = never.
uniform float fade_near = 0.0;
uniform float fade_far = 0.0;
// 1 = gone (a companion that is lost).
uniform float gone : hint_range(0.0, 1.0) = 0.0;

void fragment() {
	float shown = 1.0 - gone;
	if (fade_far > 0.0) {
		shown *= smoothstep(fade_near, fade_far, -VERTEX.z);
	}
	if (shown < 0.999 && fract(52.9829189 * fract(dot(floor(FRAGCOORD.xy), vec2(0.06711056, 0.00583715)))) >= shown) {
		discard;
	}
	vec3 dyed = pow(COLOR.rgb, vec3(2.2));
	ALBEDO = mix(dyed, dyed * tint.rgb, COLOR.a);
	ROUGHNESS = 0.95;
	SPECULAR = 0.2;
}
