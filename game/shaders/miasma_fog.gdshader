// The miasma as volumetric fog (Milestone 3; chosen in experiments/fog-volume/REPORT.md). Used by MiasmaFogView on one
// FogVolume box over the whole map; values set from the MiasmaLook resource. For each froxel the density is worked out from 2D textures, so the height is exact whatever the froxel size:
// - base layer: from the ground up to ground + thickness, with a soft top;
// - high ambient layer: from the base's top up to a lagged, smoothed height (only visual, never below the base).
// Cell (x, z) of the grid = texel (x, z); world x/z in metres = grid coordinates.
shader_type fog;

#include "res://shaders/miasma_flow.gdshaderinc"

uniform sampler2D ground_height : filter_linear, repeat_disable;
uniform sampler2D thickness : filter_linear, repeat_disable;
uniform sampler2D high_top : filter_linear, repeat_disable;

// Extinction per metre of the base layer: thin mist is see-through, deep miasma opaque.
uniform float base_density = 1.6;
uniform float thin_share = 0.35;
// How far (m) under the surface of the veils the fog starts.
uniform float veil_depth = 0.35;
// Half-height of the soft top of the base layer (m).
uniform float soft_top = 0.2;
// The two layers must be told apart at a glance (Valentin, 2026-12-22): the base layer, the one that harms, is pale,
// cold and faintly lit from within, with a marked surface; the high one is a neutral grey haze that keeps its body up to
// high_fade of its height and then thins out. Just over the base it is clearer (high_gap, m), so the surface stands out.
uniform float high_density = 0.17;
uniform float high_fade = 0.6;
uniform float high_gap = 1.2;
// The haze gathers in long banks that drift one over another, with clearer air between them.
uniform float high_banks = 0.8;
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

// The tears of the last Cuts in the high haze (MiasmaTears.cs): start and end on the map; how far along the blow has
// run (0..1), half width (m), height up to which it is open (m), age (s). Half width 0 = none. They never thin the
// base layer: that one is moved by the simulation, and what looks clear must be clear.
const int TEARS = 4;
uniform vec4 tear_line[TEARS];
uniform vec4 tear_state[TEARS];
uniform float tear_ragged = 1.1;
uniform float tear_shine = 0.5;
uniform float tear_shreds = 0.7;

// Concentrating (0..1): the harmful layer lights up and the haze steps back, so the danger reads at a glance.
uniform float focus = 0.0;
uniform float focus_glow = 3.0;
uniform float focus_haze = 0.7;

// Cheap smooth noise, about -1..1.
float ripple(vec3 p) {
	return (sin(p.x * 1.7 + 1.9 * sin(p.y * 0.9 + p.z * 0.6)) + sin(p.z * 2.1 + 1.6 * sin(p.x * 0.8 - p.y * 1.3)) + sin(p.y * 1.4 + p.x * 0.5 + p.z * 0.9)) * 0.333;
}

void fog() {
	vec2 uv = WORLD_POSITION.xz / grid_size;
	float y = WORLD_POSITION.y;
	float ground = texture(ground_height, uv).r;
	// The fog fills the veils from inside: it starts a little under them.
	float high = texture(high_top, uv).r;
	// Most cells are under the ground or in clear air: they cost next to nothing
	// (a fog shader may not return early).
	DENSITY = 0.0;
	if (y > ground - 0.4 && y < max(high, ground + texture(thickness, uv).r + 3.0)) {
		float t = 0.0;
		vec2 from = ragged(WORLD_POSITION.xz, TIME) / grid_size;
		// Never on top of a wall because there is miasma at its foot.
		t = ground - texture(ground_height, from).r > 1.2 ? texture(thickness, uv).r : texture(thickness, from).r;
		t = max(t - veil_depth, 0.0);
		// It swells with its veils (miasma_veils.gdshader).
		float top = ground + max(t + swell(WORLD_POSITION.xz, miasma_state(WORLD_POSITION.xz), TIME), 0.0);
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
		float haze = 0.0;
		if (in_high > 0.01) {
			float layer = (y - ground) * 0.32 + carried_noise(WORLD_POSITION.xz, vec2(0.25, 0.1), 0.011, TIME, 24.0).r * 5.0;
			float bank = 0.5 + 0.5 * sin(layer * 2.2);
			float patches = carried_noise(WORLD_POSITION.xz + vec2(y * 1.7, -y * 1.1), vec2(0.5, 0.2), 0.022, TIME, 14.0).r;
			float banks = smoothstep(0.25, 0.8, bank * 0.55 + patches * 0.6) * 1.9;
			haze = high_density * in_high * mix(1.0, banks, high_banks);
		}

		float torn = 0.0;
		float lip = 0.0;
		float shreds = 0.0;
		for (int i = 0; i < TEARS; i++) {
			vec4 s = tear_state[i];
			if (s.y <= 0.0) {
				continue;
			}
			vec4 l = tear_line[i];
			vec2 way = (l.zw - l.xy) * s.x;
			vec2 to_here = WORLD_POSITION.xz - l.xy;
			float along = clamp(dot(to_here, way) / max(dot(way, way), 1e-3), 0.0, 1.0);
			float d = distance(to_here, way * along);
			if (d > s.y + 9.0) {
				continue;
			}
			// Ragged edges that keep trembling; wider towards the top, like cloth torn open.
			float rough = ripple(vec3(WORLD_POSITION.x, y * 0.8 - s.w * 0.7, WORLD_POSITION.z) * 0.9);
			float half_width = s.y * (0.75 + 0.03 * clamp(y - ground, 0.0, 12.0)) + rough * tear_ragged;
			float below = 1.0 - smoothstep(s.z - 2.5, s.z, y + rough);
			float open = (1.0 - smoothstep(half_width - 0.5, half_width + 0.5, d)) * below;
			torn = max(torn, open);
			// Its lips shine as it is torn, then a trace of it is left while it stays open.
			float fresh = exp(-s.w * 1.6);
			lip = max(lip, (1.0 - smoothstep(0.0, 0.9, abs(d - half_width - 0.3))) * below * (fresh + 0.12));
			// Shreds thrown aside by the blow: they fly out, slow down and thin away.
			float flown = half_width + 5.0 * (1.0 - exp(-s.w * 2.2));
			float wisps = smoothstep(0.15, 0.6, ripple(vec3(WORLD_POSITION.x, y * 0.5, WORLD_POSITION.z) * 1.9 + s.w * 0.4));
			shreds = max(shreds, (1.0 - smoothstep(0.0, 1.6, abs(d - flown))) * wisps * exp(-s.w * 1.3) * below);
		}
		haze *= (1.0 - torn) * (1.0 - focus * focus_haze);
		float lit = min(in_high * 2.0, 1.0);
		haze += shreds * tear_shreds * lit;

		float cell = 1.0 / grid_size;
		float tx = texture(thickness, uv + vec2(cell, 0.0)).r - texture(thickness, uv - vec2(cell, 0.0)).r;
		float tz = texture(thickness, uv + vec2(0.0, cell)).r - texture(thickness, uv - vec2(0.0, cell)).r;
		float edge = clamp(length(vec2(tx, tz)) * 0.8, 0.0, 1.0);
		float rim = max(1.0 - smoothstep(0.0, 0.35, abs(top - y)), edge);
		float seen = smoothstep(iridescence_near, iridescence_far, distance(WORLD_POSITION, camera_position));
		// Uneven inside too.
		if (base > 0.0) base *= 0.65 + 0.7 * carried_noise(WORLD_POSITION.xz + vec2(y * 0.9, -y * 0.6), miasma_state(WORLD_POSITION.xz).yz, 0.07, TIME, 4.0).r;
		float dense = smoothstep(iridescence_from, iridescence_from + 1.0, t);
		float hue = fract(dot(WORLD_POSITION.xz, vec2(0.061, 0.043)) + y * 0.12 + TIME * 0.03);
		vec3 rainbow = 0.5 + 0.5 * cos(6.2831 * (hue + vec3(0.0, 0.33, 0.67)));

		DENSITY = base + haze;
		float surface = 1.0 - smoothstep(0.0, 0.6, abs(top - y));
		EMISSION = rainbow * iridescence * dense * rim * seen * in_base;
		EMISSION += glow_color * glow * mix(1.0, focus_glow, focus) * base * mix(0.5, 1.0, surface);
		EMISSION += (rainbow * 0.6 + glow_color * 0.4) * lip * lit * tear_shine * 0.25;
		ALBEDO = mix(high_albedo, base_albedo, base / max(base + haze, 1e-4));
	}
}
