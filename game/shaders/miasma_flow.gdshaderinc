// What the miasma's mesh veils, its tongues and the volumetric fog share, so that all of them swell together.
// The state of the miasma per cell (cell (x, z) = texel (x, z)): thickness (m), velocity x and z (m/s of game time).
// The last two steps are kept and blended, so what is drawn moves smoothly between steps.
uniform sampler2D state_before : filter_linear, repeat_disable;
uniform sampler2D state_now : filter_linear, repeat_disable;
uniform float state_blend = 1.0;
uniform float grid_size = 128.0;
// Tileable noise: r = soft billows, g = ridges (threads).
uniform sampler2D flow_noise : filter_linear_mipmap, repeat_enable;
// How much the surface swells (m, up or down) where the miasma is thick; less where it is thin.
uniform float swell_height = 0.45;

vec3 miasma_state(vec2 xz) {
	vec2 uv = xz / grid_size;
	return mix(textureLod(state_before, uv, 0.0).xyz, textureLod(state_now, uv, 0.0).xyz, state_blend);
}

// Thickness without the corners of the 1 m cells.
float smooth_thickness(vec2 xz) {
	return miasma_state(xz).x * 0.4 + 0.15 * (miasma_state(xz + vec2(0.9, 0.0)).x + miasma_state(xz - vec2(0.9, 0.0)).x
		+ miasma_state(xz + vec2(0.0, 0.9)).x + miasma_state(xz - vec2(0.0, 0.9)).x);
}

// Noise carried by the flow. Two copies travel with it, each starts again while the other one is seen.
vec2 carried_noise(vec2 at, vec2 velocity, float scale, float time, float period) {
	float a = fract(time / period), b = fract(time / period + 0.5);
	vec2 first = textureLod(flow_noise, (at - velocity * (a - 0.5) * period) * scale, 0.0).rg;
	vec2 second = textureLod(flow_noise, (at - velocity * (b - 0.5) * period) * scale + vec2(0.37, 0.61), 0.0).rg;
	return mix(first, second, abs(a * 2.0 - 1.0));
}

// Where to look the thickness up to draw a point: fronts come out in lobes and fingers instead of smooth arcs, up to
// front_ragged metres out or in.
uniform float front_ragged = 1.3;
// Mostly long lobes: short ones crumple the sheets like paper on a steep front.
vec2 ragged(vec2 xz, float time) {
	vec2 drift = vec2(0.35, 0.2);
	vec2 broad = carried_noise(xz, drift, 0.05, time, 6.0) - 0.5, small = carried_noise(xz.yx, drift, 0.15, time, 3.5) - 0.5;
	return xz + (broad * 2.7 + small * 0.5) * front_ragged;
}

// How far the surface is over (or under) its plain height: long billows with shorter ones on top.
float swell(vec2 xz, vec3 state, float time) {
	vec2 drift = state.yz + vec2(0.12, 0.07);
	float n = carried_noise(xz, drift, 0.045, time, 5.0).r * 0.82 + carried_noise(xz, drift, 0.1, time, 3.0).r * 0.18;
	return (n - 0.5) * 2.0 * swell_height * smoothstep(0.1, 1.6, state.x);
}
