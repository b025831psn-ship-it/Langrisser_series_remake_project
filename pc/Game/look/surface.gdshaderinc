#include "edge.gdshaderinc"
#include "layers.gdshaderinc"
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
uniform bool bridge_map = false;                 // scenario 8: its water is painted in one flat blue, without a place of its own in the stage's data
bool pond(vec3 c) { c = pow(c, vec3(1.0 / 2.2)); return c.r < .05 && c.b > .38 && c.b > c.g + .25; }
// Its sky is painted on a wall and on the ground: no sun and no shadow of a flyer may lie on it.
uniform float gloom = 0.0;                  // while a spell darkens the land
bool sky(vec3 c) { c = pow(c, vec3(1.0 / 2.2)); return c.r > .28 && abs(c.b - c.r - .32) < .05 && abs(c.g - c.r - .105) < .03; }
// As the real water looks beside grass (water.gdshader): deep, with long glints along the ripples.
vec3 rippled(vec3 at, float t) {
	vec2 q = floor(at.xz * vec2(24.0, 17.0)) / vec2(24.0, 17.0);
	float k = mood_n(q * vec2(1.6, 4.0) + vec2(t * .5, t * .2)) * .6 + mood_n(q * vec2(3.0, 8.0) - vec2(t * .6, 0.0)) * .4;
	float g = mood_n(q * vec2(2.2, 11.0) + vec2(t * .35, -t * .3)) * mood_n(q * vec2(5.0, 17.0) - vec2(t * .5, 0.0));
	return (vec3(.004, .035, .15) * mix(.72, 1.35, smoothstep(.25, .75, k)) + vec3(.55, .75, .95) * smoothstep(.50, .62, g) * .4) * water_light + water_glow;
}
bool valley(vec3 c) { c = pow(c, vec3(1.0 / 2.2)); return c.g < .36 && c.g > c.b + .03 && c.r < .29 && c.g > c.r - .015; }
bool fire(vec3 c) { c = pow(c, vec3(1.0 / 2.2)); return c.r > .6 && c.b < .35 && c.r > c.g + .2; }
varying float height;
uniform float cave = 0.0;                    // 1: rock walls of caves, calmer light. 2: their floor, lighter
varying vec3 wp;
float h1(vec2 i) { uvec2 q = uvec2(ivec2(floor(i + .5))) * uvec2(1597334673u, 3812015801u); return float((q.x ^ q.y) * 1597334673u >> 8u) / 16777216.0; }
float n1(vec2 x) { vec2 i = floor(x), f = fract(x); f = f * f * (3.0 - 2.0 * f);
	return mix(mix(h1(i), h1(i + vec2(1, 0)), f.x), mix(h1(i + vec2(0, 1)), h1(i + vec2(1, 1)), f.x), f.y); }
uniform bool paths_end = false;             // beyond the edge a mirrored road would turn back or run beside itself: it scatters into grass
uniform sampler2D roads : filter_nearest, repeat_disable, hint_default_black;     // one dot for each cell
uniform vec2 grass = vec2(0.0);             // a cell of nothing but grass
vec2 without_roads(vec2 uv, vec3 world) {
	if (!paths_end) return uv;
	vec2 cells = vec2(textureSize(roads, 0)), at = uv * cells;
	bool goes = textureLod(roads, uv, 0.0).r > .5 && h1(floor(at * 48.0)) < smoothstep(.1, 1.6, past(world.xz / vec2(1.0, 1.41421)));
	return goes ? (grass + clamp(fract(at), .02, .98)) / cells : uv;
}
void vertex() {
	height = VERTEX.y;
	wp = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	VERTEX.x += sway * COLOR.r * swing(wp, TIME);
}
void fragment() {
	if (height < low_cut) discard;
	vec2 size = vec2(textureSize(picture, 0)), from = without_roads(UV, wp), uv = from;
	vec2 dx = dFdx(UV), dy = dFdy(UV);
	if (crisp > 0.5) {   // every dot solid, its border blended over one screen pixel
		vec2 p = from * size, w = max((abs(dx) + abs(dy)) * size, vec2(1e-4));
		vec2 line = floor(p + 0.5);
		if (max(w.x, w.y) < 1.0) uv = (line + clamp((p - line) / w, -0.5, 0.5)) / size;
	}
	vec4 c = textureGrad(picture, uv, dx, dy);
	if (c.a < 0.5 || sea.b > 0.0 && distance(pow(c.rgb, vec3(1.0 / 2.2)), sea) < .07) discard;
	if (bridge_map && height > 3.9 && wp.z > 7.0 && sky(c.rgb)) discard;     // around the tip of the high meadow
	vec4 other = patch_at(wp);
	if (falls > 1.5 && height > .08 && wp.z > 0.0)              // the uppermost row never burns: treetops above it go with their trees
		other = patch_at(wp + vec3(0.0, 0.0, max(1.5 - (wp.z - wp.y), 0.0)));
	if (falls > 0.5 && other.a > 0.5 && (falls > 1.5 ? height > .08 && fire(other.rgb) : height > -3.9 && valley(other.rgb))) discard;
	vec3 a = mix(c.rgb, other.rgb, other.a) * tint.rgb;
	if (bridge_map && other.a < .5 && pond(c.rgb)) a = rippled(wp, TIME);
	a = mix(a, vec3(dot(a, vec3(0.3, 0.59, 0.11))), calm);
	if (cave > 0.0) {
		float l = dot(a, vec3(0.3, 0.59, 0.11));
		if (cave < 1.5) a = mix(a, vec3(l), .4) / (1.0 + 6.0 * l) * 1.8;
		else a = mix(mix(a, vec3(l), .35) / (1.0 + 9.0 * l) * 2.1, a, smoothstep(.12, .3, l));       // painted fire stays as it is
	}
	if (clouds > 0.0) {
		float k = n1(wp.xz * vec2(.16, .13) + TIME * .05) * .65 + n1(wp.xz * .37 - TIME * .03) * .35;
		a *= mix(1.0, .70, clouds * smoothstep(.46, .66, k));
	}
	a = at_edge(windy(a, wp, TIME), wp);
	ALBEDO = laid_over(a, wp); ROUGHNESS = 1.0;
	bool air = bridge_map && sky(mix(c.rgb, other.rgb, other.a));
	EMISSION = air ? ALBEDO * vec3(.84, .80, .83) * (1.0 - gloom) : lit_panes(c.rgb, wp) + ALBEDO * marked(wp) * marks_glow;
	if (air) ALBEDO = vec3(0.0);
#ifdef SEE_THROUGH
	ALPHA = 0.4;
#endif
	if (bump > 0.0) {
		vec2 e = 1.0 / vec2(textureSize(relief, 0));
		float gu = textureGrad(relief, from + vec2(e.x, 0), dx, dy).r - textureGrad(relief, from - vec2(e.x, 0), dx, dy).r;
		float gv = textureGrad(relief, from + vec2(0, e.y), dx, dy).r - textureGrad(relief, from - vec2(0, e.y), dx, dy).r;
		vec3 N = normalize(NORMAL), px = dFdx(VERTEX), py = dFdy(VERTEX);
		vec3 q1 = cross(py, N), q0 = cross(N, px);
		vec3 T = q1 * dx.x + q0 * dy.x, B = q1 * dx.y + q0 * dy.y;
		float s = inversesqrt(max(max(dot(T, T), dot(B, B)), 1e-20));
		NORMAL = normalize(N - (T * gu + B * gv) * s * sign(dot(cross(px, py), N)) * bump * (1.0 - other.a) * smooth_seam(wp));
	}
}
