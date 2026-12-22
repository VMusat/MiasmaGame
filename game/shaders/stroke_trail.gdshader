// The stroke of an ability as a ribbon of light lying on the miasma it touches (StrokeTrail.cs). Not fog: the fog is
// smoothed over several frames and would swallow a flash this short. UV.x = share of the stroke, UV.y = across it,
// UV2.x = piece it belongs to (0..1, random per piece), for when it breaks.
shader_type spatial;
render_mode unshaded, blend_add, cull_disabled, depth_draw_never, fog_disabled, shadows_disabled;

// 0 drawing, 1 struck, 2 struck nothing, 3 broken (not an ability).
uniform int state = 0;
// Real seconds in that state, and how long the blow takes to run.
uniform float age = 0.0;
uniform float run = 0.12;
uniform float strength = 1.0;
varying float piece;

void vertex() {
	piece = UV2.x;
	if (state == 3) {
		// Each piece goes its own way and falls.
		float a = piece * 40.0;
		VERTEX += vec3(cos(a), sin(a * 1.7) * 0.6 - age * 1.5, sin(a)) * age * (0.5 + piece);
	} else if (state == 2) {
		VERTEX.y += age * (0.3 + 0.7 * piece);
	}
}

void fragment() {
	// Pointed at both ends, like a slash and not like a tube.
	float taper = pow(clamp(4.0 * UV.x * (1.0 - UV.x), 0.0, 1.0), 0.45);
	float across = min(abs(UV.y * 2.0 - 1.0) / max(taper, 0.02), 1.0);
	float hue = fract(UV.x * 1.3 + TIME * 0.4);
	vec3 rainbow = 0.55 + 0.45 * cos(6.2831 * (hue + vec3(0.0, 0.33, 0.67)));
	float core = 1.0 - smoothstep(0.05, 0.16, across);
	float halo = pow(1.0 - across, 3.0);
	float ends = smoothstep(0.0, 0.04, UV.x) * smoothstep(0.0, 0.04, 1.0 - UV.x);
	vec3 drawn = (vec3(1.0) * core + rainbow * halo * 0.55) * mix(0.4, 1.0, ends);
	vec3 light = drawn;
	if (state == 1) {
		// The blow runs along it: white-hot at its head, gone behind.
		float head = age / run;
		float since = max(0.0, head - UV.x) * run;
		float hit = step(UV.x, head);
		float wide = pow(1.0 - across, 1.3);
		light = mix(drawn, (vec3(1.0) * wide * 1.6 + rainbow * wide * 0.8) * exp(-since * 11.0), hit);
	} else if (state == 2) {
		// It passes and comes undone in the air.
		float worn = smoothstep(0.0, 0.55, age);
		float grain = 0.5 + 0.5 * sin(UV.x * 90.0 + piece * 30.0) * sin(UV.x * 37.0 + UV.y * 9.0);
		light = vec3(0.6, 0.72, 0.85) * (core * 0.6 + halo * 0.5) * smoothstep(worn, worn + 0.25, grain + 0.25) * (1.0 - worn);
	} else if (state == 3) {
		light = vec3(1.0, 0.12, 0.08) * (core + halo * 0.8) * exp(-age * 4.5) * 1.4;
	}
	ALBEDO = light * strength;
	ALPHA = 1.0;
}
