shader_type canvas_item;
uniform sampler2D screen : hint_screen_texture, filter_linear_mipmap;
void fragment() {
	float k = 1.43 * (smoothstep(0.80, 1.0, 1.0 - SCREEN_UV.y) + smoothstep(0.86, 1.0, SCREEN_UV.y));
	vec3 c = textureLod(screen, SCREEN_UV, 0.0).rgb;
	if (k > 0.05) { c = vec3(0.0);
		for (int i = 0; i < 16; i++) { float r = sqrt((float(i) + 0.5) / 16.0), t = float(i) * 2.399963;
		c += textureLod(screen, SCREEN_UV + vec2(cos(t), sin(t)) * r * k * SCREEN_PIXEL_SIZE, 0.0).rgb; }
	c /= 16.0; }
	vec2 d = SCREEN_UV - 0.5;
	float l = dot(c, vec3(0.3, 0.59, 0.11));
	c = mix(vec3(l), c, 1.04);
	c = mix(c, c * c * (3.0 - 2.0 * c), .28);                       // a little more contrast
	c *= mix(vec3(.95, .99, 1.07), vec3(1.05, 1.01, .94), smoothstep(.12, .6, l));   // cool shade, warm light
	COLOR = vec4(c * (1.05 - 0.55 * dot(d, d)), 1.0);
}
