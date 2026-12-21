// The miasma as volumetric fog (Milestone 3; chosen in experiments/fog-volume/REPORT.md). Used by MiasmaFogView on one
// FogVolume box over the whole map; values set from the MiasmaLook resource. For each froxel the density is worked out from 2D textures, so the height is exact whatever the froxel size:
// - base layer: from the ground up to ground + thickness, with a soft top;
// - high ambient layer: from the base's top up to a lagged, smoothed height (only visual, never below the base).
// Cell (x, z) of the grid = texel (x, z); world x/z in metres = grid coordinates.
shader_type fog;

uniform sampler2D ground_height : filter_linear, repeat_disable;
uniform sampler2D thickness : filter_linear, repeat_disable;
uniform sampler2D high_top : filter_linear, repeat_disable;
uniform float grid_size = 128.0;

// Extinction per metre of the base layer: thin mist is see-through, deep miasma opaque.
uniform float base_density = 1.6;
uniform float thin_share = 0.35;
// Half-height of the soft top of the base layer (m).
uniform float soft_top = 0.2;
// The high layer is a faint haze, densest just over the base.
uniform float high_density = 0.06;
uniform vec3 base_albedo : source_color = vec3(0.74, 0.76, 0.8);
uniform vec3 high_albedo : source_color = vec3(0.6, 0.63, 0.68);

void fog() {
	vec2 uv = WORLD_POSITION.xz / grid_size;
	float y = WORLD_POSITION.y;
	float ground = texture(ground_height, uv).r;
	float t = texture(thickness, uv).r;
	float top = ground + t;
	float high = texture(high_top, uv).r;

	float present = smoothstep(0.02, 0.06, t);
	float in_base = (1.0 - smoothstep(top - soft_top, top + soft_top, y)) * step(ground - 0.3, y) * present;
	float base = base_density * mix(thin_share, 1.0, smoothstep(0.1, 1.5, t)) * in_base;

	float span = max(high - top, 0.01);
	float above = clamp((y - top) / span, 0.0, 1.0);
	float in_high = step(top, y) * step(y, high) * (1.0 - above) * smoothstep(0.3, 1.0, high - top);
	float haze = high_density * in_high;

	DENSITY = base + haze;
	ALBEDO = mix(high_albedo, base_albedo, base / max(base + haze, 1e-4));
}
