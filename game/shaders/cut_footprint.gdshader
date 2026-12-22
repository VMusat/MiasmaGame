// Where a Cut would open the way, on the ground, while it is being drawn (CutFootprint.cs).
// UV.x = metres along it, UV.y = across it (0..1); UV2.x = its whole length (m).
shader_type spatial;
render_mode unshaded, blend_mix, cull_disabled, depth_draw_never, fog_disabled, shadows_disabled;

uniform vec3 color : source_color = vec3(0.78, 0.9, 1.0);
uniform float strength = 1.0;

void fragment() {
	float side = min(UV.y, 1.0 - UV.y);
	float tip = min(UV.x, UV2.x - UV.x);
	float rim = max(1.0 - smoothstep(0.02, 0.05, side), 1.0 - smoothstep(0.1, 0.25, tip));
	// Chevrons moving the way it goes.
	float v = fract((UV.x - abs(UV.y - 0.5) * 3.0) * 0.4 - TIME * 3.0);
	float chevron = smoothstep(0.75, 0.9, v) * (1.0 - smoothstep(0.92, 1.0, v));
	ALBEDO = color;
	ALPHA = clamp(rim * 0.75 + 0.1 + chevron * 0.22, 0.0, 1.0) * strength;
}
