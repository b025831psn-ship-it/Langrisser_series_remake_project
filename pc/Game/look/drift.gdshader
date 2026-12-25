// Leaves in the wind (kind 0) and fireflies (kind 1): each finds its own way through a box that goes with the view.
shader_type spatial;
render_mode unshaded, cull_disabled, shadows_disabled;
uniform int kind = 0;
uniform vec3 middle = vec3(0.0);
uniform vec3 box = vec3(26.0, 5.0, 22.0);
uniform vec3 bright = vec3(1.0);
varying float seed;
varying float turn;
varying float light;
float h(float n) { return fract(sin(n * 127.1 + 3.7) * 43758.5453); }
void vertex() {
	float id = float(INSTANCE_ID);
	seed = h(id * 1.7);
	vec3 at = vec3(h(id), h(id + 71.0), h(id + 143.0));
	float t = TIME, speed = .7 + .6 * h(id + 9.0);
	if (kind == 0) {
		at += vec3(t * 2.4 * speed, -t * .42 * speed, t * .35 * speed) / box;
		at = fract(at - middle / box) * box + middle - box * vec3(.5, 0.0, .5);
		at += vec3(sin(t * 1.9 * speed + id), .22 * sin(t * 3.1 * speed + id * 2.0), .4 * sin(t * 1.3 + id));
		light = 1.0;
	} else {
		at = fract(at - middle / box) * box + middle - box * vec3(.5, 0.0, .5);
		at.y = .3 + at.y * .32;
		at += vec3(sin(t * .5 * speed + id) + .5 * sin(t * 1.3 + id * 3.0), .25 * sin(t * .9 * speed + id * 2.0), cos(t * .43 * speed + id));
		light = smoothstep(.1, .9, sin(t * 1.5 * speed + id * 2.4));
	}
	turn = floor(t * 7.0 * speed + id);
	POSITION = PROJECTION_MATRIX * (VIEW_MATRIX * vec4(at, 1.0) + vec4(VERTEX.xy, 0.0, 0.0));
}
void fragment() {
	vec2 p = floor(UV * 5.0) - 2.0;                 // five by five dots
	if (kind == 0) {
		float k = mod(turn, 4.0);
		bool on = k < 1.0 ? abs(p.y) < .5 && abs(p.x) < 1.5 || p == vec2(0, -1) : k < 2.0 ? abs(p.x + p.y) < .5 && abs(p.x) < 1.5 || p == vec2(1, 0)
			: k < 3.0 ? abs(p.x) < .5 && abs(p.y) < 1.5 : abs(p.x - p.y) < .5 && abs(p.x) < 1.5 || p == vec2(-1, 0);
		if (!on) discard;
		vec3 c = seed < .45 ? vec3(.24, .42, .05) : seed < .75 ? vec3(.62, .42, .05) : vec3(.55, .16, .03);
		ALBEDO = c * bright * (p.y < 0.0 ? 1.25 : .85);
	} else {
		float d = abs(p.x) + abs(p.y);
		if (d > 1.5 || light < .05) discard;
		ALBEDO = (d < .5 ? vec3(1.9, 2.1, .7) : vec3(.35, .5, .08)) * light;
	}
}
