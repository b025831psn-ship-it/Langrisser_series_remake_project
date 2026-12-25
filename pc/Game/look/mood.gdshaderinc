// The mood of a map (MapMood.cs): wind, glowing windows, the colour of what takes no light, marks that stay visible in the dark.
// With all values as they stand here nothing changes.
uniform float breeze = 0.0;                    // 0: still grass, trees as before
uniform vec3 water_light = vec3(1.0);
uniform vec3 water_glow = vec3(0.0);           // the sky's colour on the ripples
uniform float marks_glow = 0.0;                // how much of pale cells and ranges shines by itself
uniform vec2 panes[32];                        // middles of windows as they are drawn, in cells
uniform int pane_count = 0;
uniform vec4 lamps[16];                        // x, y (height), z in the world, strength
uniform vec3 lamp_color : source_color = vec3(1.0, 0.6, 0.25);
uniform int lamp_count = 0;
float mood_h(vec2 i) { uvec2 q = uvec2(ivec2(floor(i + .5))) * uvec2(1597334673u, 3812015801u); return float((q.x ^ q.y) * 1597334673u >> 8u) / 16777216.0; }
float mood_n(vec2 x) { vec2 i = floor(x), f = fract(x); f = f * f * (3.0 - 2.0 * f);
	return mix(mix(mood_h(i), mood_h(i + vec2(1, 0)), f.x), mix(mood_h(i + vec2(0, 1)), mood_h(i + vec2(1, 1)), f.x), f.y); }
// Gusts run over the land from left to right; 0 to 1.
float gust(vec2 at, float t) { return smoothstep(.45, .8, mood_n(vec2(at.x * .16 - t * .75, at.y * .11 + t * .06))); }
float swing(vec3 at, float t) {
	float usual = sin(t * 1.7 + at.x * 1.3 + at.z * .7);
	return breeze <= 0.0 ? usual : usual * (1.0 + .5 * breeze) + gust(at.xz, t) * breeze * (1.3 + 1.1 * sin(t * 5.2 + at.x * 2.1 + at.z * 1.7));
}
vec3 windy(vec3 c, vec3 at, float t) {
	if (breeze <= 0.0) return c;
	vec3 s = pow(max(c, vec3(0.0)), vec3(1.0 / 2.2));
	float green = smoothstep(.04, .16, s.g - max(s.r, s.b));
	vec2 dot_ = floor(at.xz * vec2(24.0, 17.0)) / vec2(24.0, 17.0);
	float blades = mood_n(vec2(dot_.x * 1.6 - t * 4.2, dot_.y * 5.0 + mood_n(dot_ * .8) * 3.0));
	return c * (1.0 + green * breeze * gust(at.xz, t) * (smoothstep(.45, .75, blades) * .75 - .12));
}
// Dark panes in the marked windows shine.
vec3 lit_panes(vec3 c, vec3 world) {
	vec3 p = world / vec3(1.0, 1.41421, 1.41421);
	vec2 at = vec2(p.x, p.z - p.y);
	for (int i = 0; i < pane_count; i++) {
		vec2 d = abs(at - panes[i]) / vec2(.13, .21);
		if (max(d.x, d.y) < 1.0) return lamp_color * (1.0 - smoothstep(.02, .06, dot(c, vec3(.3, .59, .11)))) * 1.5;
	}
	return vec3(0.0);
}
// Water takes no light: the lamps' reflections hang below them as broken streaks.
vec3 mooded_water(vec3 c, vec3 at, float ripple, float t) {
	vec2 dot_ = floor(at.xz * vec2(24.0, 17.0)) / vec2(24.0, 17.0);         // the sky lies on the water in long thin ripples
	float sky = mood_n(vec2(dot_.x * 1.1 + t * .3, dot_.y * 6.5 - t * .4)) * .65 + mood_n(vec2(dot_.x * 2.7 - t * .4, dot_.y * 13.0 + t * .3)) * .35;
	c = c * water_light + water_glow * (.12 + 1.15 * smoothstep(.45, .85, sky));
	for (int i = 0; i < lamp_count; i++) {
		vec4 l = lamps[i];
		vec2 d = vec2(at.x - l.x, at.z - (l.z + l.y));
		d.x += (mood_n(vec2(at.z * 3.0, t * 1.3 + float(i))) - .5) * .8;
		float streak = exp(-d.x * d.x * 3.0) * smoothstep(-3.0, -.5, d.y) * exp(-max(d.y, 0.0) * .55) * smoothstep(.40, .56, sky);
		float near = 1.0 / (1.0 + dot(d, d) * .8);
		c += lamp_color * l.w * (streak * .55 + near * .05);
	}
	return c;
}
