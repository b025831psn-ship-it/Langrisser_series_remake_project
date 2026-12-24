shader_type canvas_item;
render_mode blend_add;
// Beams of light that fall into the scene from above, over figures too, but weak.
#include "hole.gdshaderinc"
uniform vec3 colour = vec3(0.0);
uniform vec2 sun = vec2(230.0, 10.0);
uniform float time = 0.0;
uniform float floor_at = 112.0;
float hash(float n) { return fract(sin(n) * 43758.5453); }
float wave(float x) { float i = floor(x), f = fract(x); f = f * f * (3.0 - 2.0 * f); return mix(hash(i), hash(i + 1.0), f); }
void fragment() {
	vec2 s = UV * vec2(320.0, 136.0);
	vec2 d = s - vec2(sun.x, -60.0);
	float a = d.x / d.y;
	float rays = wave(a * 13.0 + time * .10 + 40.0) * .65 + wave(a * 31.0 - time * .16 + 90.0) * .35;
	rays = smoothstep(.45, .85, rays);
	float down = smoothstep(floor_at + 12.0, 30.0, s.y) * smoothstep(1.7, .3, abs(a));
	COLOR = vec4(colour * rays * down * COLOR.a * seen(SCREEN_UV, SCREEN_PIXEL_SIZE), 1.0);
}
