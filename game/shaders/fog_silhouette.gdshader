// The character's outline through the miasma (Milestone 3): drawn as a pass of the body's material, not fogged
// (fog_disabled), so it shows through the volumetric fog that would hide the body. Its strength (visibility) is set
// every frame by FogSilhouette from the metres of miasma between the camera and the character: 0 in clear air.
shader_type spatial;
render_mode unshaded, fog_disabled, blend_mix, depth_draw_never, cull_back, shadows_disabled;

uniform float visibility = 0.0;
uniform vec4 outline_color : source_color = vec4(0.78, 0.8, 0.86, 0.6);
// Rim sharpness: higher = thinner outline.
uniform float rim_power = 2.5;

void fragment() {
	if (visibility <= 0.001) {
		discard;
	}
	float rim = pow(1.0 - clamp(dot(NORMAL, VIEW), 0.0, 1.0), rim_power);
	ALBEDO = outline_color.rgb;
	ALPHA = visibility * outline_color.a * mix(0.15, 1.0, rim);
}
