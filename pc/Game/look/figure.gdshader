shader_type spatial;
render_mode unshaded, cull_disabled;
uniform sampler2D picture : source_color, filter_nearest;
uniform float cell = 24.0;
uniform float frame = 0.0;
uniform float mirror = 0.0;
uniform float outline = 0.0;     // width in dots of a 24 picture
uniform vec3 line_color = vec3(0.012, 0.012, 0.02);
uniform float margin = 1.0;      // dots of 24 around the picture
uniform float bright = 1.0;
uniform vec3 tint = vec3(1.0);
uniform float grey = 0.0;          // 1: has acted
uniform float rows = 24.0;         // so many of 24 rows have come out of the ground
uniform vec3 shine = vec3(0.0);    // light that a spell throws on it
uniform float flash = 0.0;         // 0 to 1: turned white
// The original draws a figure always over the map. Here it stays where it is seen but counts as much nearer to the camera,
// before walls and trees; all by the same share, so that whoever stands in front stays in front.
void vertex() {
	vec4 seen = MODELVIEW_MATRIX * vec4(VERTEX, 1.0);
	POSITION = PROJECTION_MATRIX * seen;
	if (!IN_SHADOW_PASS) {
		vec4 near = PROJECTION_MATRIX * vec4(seen.xyz * min(0.08 - 1.05 / seen.z, 1.0), 1.0);
		POSITION.z = near.z / near.w * POSITION.w;
	}
}
vec4 dot_at(vec2 p) { p = floor(p); if (any(lessThan(p, vec2(0.0))) || any(greaterThanEqual(p, vec2(cell, cell * rows / 24.0)))) return vec4(0.0);
	return texelFetch(picture, ivec2(p + vec2(cell * frame, 0.0)), 0); }
vec4 soft(vec2 p, vec2 w) {      // borders of the dots blended over one pixel
	vec2 l = floor(p + 0.5), f = clamp((p - l) / w + 0.5, 0.0, 1.0);
	vec4 a = dot_at(l + vec2(-.5, -.5)), b = dot_at(l + vec2(.5, -.5)), c = dot_at(l + vec2(-.5, .5)), d = dot_at(l + vec2(.5, .5));
	a.rgb *= a.a; b.rgb *= b.a; c.rgb *= c.a; d.rgb *= d.a;
	return mix(mix(a, b, f.x), mix(c, d, f.x), f.y);
}
void fragment() {
	float s = cell / 24.0;
	vec2 p = (vec2(mix(UV.x, 1.0 - UV.x, mirror), UV.y) * (24.0 + 2.0 * margin) - margin) * s;
	p.y -= cell * (1.0 - rows / 24.0);
	vec2 w = max(fwidth(p), vec2(0.0001));
	vec4 c = soft(p, w);
	vec3 col = c.rgb / max(c.a, .001) * bright * tint;
	col = mix(col, vec3(dot(col, vec3(0.3, 0.59, 0.11))) * 0.8, grey);
	col = mix(col, vec3(1.0), flash);
	if (outline > 0.0) {
		float r = outline * s, o = 0.0;
		for (int i = 0; i < 12; i++) { float t = float(i) * .5235988; o = max(o, soft(p + vec2(cos(t), sin(t)) * r, w).a); }
		col = mix(line_color, col, c.a);
		c.a = max(c.a, o);
	}
	if (c.a < 0.5) discard;
	ALBEDO = col * (vec3(1.0) + shine);
}
