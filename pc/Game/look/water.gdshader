shader_type spatial;
render_mode unshaded;
#include "edge.gdshaderinc"
#include "layers.gdshaderinc"
#include "mood.gdshaderinc"
uniform float better = 0.0;
uniform float dots = 24.0;
uniform sampler2D shore : filter_linear;
uniform float clouds = 0.0;
uniform vec3 tone = vec3(0.0, 0.007, 0.22);   // the map's own water colour (linear)
uniform vec4 area = vec4(0.0, 0.0, 27.0, 44.0);
uniform float drop = 0.22;
uniform bool sea_above = false;
uniform bool sea_below = false;
uniform vec2 ships = vec2(-1.0);             // from which column to which only ships lie: beyond the edge there is open sea instead
uniform vec4 inner = vec4(1.0, 1.0, 26.0, 43.0);   // x0 z0 x1 z1 of the playable part; beside it the picture is mirrored
uniform vec4 shine_at[8];                                   // place in the world and reach
uniform vec3 shine_colour[8];
uniform float gloom = 0.0;
varying vec3 p;
varying vec3 wp;
void vertex() { wp = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz; p = wp / vec3(1.0, 1.41421, 1.41421); }
float h(vec2 i) { uvec2 q = uvec2(ivec2(floor(i + .5))) * uvec2(1597334673u, 3812015801u); return float((q.x ^ q.y) * 1597334673u >> 8u) / 16777216.0; }
float n(vec2 x) { vec2 i = floor(x), f = fract(x); f = f * f * (3.0 - 2.0 * f);
	return mix(mix(h(i), h(i + vec2(1.0, 0.0)), f.x), mix(h(i + vec2(0.0, 1.0)), h(i + vec2(1.0, 1.0)), f.x), f.y); }
void fragment() {
	vec2 q = floor(p.xz * dots) / dots;
	float a = n(q * vec2(1.6, 4.0) + vec2(TIME * 0.5, TIME * 0.2));
	float b = n(q * vec2(3.0, 8.0) - vec2(TIME * 0.6, 0.0));
	float k = a * 0.6 + b * 0.4;
	if (better < .5) {
		ALBEDO = mix(vec3(0.0, 0.010, 0.085), vec3(0.006, 0.045, 0.19), smoothstep(0.3, 0.7, k)) + vec3(0.9, 0.95, 1.0) * smoothstep(0.74, 0.82, k) * 0.22;
	} else {
		vec2 e = q + vec2(0.0, drop);
		if (e.x < inner.x) e.x = 2.0 * inner.x - e.x; else if (e.x > inner.z) e.x = 2.0 * inner.z - e.x;
		if (edge_look > 0) { if (q.y < inner.y) e.y = 2.0 * inner.y - q.y + drop; else if (q.y > inner.w) e.y = 2.0 * inner.w - q.y + drop;
			e = clamp(e, inner.xy + .35, inner.zw - .35); }       // the bank's picture ends in a line of foam
		float d = texture(shore, e / area.zw).r * 2.0;            // cells from the bank
		bool out_ = q.x < inner.x || q.x > inner.z || e.y < inner.y || q.y > inner.w;
		bool of_ship = e.x > ships.x && e.x < ships.y;
		if (edge_look == 0) { if (out_) d = 2.0; }
		else if ((sea_above && q.y < inner.y) || (sea_below && q.y > inner.w) || ((out_ || q.y < inner.y) && of_ship)) {
			vec2 near = clamp(q + vec2(0.0, drop), inner.xy + .35, inner.zw - .35);      // open sea: only the last bank inside counts
			d = min(2.0, texture(shore, near / area.zw).r * 2.0 + distance(q + vec2(0.0, drop), near));
		}
		float wob = (n(q * 3.0 + TIME * .25) - .5) * .16;
		vec3 tone_ = max(tone.r, max(tone.g, tone.b)) < .012 ? max(tone, vec3(.002, .014, .020)) : tone;
		 float lt = clamp(max(tone_.b, max(tone_.r, tone_.g)) / .22, 0.0, 1.2); vec3 deep = tone_ * .77 + vec3(.004, .025, 0.0) * lt, shallow = tone_ * 1.05 + vec3(.012, .105, .04) * lt;
		vec3 c = mix(shallow, deep, smoothstep(0.0, 0.85, d + wob));
		c *= mix(.72, 1.25, smoothstep(.25, .75, k));
		// long glints that run along the ripples
		float g = n(q * vec2(2.2, 11.0) + vec2(TIME * .35, -TIME * .3)) * n(q * vec2(5.0, 17.0) - vec2(TIME * .5, 0));
		c += vec3(.55, .75, .95) * smoothstep(.50, .62, g) * .55 * mix(.03, 1.0, lt);
		// two foam lines, the outer one comes and goes
		float f1 = smoothstep(.075, .035, d + wob * .5);
		float r = .19 + .05 * sin(TIME * .9 + n(q * .8) * 6.0);
		float f2 = smoothstep(.035, .012, abs(d + wob - r)) * step(.45, n(q * 6.0 + TIME * .2));
		float under = of_ship ? 1.0 - smoothstep(0.0, .03, d) : 0.0;     // a deck stands high: beneath its rim the water lies in shade
		f1 *= 1.0 - under; f2 *= 1.0 - under; c *= 1.0 - .5 * under;
		c = mix(c, vec3(.55, .72, .80), f1 * .6 * mix(.04, 1.0, lt));
		c = mix(c, vec3(.45, .65, .78), f2 * .55 * mix(.04, 1.0, lt));
		if (clouds > 0.0) { float m = n(wp.xz * vec2(.16, .13) + TIME * .05) * .65 + n(wp.xz * .37 - TIME * .03) * .35; c *= mix(1.0, .78, smoothstep(.46, .66, m)); }
		c = at_edge(mooded_water(c, wp, k, TIME), wp);
		if (out_ && edge_look == 0) c *= vec3(.26, .29, .34);      // as dim as the land around the map
		ALBEDO = laid_over(c, wp) * (1.0 - gloom);
		float ripple = .55 + 1.6 * smoothstep(.45, .8, k);       // light lies on the crests
		for (int i = 0; i < 8; i++) if (shine_at[i].w > 0.0) {
			float far = clamp(1.0 - distance(wp, shine_at[i].xyz) / shine_at[i].w, 0.0, 1.0);
			ALBEDO += (c * 1.6 + .018) * shine_colour[i] * far * far * ripple;
		}
	}
}
