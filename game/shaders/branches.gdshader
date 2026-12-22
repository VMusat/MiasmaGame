// Bare branches of the levels' trees. They move with the winds of the level, a couple of seconds before the miasma does
// (WindSigns sets the list): x, z, how far it reaches, how hard it is about to blow.
shader_type spatial;
render_mode cull_disabled;

const int WINDS = 8;
uniform vec4 winds[WINDS];
uniform vec3 bark : source_color = vec3(0.2, 0.165, 0.14);
uniform float give = 0.05;

void vertex() {
	vec3 root = MODEL_MATRIX[3].xyz;
	float push = 0.25;
	for (int i = 0; i < WINDS; i++) {
		push += winds[i].w * clamp(1.5 - 1.5 * distance(root.xz, winds[i].xy) / max(winds[i].z, 1.0), 0.0, 1.0);
	}
	vec3 at = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	float own = dot(root.xz, vec2(1.3, 2.1)) + at.y * 0.7;
	// COLOR.r: how far out on its branch.
	vec3 moved = vec3(sin(TIME * 5.1 + own), 0.5 * sin(TIME * 6.3 + own * 1.7), sin(TIME * 4.3 + own * 1.3)) * push * give * COLOR.r;
	VERTEX = (inverse(MODEL_MATRIX) * vec4(at + moved, 1.0)).xyz;
}

void fragment() {
	ALBEDO = bark;
	ROUGHNESS = 1.0;
}
