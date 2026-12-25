// A bird of dots, four pictures of its wings.
shader_type spatial;
render_mode unshaded, cull_disabled, shadows_disabled;
uniform sampler2D picture : source_color, filter_nearest;
uniform float frame = 0.0;
uniform vec3 bright = vec3(1.0);
void fragment() {
	vec4 c = texture(picture, vec2((UV.x + frame) / 4.0, UV.y));
	if (c.a < .5) discard;
	ALBEDO = c.rgb * bright;
}
