shader_type canvas_item;
// the fight is seen through a growing hole
uniform vec2 middle = vec2(0.5, 0.5);
uniform float radius = 0.0;
void fragment() {
	vec2 off = (SCREEN_UV - middle) * vec2(SCREEN_PIXEL_SIZE.y / SCREEN_PIXEL_SIZE.x, 1.0);
	COLOR.a *= 1.0 - smoothstep(radius * 0.6, radius, length(off));
}
