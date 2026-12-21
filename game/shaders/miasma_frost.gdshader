// Frost left by the miasma (Milestone 3, first attempt; vault: "frost on the edges of leaves, branches and grass").
// Drawn as the next pass of the terrain, trunk, rock and log materials. Reads the global texture miasma_frost,
// updated by MiasmaFogView from AmbientLayer: R = how much frost (0..1), G = world height up to which it reaches.
// Cell (x, z) of the grid = texel (x, z). Without the miasma (no global texture set) it draws nothing.
shader_type spatial;
render_mode blend_mix, depth_draw_never, cull_back, specular_disabled;

global uniform sampler2D miasma_frost;
uniform float grid_size = 128.0;
uniform vec3 frost_color : source_color = vec3(0.86, 0.92, 1.0);
uniform float max_alpha = 0.45;
// How far (m) above the miasma's recent top the frost still creeps.
uniform float creep = 0.5;

varying vec3 world_pos;
varying vec3 world_normal;

void vertex() {
	world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	world_normal = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
}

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
	vec2 frost = texture(miasma_frost, world_pos.xz / grid_size).rg;
	float below = 1.0 - smoothstep(frost.g, frost.g + creep, world_pos.y);
	float amount = frost.r * below;
	if (amount < 0.01) {
		discard;
	}
	// Crystals: patchy, finer on top of the patches; it settles more on surfaces facing up.
	float crystals = smoothstep(0.35, 0.75, noise(world_pos.xz * 6.0 + world_pos.y * 3.0) * 0.6 + noise(world_pos.xz * 23.0 + world_pos.y * 9.0) * 0.4);
	float up = clamp(world_normal.y * 0.5 + 0.6, 0.3, 1.0);
	ALBEDO = frost_color;
	ROUGHNESS = 0.6;
	ALPHA = clamp(amount * mix(0.3, 1.0, crystals) * up, 0.0, 1.0) * max_alpha;
}
