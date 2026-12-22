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
// The two layers must be told apart at a glance (Valentin, 2026-12-22): the base layer, the one that harms, is pale,
// cold and faintly lit from within, with a marked surface; the high one is a neutral grey haze that keeps its body up to
// high_fade of its height and then thins out. Just over the base it is clearer (high_gap, m), so the surface stands out.
uniform float high_density = 0.17;
uniform float high_fade = 0.6;
uniform float high_gap = 1.2;
uniform vec3 base_albedo : source_color = vec3(0.9, 0.95, 1.0);
// Light the base layer gives off (per unit of its density, so thin mist glows less); stronger near its surface.
uniform vec3 glow_color : source_color = vec3(0.72, 0.88, 1.0);
uniform float glow = 0.1;
// Iridescent sheen (vault: grey, with iridescent edges where it is dense): only from this thickness (m), near the
// top of the layer and where its thickness changes (its edges). The body stays grey.
uniform float iridescence = 0.1;
uniform float iridescence_from = 1.0;
// It is seen from outside: it fades out within a few metres of the camera (set every frame by MiasmaFogView).
uniform vec3 camera_position = vec3(0.0);
uniform float iridescence_near = 4.0;
uniform float iridescence_far = 12.0;
uniform vec3 high_albedo : source_color = vec3(0.56, 0.54, 0.54);

// The wake the character leaves (Valentin, 2026-12-21: slight, ~1 m, closes right behind, does not protect): only
// visual. Recent positions (xyz) and how open the fog still is there (w, 1 = fully open, 0 = closed), set every
// frame by MiasmaFogView. The base layer thins around them, up to a bit over the character's head.
const int WAKE_POINTS = 8;
uniform vec4 wake[WAKE_POINTS];
uniform float wake_radius = 1.0;
uniform float wake_depth = 0.85;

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
	float hole = 0.0;
	for (int i = 0; i < WAKE_POINTS; i++) {
		vec4 w = wake[i];
		float d = distance(WORLD_POSITION.xz, w.xz);
		hole = max(hole, (1.0 - smoothstep(wake_radius * 0.4, wake_radius, d)) * w.w * (1.0 - smoothstep(w.y + 1.8, w.y + 2.6, y)));
	}
	base *= 1.0 - hole * wake_depth;

	float span = max(high - top, 0.01);
	float above = clamp((y - top) / span, 0.0, 1.0);
	float in_high = step(top, y) * (1.0 - smoothstep(high_fade, 1.0, above)) * smoothstep(0.3, 1.0, high - top);
	in_high *= mix(1.0, smoothstep(0.0, high_gap, y - top), present);
	float haze = high_density * in_high;

	float cell = 1.0 / grid_size;
	float tx = texture(thickness, uv + vec2(cell, 0.0)).r - texture(thickness, uv - vec2(cell, 0.0)).r;
	float tz = texture(thickness, uv + vec2(0.0, cell)).r - texture(thickness, uv - vec2(0.0, cell)).r;
	float edge = clamp(length(vec2(tx, tz)) * 0.8, 0.0, 1.0);
	float rim = max(1.0 - smoothstep(0.0, 0.35, abs(top - y)), edge);
	float seen = smoothstep(iridescence_near, iridescence_far, distance(WORLD_POSITION, camera_position));
	float dense = smoothstep(iridescence_from, iridescence_from + 1.0, t);
	float hue = fract(dot(WORLD_POSITION.xz, vec2(0.061, 0.043)) + y * 0.12 + TIME * 0.03);
	vec3 rainbow = 0.5 + 0.5 * cos(6.2831 * (hue + vec3(0.0, 0.33, 0.67)));

	DENSITY = base + haze;
	float surface = 1.0 - smoothstep(0.0, 0.6, abs(top - y));
	EMISSION = rainbow * iridescence * dense * rim * seen * in_base;
	EMISSION += glow_color * glow * base * mix(0.5, 1.0, surface);
	ALBEDO = mix(high_albedo, base_albedo, base / max(base + haze, 1e-4));
}
