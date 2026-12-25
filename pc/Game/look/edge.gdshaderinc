// Where the map ends (StageEdge.cs). 0: as it was; 1: the land goes on and sinks into the dark; 2: mist lies over it.
uniform int edge_look = 0;
uniform vec4 inside = vec4(0.0);                // x0 z0 x1 z1 of the map in cells
uniform bool own = true;                        // what belongs to the map itself stays bright where it leans over the edge
uniform bool indoor = false;
uniform float edge_dark = 1.0;                  // 0 while the camera is down among the figures and sees the horizon
uniform vec3 mist_colour = vec3(.30, .38, .47);
float eh(vec2 i) { return fract(sin(dot(i, vec2(127.1, 311.7))) * 43758.5); }
float en(vec2 x) { vec2 i = floor(x), f = fract(x); f = f * f * (3.0 - 2.0 * f);
	return mix(mix(eh(i), eh(i + vec2(1, 0)), f.x), mix(eh(i + vec2(0, 1)), eh(i + vec2(1, 1)), f.x), f.y); }
// Cells from the edge, outside is positive; round at the corners.
float past(vec2 at) {
	vec2 d = max(inside.xy - at, at - inside.zw);
	return length(max(d, vec2(0.0))) + min(max(d.x, d.y), 0.0);
}
// rgb: what comes in place of the surface, a: how much of it. Darkness is laid on as black.
vec4 at_edge(inout vec3 c, vec3 world, float t) {
	if (edge_look == 0) return vec4(0.0);
	vec3 p = world / vec3(1.0, 1.41421, 1.41421);
	if (indoor) {                               // the outermost cell sinks into the dark; walls count where they are drawn
		c *= mix(.0, 1.0, smoothstep(-.1, 1.5, -past(vec2(p.x, p.z - p.y))));
		return vec4(0.0);
	}
	float d = past(p.xz);
	if (own) d = min(d - 1.0, 0.0);
	if (edge_look == 1) {
		if (d <= 0.0) return vec4(0.0);
		float left = mix(1.0, 1.0 - smoothstep(0.0, 6.0, d), edge_dark);
		c = mix(vec3(dot(c, vec3(.3, .59, .11))), c, .8) * vec3(.40, .45, .52) * left;
		return vec4(0.0);
	}
	vec2 dot_ = floor(vec2(p.x, p.z - p.y) * 24.0) / 24.0;
	float n = en(dot_ * vec2(.55, .9) + vec2(t * .10, t * .02)) * .6 + en(dot_ * vec2(1.5, 2.6) - vec2(t * .13, 0.0)) * .28 + en(dot_ * vec2(4.0, 7.0) + vec2(t * .2, 0.0)) * .12;
	float much = smoothstep(.0, .75, d * .8 + (n - .5) * 1.4 * smoothstep(0.0, .5, d));
	if (d <= 0.0) much = 0.0;
	vec3 m = mist_colour * mix(.55, 1.25, smoothstep(.25, .75, n)) * mix(1.0, .5, smoothstep(1.5, 9.0, d));
	return vec4(m, much * .96 * edge_dark);
}
