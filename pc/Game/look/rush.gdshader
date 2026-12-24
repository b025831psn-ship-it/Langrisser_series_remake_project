shader_type canvas_item;
// everything is drawn into one point: turned about it, pulled towards it and drawn out; before that a blow runs outwards from it
uniform sampler2D screen : hint_screen_texture, filter_linear, repeat_disable;
uniform float force = 0.0;
uniform float turn = 0.0;
uniform float pull = 0.0;
uniform float ring = 0.0;       // how far the blow has come
uniform float blow = 0.0;       // its strength
uniform vec2 shake = vec2(0.0);
uniform vec2 middle = vec2(0.5, 0.5);
void fragment() {
	vec2 wide = vec2(SCREEN_PIXEL_SIZE.y / SCREEN_PIXEL_SIZE.x, 1.0);
	vec2 off = (SCREEN_UV - middle) * wide;
	float far = length(off);
	float near = exp(-far * far * 7.0);
	float angle = turn * near;
	off = mat2(vec2(cos(angle), -sin(angle)), vec2(sin(angle), cos(angle))) * off * (1.0 + pull * near);
	float front = (far - ring) / 0.07;
	off -= off / max(far, 0.001) * blow * exp(-front * front);
	vec2 from = middle + off / wide + shake;
	vec2 way = (from - middle) * force;
	float grain = fract(52.9829189 * fract(dot(FRAGCOORD.xy, vec2(0.06711056, 0.00583715))));
	vec3 c = vec3(0.0);
	for (int i = 0; i < 12; i++)
		c += textureLod(screen, from - way * (float(i) + grain) / 12.0, 0.0).rgb;
	COLOR = vec4(c / 12.0, 1.0);
}
