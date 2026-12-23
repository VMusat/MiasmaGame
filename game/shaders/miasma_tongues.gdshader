// The tongues of the miasma: ribbons that lick out of its fronts and curl over its crests, the way it flows. Only
// visual, drawn by MiasmaTongues as one MultiMesh. INSTANCE_CUSTOM: age (0..1), seed, strength, how much the tip rises.
shader_type spatial;
render_mode blend_mix, depth_draw_never, cull_disabled, specular_disabled, diffuse_lambert_wrap;

uniform sampler2D flow_noise : filter_linear_mipmap, repeat_enable;
uniform sampler2D depth_texture : hint_depth_texture, filter_nearest, repeat_disable;
uniform vec3 veil_shade : source_color = vec3(0.42, 0.47, 0.56);
uniform vec3 veil_light : source_color = vec3(0.93, 0.96, 1.0);
uniform float veil_glow = 0.12;
uniform float veil_iridescence = 0.35;
uniform float tongue_opacity = 0.7;

varying vec4 own;

void vertex() {
	own = INSTANCE_CUSTOM;
	float u = VERTEX.x + 0.5, seed = own.y * 40.0;
	// Wide at the root, thin at the tip; it sways more the further out.
	float wide = mix(0.55, 1.0, smoothstep(1.0, 0.3, u));
	float sway = (sin(u * 4.5 - TIME * 1.7 + seed) * 0.35 + sin(u * 9.0 - TIME * 2.6 + seed * 1.7) * 0.12) * u;
	float across = VERTEX.z;
	VERTEX.z = across * wide + sway;
	float rise = u * u * own.w * (0.6 + 0.4 * sin(seed + TIME * 0.9));
	// Its cross-section is a gutter, not a plank.
	VERTEX.y = rise + sin(u * 6.0 - TIME * 2.2 + seed) * 0.12 * u + (0.25 - across * across) * 0.5 * wide;
	NORMAL = normalize(vec3(-u * own.w * 0.6, 1.0, across * 1.4));
}

void fragment() {
	float age = own.x, u = UV.x, across = abs(UV.y * 2.0 - 1.0);
	vec2 at = vec2(u * 0.36 - TIME * 0.07, UV.y * 0.26) + own.yy * vec2(3.7, 7.1);
	vec2 n = texture(flow_noise, at).rg * 0.85 + texture(flow_noise, at * 2.3).rg * 0.15;
	float body = n.r * 0.5 + n.g * 0.5;
	// It frays from the tip and the sides inwards, and more as it ages.
	body = clamp((body - 0.5) * 2.0 + 0.5, 0.0, 1.0);
	float left = (1.0 - u * u) * (1.0 - across * across) - 0.35 * age;
	float cover = smoothstep(0.0, 0.8, body * 0.9 + left * 1.2 - 0.95);
	float a = cover * own.z * smoothstep(0.0, 0.18, age) * (1.0 - smoothstep(0.55, 1.0, age)) * smoothstep(0.0, 0.35, u) * (1.0 - smoothstep(0.35, 1.0, across));
	a *= smoothstep(0.03, 0.4, abs(dot(NORMAL, VIEW))); // no hard lines on edge
	float raw = textureLod(depth_texture, SCREEN_UV, 0.0).r;
	vec4 behind = INV_PROJECTION_MATRIX * vec4(SCREEN_UV * 2.0 - 1.0, raw, 1.0);
	a *= smoothstep(0.0, 0.3, VERTEX.z - behind.z / behind.w) * smoothstep(1.0, 3.0, -VERTEX.z);
	vec3 tone = mix(veil_shade, veil_light, clamp(body * 0.75, 0.0, 1.0));
	vec3 rainbow = 0.5 + 0.5 * cos(6.2831 * (body * 1.8 + own.y + vec3(0.0, 0.33, 0.67)));
	float sheen = veil_iridescence * cover * (1.0 - cover) * 4.0 * smoothstep(3.0, 9.0, -VERTEX.z);
	ALBEDO = mix(tone, rainbow, sheen * 0.6);
	EMISSION = tone * veil_glow + rainbow * sheen * 0.12;
	ALPHA = clamp(a * tongue_opacity, 0.0, 1.0);
	ROUGHNESS = 1.0;
}
