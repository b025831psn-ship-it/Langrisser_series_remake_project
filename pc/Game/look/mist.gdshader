// A layer of mist over land and water. Figures count as nearer than it and stay clear; it opens over pale cells and ranges.
shader_type spatial;
render_mode unshaded, cull_disabled, shadows_disabled, depth_draw_never;
#include "edge.gdshaderinc"
#include "layers.gdshaderinc"
uniform sampler2D depth : hint_depth_texture, filter_nearest;
uniform vec3 color : source_color = vec3(.78, .84, .9);
uniform float strength = .5;
uniform float drift = 1.0;
varying vec3 wp;
float h(vec2 i) { uvec2 q = uvec2(ivec2(floor(i + .5))) * uvec2(1597334673u, 3812015801u); return float((q.x ^ q.y) * 1597334673u >> 8u) / 16777216.0; }
float n(vec2 x) { vec2 i = floor(x), f = fract(x); f = f * f * (3.0 - 2.0 * f);
	return mix(mix(h(i), h(i + vec2(1, 0)), f.x), mix(h(i + vec2(0, 1)), h(i + vec2(1, 1)), f.x), f.y); }
void vertex() { wp = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz; }
void fragment() {
	vec2 at = floor(wp.xz * vec2(12.0, 8.5)) / vec2(12.0, 8.5) * vec2(.17, .2) + vec2(TIME * .055 * drift, wp.y * 3.1);
	float k = n(at) * .5 + n(at * 2.3 + vec2(-TIME * .05, 4.0)) * .3 + n(at * 5.1 + TIME * .07) * .2;
	float a = smoothstep(.34, .74, k);
	float there = texture(depth, SCREEN_UV).r;
	vec4 behind = INV_PROJECTION_MATRIX * vec4(SCREEN_UV * 2.0 - 1.0, there, 1.0);
	a *= smoothstep(0.0, .9, VERTEX.z - behind.z / behind.w);          // no hard edge where it meets a wall
	a *= mix(1.0, .55, smoothstep(.25, .75, SCREEN_UV.y));               // thicker in the distance
	if (indoor) a *= smoothstep(-.1, 1.5, -past(wp.xz / vec2(1.0, 1.41421)));      // none in the dark around the rooms
	if (indoor && there <= 0.0) a = 0.0;                                  // nor where nothing stands behind it at all
	vec3 ground = (INV_VIEW_MATRIX * vec4(behind.xyz / behind.w, 1.0)).xyz;      // what is seen through it: there the marks lie
	ALBEDO = color * (1.0 - dim); ALPHA = a * strength * (1.0 - .8 * smoothstep(0.0, .1, marked(ground)));
}
