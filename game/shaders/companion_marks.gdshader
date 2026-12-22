// What the miasma leaves on a companion's body (Milestone 6), drawn as a pass over its material by CompanionLook:
// - frost while it dissolves: pale, matt patches from the feet up (it goes away as it recovers);
// - scars as it is assimilated (vault, "Cicatrices de miasma"): smooth skin with rainbow colours, like mother-of-pearl,
//   spreading in patches with a bright edge. They stay.
shader_type spatial;
render_mode blend_mix, depth_draw_never, cull_back;

uniform float frost : hint_range(0.0, 1.0) = 0.0;
uniform float scars : hint_range(0.0, 1.0) = 0.0;
// Fades the marks with the body when it is lost (0 = there, 1 = gone).
uniform float gone : hint_range(0.0, 1.0) = 0.0;
uniform float seed = 0.0;
uniform float body_height = 1.8;

varying vec3 local;

void vertex() {
	// Standing position (BodyMesh), so the marks stay in place on a moving arm.
	local = vec3(UV.x, UV.y - body_height * 0.5, UV2.x);
}

float hash(vec3 p) {
	return fract(sin(dot(p, vec3(127.1, 311.7, 74.7))) * 43758.5453);
}

float noise(vec3 p) {
	vec3 i = floor(p);
	vec3 f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	float a = mix(mix(hash(i), hash(i + vec3(1, 0, 0)), f.x), mix(hash(i + vec3(0, 1, 0)), hash(i + vec3(1, 1, 0)), f.x), f.y);
	float b = mix(mix(hash(i + vec3(0, 0, 1)), hash(i + vec3(1, 0, 1)), f.x), mix(hash(i + vec3(0, 1, 1)), hash(i + vec3(1, 1, 1)), f.x), f.y);
	return mix(a, b, f.z);
}

void fragment() {
	vec3 p = local + seed;
	// Patches: 0..1, spread so that every value of scars covers about that share of the body.
	float patches = smoothstep(0.2, 0.8, noise(p * 3.2) * 0.7 + noise(p * 8.0) * 0.3);
	float scar = scars <= 0.0 ? 0.0 : smoothstep(patches - 0.03, patches + 0.03, scars * 1.06);
	float rim = scars <= 0.0 ? 0.0 : (1.0 - smoothstep(0.0, 0.1, abs(scars * 1.06 - patches))) * step(scars, 0.999);

	float height = clamp(local.y / body_height + 0.5, 0.0, 1.0);
	float ice = smoothstep(height - 0.15, height + 0.15, frost * 1.3 - 0.15) * mix(0.35, 0.9, noise(p * 14.0));

	float facing = clamp(dot(NORMAL, VIEW), 0.0, 1.0);
	float hue = facing * 1.1 + local.y * 0.55 + patches * 0.6 + TIME * 0.05;
	vec3 rainbow = 0.5 + 0.5 * cos(6.2831 * (hue + vec3(0.0, 0.33, 0.67)));
	vec3 pearl = mix(vec3(0.86), rainbow, 0.6);

	ALBEDO = mix(vec3(0.86, 0.93, 1.0), pearl, scar);
	ROUGHNESS = mix(0.9, 0.12, scar);
	EMISSION = pearl * (0.12 * scar + 0.8 * rim);
	ALPHA = max(max(scar * 0.95, rim), ice * 0.8) * (1.0 - gone);
}
