// Where drops hit: a small ring that opens and goes, made of dots.
shader_type spatial;
render_mode unshaded, cull_disabled, shadows_disabled, depth_draw_never;
uniform float strength = .34;
varying float age;
float h(float n) { return fract(sin(n * 127.1 + 3.7) * 43758.5453); }
void vertex() {
	float id = float(INSTANCE_ID), t = TIME * (1.1 + .5 * h(id)) + h(id + 5.0) * 7.0, round = floor(t);
	age = fract(t) * 2.2;                           // more than half of the time there is nothing
	VERTEX.xz += (vec2(h(id + round * 3.1), h(id + round * 7.7)) - .5) * vec2(1.0, 1.41);
}
void fragment() {
	if (age > 1.0) discard;
	vec2 p = (floor(UV * 7.0) - 3.0);
	float r = length(p), at = .8 + 2.4 * age;
	if (abs(r - at) > .55 || age < .15 && r > .5) discard;
	ALBEDO = vec3(.66, .78, .94); ALPHA = strength * (1.0 - age);
}
