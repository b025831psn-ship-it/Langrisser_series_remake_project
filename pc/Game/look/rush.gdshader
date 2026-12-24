shader_type canvas_item;
// the camera races forward: everything is drawn out from the middle
uniform sampler2D screen : hint_screen_texture, filter_linear;
uniform float force = 0.0;
uniform vec2 middle = vec2(0.5, 0.5);
void fragment() {
	vec2 way = (SCREEN_UV - middle) * force;
	float grain = fract(52.9829189 * fract(dot(FRAGCOORD.xy, vec2(0.06711056, 0.00583715))));
	vec3 c = vec3(0.0);
	for (int i = 0; i < 12; i++)
		c += textureLod(screen, SCREEN_UV - way * (float(i) + grain) / 12.0, 0.0).rgb;
	COLOR = vec4(c / 12.0, 1.0);
}
