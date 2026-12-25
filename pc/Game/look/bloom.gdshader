shader_type canvas_item;
render_mode blend_add, unshaded;
// What shines: the dots themselves once more, and around them their own light.
uniform sampler2D screen_texture : hint_screen_texture, repeat_disable, filter_linear_mipmap;
uniform float core = 0.5;
uniform float glow = 0.6;
void fragment() {
	vec3 c = textureLod(screen_texture, SCREEN_UV, 0.0).rgb * core;
	c += (textureLod(screen_texture, SCREEN_UV, 2.5).rgb * .55 + textureLod(screen_texture, SCREEN_UV, 4.0).rgb * .65
		+ textureLod(screen_texture, SCREEN_UV, 5.2).rgb * .6 + textureLod(screen_texture, SCREEN_UV, 6.2).rgb * .4) * glow;
	COLOR = vec4(c, 1.0);
}
