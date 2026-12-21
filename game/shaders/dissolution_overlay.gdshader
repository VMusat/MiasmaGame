// The dissolution warning on screen (Milestone 3; provisional until the world's own warnings work): frost creeping
// in from the edges and the colour draining, both growing with the dissolution (amount 0..1). During the end (fade
// 0..1) the whole screen goes grey.
shader_type canvas_item;

uniform sampler2D screen : hint_screen_texture, filter_linear_mipmap;
uniform float amount = 0.0;
uniform float fade = 0.0;
uniform vec3 frost_color : source_color = vec3(0.85, 0.9, 0.97);
uniform vec3 end_color : source_color = vec3(0.55, 0.57, 0.6);

float hash(vec2 p) {
	return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453);
}

float noise(vec2 p) {
	vec2 i = floor(p);
	vec2 f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(mix(hash(i), hash(i + vec2(1.0, 0.0)), f.x), mix(hash(i + vec2(0.0, 1.0)), hash(i + vec2(1.0, 1.0)), f.x), f.y);
}

void fragment() {
	vec2 uv = SCREEN_UV;
	vec3 c = textureLod(screen, uv, 0.0).rgb;
	float r = length((uv - 0.5) * 2.0); // 0 in the centre, ~1.4 in the corners
	float reach = mix(1.55, 0.6, amount); // the frost creeps in as it grows
	float n = noise(uv * vec2(14.0, 8.0)) * 0.5 + noise(uv * 45.0) * 0.5;
	float edge = smoothstep(reach - 0.25, reach + 0.1, r + (n - 0.5) * 0.35) * step(0.001, amount);
	float grey = dot(c, vec3(0.299, 0.587, 0.114));
	vec3 drained = mix(c, vec3(grey), clamp(amount * 0.6 + edge * 0.6, 0.0, 1.0));
	vec3 frosted = mix(drained, frost_color, edge * 0.7);
	COLOR = vec4(mix(frosted, end_color, fade), 1.0);
}
