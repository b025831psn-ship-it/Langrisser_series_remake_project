// A basket of fire, all of dots, that always faces the camera.
shader_type spatial;
render_mode unshaded, cull_disabled, shadows_disabled;
uniform float seed = 0.0;
float h(vec2 i) { uvec2 q = uvec2(ivec2(floor(i + .5))) * uvec2(1597334673u, 3812015801u); return float((q.x ^ q.y) * 1597334673u >> 8u) / 16777216.0; }
float n(vec2 x) { vec2 i = floor(x), f = fract(x); f = f * f * (3.0 - 2.0 * f);
	return mix(mix(h(i), h(i + vec2(1, 0)), f.x), mix(h(i + vec2(0, 1)), h(i + vec2(1, 1)), f.x), f.y); }
void fragment() {
	const vec2 dots = vec2(13.0, 22.0);
	vec2 p = vec2(floor(UV.x * dots.x) - 6.0, dots.y - 1.0 - floor(UV.y * dots.y));     // from the foot up
	float t = floor(TIME * 12.0) / 12.0 + seed * 13.0;
	if (p.y < 8.0) {
		bool leg = abs(p.x) < 1.0 && p.y < 5.0 || abs(p.x) < 3.0 && p.y < 1.0, bowl = p.y >= 5.0 && abs(p.x) < p.y - 2.5;
		if (!leg && !bowl) discard;
		ALBEDO = bowl && p.y > 6.5 ? vec3(.35, .12, .02) : p.x < 0.0 ? vec3(.30, .19, .11) : vec3(.11, .065, .04);
	} else {
		float up = (p.y - 8.0) / 13.0;
		float sway = (n(vec2(t * 2.1, up * 2.0 - t * 1.5)) - .5) * 5.0 * up;
		float wide = 4.6 * (1.0 - up) * (.65 + .7 * n(vec2(p.x * .5, up * 3.5 - t * 4.5)));
		float d = abs(p.x - sway) / max(wide, .01);
		if (d > 1.0 || up > .55 + .45 * n(vec2(t * 3.0, seed))) discard;
		float heat = (1.0 - d) * (1.15 - up);
		ALBEDO = heat > .55 ? vec3(2.3, 1.9, .9) : heat > .28 ? vec3(2.1, 1.0, .18) : vec3(1.3, .30, .04);
	}
}
