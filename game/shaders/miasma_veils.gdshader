// The veils of the harmful miasma: a stack of thin sheets, one inside another, that follow its surface. Each has its own
// opacity, tone and holes, so one sees layers, folds and threads that the volumetric fog (cells of half a metre) cannot
// draw. The holes grow towards the outer sheets, which are only wisps. Drawn by MiasmaVeils as one MultiMesh;
// INSTANCE_CUSTOM.x = which sheet, 0 = innermost, 1 = outermost.
shader_type spatial;
render_mode blend_mix, depth_draw_never, cull_disabled, specular_disabled, diffuse_lambert_wrap;

#include "res://shaders/miasma_flow.gdshaderinc"

uniform sampler2D ground_height : filter_linear, repeat_disable;
uniform sampler2D depth_texture : hint_depth_texture, filter_nearest, repeat_disable;
uniform float veil_opacity = 0.6;
// Tones: the folds and the inner sheets, and the crests and the outer ones.
uniform vec3 veil_shade : source_color = vec3(0.42, 0.47, 0.56);
uniform vec3 veil_light : source_color = vec3(0.93, 0.96, 1.0);
uniform float veil_glow = 0.12;
// Colour along the torn edges of the sheets, where the miasma is deep.
uniform float veil_iridescence = 0.35;
uniform vec3 walker = vec3(0.0);
uniform float focus = 0.0;
// The volumetric fog ends at fog_length metres from the camera. From a little before, the innermost sheet closes and
// becomes the body of the miasma, so that it is seen from afar (Milestone 8: a pass is read from a height).
uniform float fog_length = 64.0;
uniform float far_body = 1.0;
// The tongues that go for people (HarmfulTongueView): from (xy) and to (zw) on the map, and how lit each is.
uniform vec4 claw[2];
uniform float claw_glow[2];

varying float sheet;
varying vec3 state;
varying vec3 world;
varying float on_stone;
varying vec3 slope;
varying float upright;

float claws(vec2 xz) {
	float lit = 0.0;
	for (int i = 0; i < 2; i++) {
		vec2 from = claw[i].xy, along = claw[i].zw - from;
		float t = clamp(dot(xz - from, along) / max(dot(along, along), 0.01), 0.0, 1.0);
		lit = max(lit, claw_glow[i] * smoothstep(2.2, 0.3, distance(xz, from + along * t)));
	}
	return lit;
}

// The ground with its obstacles; beside a pillar or a wall, the ground at its foot, so the sheets end against the stone
// instead of climbing it like cloth.
float foot(vec2 xz) {
	float here = textureLod(ground_height, xz / grid_size, 0.0).r, low = here;
	for (int i = 0; i < 4; i++) {
		vec2 side = vec2(i < 2 ? 1.6 : 0.0, i < 2 ? 0.0 : 1.6) * (i % 2 == 0 ? 1.0 : -1.0);
		low = min(low, textureLod(ground_height, (xz + side) / grid_size, 0.0).r);
	}
	return mix(here, low, smoothstep(1.2, 1.8, here - low));
}

float height_of(vec2 xz, float k, float time) {
	vec2 from = ragged(xz + k * 3.0, time) - k * 3.0;
	vec3 s = miasma_state(from);
	s.x = smooth_thickness(from);
	// The inner sheets stand back from the edge: at a front they are seen one behind another.
	float own = max(s.x - (1.0 - k) * 0.55, 0.0) * mix(0.45, 1.0, k);
	// Each sheet swells at its own moment.
	return own + swell(xz + k * 7.0, s, time + k * 1.7) * mix(0.6, 1.25, k) + k * k * 0.3 * smoothstep(0.1, 0.8, s.x);
}

void vertex() {
	sheet = INSTANCE_CUSTOM.x;
	world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	vec2 xz = world.xz;
	state = miasma_state(ragged(xz + sheet * 3.0, TIME) - sheet * 3.0);
	float h = height_of(xz, sheet, TIME);
	float low = foot(xz);
	on_stone = smoothstep(0.4, 1.0, textureLod(ground_height, xz / grid_size, 0.0).r - low);
	world.y = low + h;
	VERTEX.y = world.y;
	float east = height_of(xz + vec2(0.7, 0.0), sheet, TIME) + foot(xz + vec2(0.7, 0.0));
	float south = height_of(xz + vec2(0.0, 0.7), sheet, TIME) + foot(xz + vec2(0.0, 0.7));
	vec3 real = normalize(vec3(world.y - east, 0.7, world.y - south));
	upright = 1.0 - smoothstep(0.12, 0.45, real.y);
	slope = (VIEW_MATRIX * vec4(real, 0.0)).xyz;
	// Softer than the real slope: on a steep front the triangles would show as facets.
	NORMAL = normalize(vec3(world.y - east, 1.6, world.y - south));
}

void fragment() {
	float t = state.x;
	if (t < 0.04) {
		discard;
	}
	vec2 v = state.yz;
	float speed = length(v);
	vec2 way = speed > 0.05 ? v / speed : vec2(0.8, 0.6);
	// On the steep fronts the height moves the pattern too, so it does not stretch into curtains.
	vec2 at = world.xz + vec2(0.62, -0.45) * world.y + sheet * vec2(13.0, 5.0);
	vec2 drift = v + way * 0.15;
	// Drawn out along the flow: the faster, the longer the threads.
	float stretch = 0.8 + min(speed, 3.0) * 0.7;
	vec2 n = vec2(0.0);
	for (int i = -1; i <= 1; i++) {
		n += carried_noise(at + way * stretch * float(i), drift, 0.075, TIME, 3.2);
	}
	n /= 3.0;
	float fine = carried_noise(at, drift, 0.2, TIME, 1.9).r;
	float body = clamp((n.r * 0.6 + n.g * 0.25 + fine * 0.15 - 0.5) * 1.9 + 0.5, 0.0, 1.0);
	// The outer the sheet, the less of it is left.
	float cut = mix(0.2, 0.52, sheet);
	float cover = smoothstep(cut, cut + 0.32, body);
	float edge = cover * (1.0 - cover) * 4.0;

	float deep = smoothstep(0.08, 1.2, t);
	float a = cover * mix(0.95, 0.6, sheet) * veil_opacity * mix(0.25, 1.0, deep);

	// It does not cut the ground, the trees or the bodies with a line.
	float raw = textureLod(depth_texture, SCREEN_UV, 0.0).r;
	vec4 behind = INV_PROJECTION_MATRIX * vec4(SCREEN_UV * 2.0 - 1.0, raw, 1.0);
	float gap = VERTEX.z - behind.z / behind.w;
	a *= smoothstep(0.0, 0.7, gap);
	// Nor the camera, nor whoever walks inside.
	a *= smoothstep(0.6, 3.0, -VERTEX.z);
	a *= mix(0.25, 1.0, smoothstep(0.7, 2.2, distance(world.xz, walker.xz)));
	// Seen on edge a sheet would be a hard line.
	a *= smoothstep(0.05, 0.5, abs(dot(normalize(slope), VIEW)));
	vec2 border = min(world.xz, vec2(grid_size) - world.xz);
	a *= smoothstep(0.5, 4.0, min(border.x, border.y));

	float afar = far_body * smoothstep(fog_length * 0.6, fog_length * 0.95, -VERTEX.z);
	float solid = afar * (1.0 - smoothstep(0.0, 0.34, sheet)) * smoothstep(0.05, 0.6, t);
	a = max(a, solid * smoothstep(0.0, 0.7, gap) * smoothstep(0.5, 4.0, min(border.x, border.y)));

	a *= (1.0 - on_stone) * mix(1.0, 0.55, upright * (1.0 - afar));
	if (a < 0.008) {
		discard;
	}
	float light = clamp(smoothstep(cut, 0.9, body) * 0.85 + sheet * 0.25, 0.0, 1.0);
	vec3 tone = mix(veil_shade, veil_light, light);
	float hue = fract(body * 2.2 + dot(world.xz, vec2(0.03, 0.021)) + TIME * 0.03);
	vec3 rainbow = 0.5 + 0.5 * cos(6.2831 * (hue + vec3(0.0, 0.33, 0.67)));
	float sheen = veil_iridescence * edge * smoothstep(0.7, 2.2, t) * smoothstep(3.0, 9.0, -VERTEX.z);
	ALBEDO = mix(tone, rainbow, sheen * 0.6);
	EMISSION = tone * veil_glow * (0.4 + light) * (1.0 + focus * 3.0) + rainbow * sheen * 0.12;
	float lit = claws(world.xz);
	if (lit > 0.01) {
		// Dark, against the pale fog, with the colours of the miasma burning along its folds.
		float vein = smoothstep(0.55, 1.0, sin(body * 22.0 - TIME * 3.0) * 0.5 + 0.5);
		ALBEDO = mix(ALBEDO, vec3(0.05, 0.05, 0.08), lit * 0.85);
		EMISSION = mix(EMISSION, rainbow * vein * 1.4, lit);
		a *= 1.0 + 0.8 * lit;
	}
	ALPHA = clamp(a, 0.0, 1.0);
	ROUGHNESS = 1.0;
}
