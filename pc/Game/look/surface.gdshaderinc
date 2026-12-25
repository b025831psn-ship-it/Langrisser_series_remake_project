#include "layers.gdshaderinc"
#include "edge.gdshaderinc"
#include "mood.gdshaderinc"
uniform sampler2D picture : source_color, filter_linear_mipmap_anisotropic;
uniform sampler2D relief : filter_linear_mipmap;
uniform vec4 tint = vec4(1.0);
uniform float bump = 0.0;
uniform float crisp = 0.0;
uniform float calm = 0.0;
uniform float clouds = 0.0;
uniform float sway = 0.0;
uniform float low_cut = -9.0;
uniform vec3 sea = vec3(-1.0);               // flat water painted beside ships and quays: the real water shows there
uniform float falls = 0.0;                  // 1: where the broken bridge of scenario 8 shows the valley, nothing stands any more; 2: nor in the fire
bool valley(vec3 c) { c = pow(c, vec3(1.0 / 2.2)); return c.g < .36 && c.g > c.b + .03 && c.r < .29 && c.g > c.r - .015; }
bool fire(vec3 c) { c = pow(c, vec3(1.0 / 2.2)); return c.r > .6 && c.b < .35 && c.r > c.g + .2; }
varying float height;
varying vec3 wp;
float h1(vec2 i) { return fract(sin(dot(i, vec2(127.1, 311.7))) * 43758.5); }
float n1(vec2 x) { vec2 i = floor(x), f = fract(x); f = f * f * (3.0 - 2.0 * f);
	return mix(mix(h1(i), h1(i + vec2(1, 0)), f.x), mix(h1(i + vec2(0, 1)), h1(i + vec2(1, 1)), f.x), f.y); }
void vertex() {
	height = VERTEX.y;
	wp = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	VERTEX.x += sway * COLOR.r * swing(wp, TIME);
}
void fragment() {
	if (height < low_cut) discard;
	vec2 size = vec2(textureSize(picture, 0)), uv = UV;
	vec2 dx = dFdx(UV), dy = dFdy(UV);
	if (crisp > 0.5) {   // every dot solid, its border blended over one screen pixel
		vec2 p = UV * size, w = max(abs(dFdx(p)) + abs(dFdy(p)), vec2(1e-4));
		vec2 line = floor(p + 0.5);
		if (max(w.x, w.y) < 1.0) uv = (line + clamp((p - line) / w, -0.5, 0.5)) / size;
	}
	vec4 c = textureGrad(picture, uv, dx, dy);
	if (c.a < 0.5 || sea.b > 0.0 && distance(pow(c.rgb, vec3(1.0 / 2.2)), sea) < .07) discard;
	vec4 other = patch_at(wp);
	if (falls > 1.5 && height > .08 && wp.z > 0.0)              // the uppermost row never burns: treetops above it go with their trees
		other = patch_at(wp + vec3(0.0, 0.0, max(1.5 - (wp.z - wp.y), 0.0)));
	if (falls > 0.5 && other.a > 0.5 && (falls > 1.5 ? height > .08 && fire(other.rgb) : height > -3.9 && valley(other.rgb))) discard;
	vec3 a = mix(c.rgb, other.rgb, other.a) * tint.rgb;
	a = mix(a, vec3(dot(a, vec3(0.3, 0.59, 0.11))), calm);
	if (clouds > 0.0) {
		float k = n1(wp.xz * vec2(.16, .13) + TIME * .05) * .65 + n1(wp.xz * .37 - TIME * .03) * .35;
		a *= mix(1.0, .70, clouds * smoothstep(.46, .66, k));
	}
	a = at_edge(windy(a, wp, TIME), wp);
	ALBEDO = laid_over(a, wp); ROUGHNESS = 1.0;
	EMISSION = lit_panes(c.rgb, wp) + ALBEDO * marked(wp) * marks_glow;
#ifdef SEE_THROUGH
	ALPHA = 0.4;
#endif
	if (bump > 0.0) {
		vec2 e = 1.0 / vec2(textureSize(relief, 0));
		float gu = texture(relief, UV + vec2(e.x, 0)).r - texture(relief, UV - vec2(e.x, 0)).r;
		float gv = texture(relief, UV + vec2(0, e.y)).r - texture(relief, UV - vec2(0, e.y)).r;
		vec3 N = normalize(NORMAL), px = dFdx(VERTEX), py = dFdy(VERTEX);
		vec3 q1 = cross(py, N), q0 = cross(N, px);
		vec3 T = q1 * dx.x + q0 * dy.x, B = q1 * dx.y + q0 * dy.y;
		float s = inversesqrt(max(max(dot(T, T), dot(B, B)), 1e-20));
		NORMAL = normalize(N - (T * gu + B * gv) * s * sign(dot(cross(px, py), N)) * bump * (1.0 - other.a) * smooth_seam(wp));
	}
}
