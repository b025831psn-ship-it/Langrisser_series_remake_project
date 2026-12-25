// Drops as thin streaks; they fall through a box that goes with the view.
shader_type spatial;
render_mode unshaded, cull_disabled, shadows_disabled, depth_draw_never;
uniform vec3 middle = vec3(0.0);
uniform vec3 box = vec3(26.0, 11.0, 24.0);
uniform vec2 slant = vec2(-.22, .05);
uniform float strength = .34;
varying float faint;
float h(float n) { return fract(sin(n * 127.1 + 3.7) * 43758.5453); }
void vertex() {
	float id = float(INSTANCE_ID), speed = 17.0 + 5.0 * h(id + 9.0);
	vec3 way = normalize(vec3(slant.x, -1.0, slant.y));
	vec3 at = vec3(h(id), h(id + 71.0), h(id + 143.0)) + way * TIME * speed / box;
	at = fract(at - middle / box) * box + middle - box * vec3(.5, 0.0, .5);
	faint = .5 + .5 * h(id + 31.0);
	at += -way * VERTEX.y * (.8 + .5 * faint) + vec3(VERTEX.x, 0.0, 0.0);
	POSITION = PROJECTION_MATRIX * VIEW_MATRIX * vec4(at, 1.0);
}
void fragment() { ALBEDO = vec3(.62, .74, .92); ALPHA = strength * faint * smoothstep(0.0, .5, 1.0 - UV.y); }
