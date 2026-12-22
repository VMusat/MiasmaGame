// Read: where the miasma will be (ForesightView.cs). A grid over the terrain lifted to the ground plus the thickness to
// come. Where it will arrive: a warm veil with a marked edge. Where it will go away: a calm green on the ground. Where
// it stays: only the line of its edge. The shapes come from textures of one texel per cell, as in the fog.
shader_type spatial;
render_mode unshaded, blend_mix, cull_disabled, depth_draw_never, fog_disabled, shadows_disabled;

uniform sampler2D ground_height : filter_linear, repeat_disable;
uniform sampler2D ahead : filter_linear, repeat_disable;
uniform sampler2D present : filter_linear, repeat_disable;
uniform float grid_size = 128.0;
uniform float strength = 0.0;
uniform vec3 reader = vec3(0.0);
uniform vec3 arrives : source_color = vec3(1.0, 0.62, 0.32);
uniform vec3 stays : source_color = vec3(0.8, 0.93, 1.0);
uniform vec3 leaves : source_color = vec3(0.45, 0.95, 0.7);
// Thickness (m) that counts as harmful.
const float HARM = 0.15;
varying vec2 place;

void vertex() {
	vec3 w = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	place = w.xz;
	vec2 uv = w.xz / grid_size;
	VERTEX.y = texture(ground_height, uv).r + max(texture(ahead, uv).r, 0.0) + 0.12;
}

void fragment() {
	vec2 uv = place / grid_size;
	float then = texture(ahead, uv).r;
	float now = texture(present, uv).r;
	float edge = 1.0 - smoothstep(0.8, 2.2, abs(then - HARM) / max(fwidth(then), 1e-4));
	float in_then = smoothstep(HARM * 0.6, HARM * 1.4, then);
	float in_now = smoothstep(HARM * 0.6, HARM * 1.4, now);
	float comes = max(in_then * (1.0 - in_now), smoothstep(0.35, 1.0, then - now) * 0.7);
	float goes = in_now * (1.0 - in_then);
	float wave = 0.7 + 0.3 * sin((place.x + place.y) * 1.6 - TIME * 9.0);
	vec3 color = mix(stays, arrives, comes);
	float alpha = edge * 0.9 + comes * 0.34 * wave;
	color = mix(color, leaves, goes * (1.0 - edge));
	alpha += goes * 0.28 * wave;
	// It is read around whoever reads, not the whole map.
	float far = distance(place, reader.xz);
	ALBEDO = color;
	ALPHA = clamp(alpha, 0.0, 1.0) * strength * (1.0 - smoothstep(24.0, 34.0, far));
}
