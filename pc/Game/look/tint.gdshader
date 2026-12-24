shader_type canvas_item;
// adds a colour to the picture; negative values darken, as the Saturn's colour offset does

uniform vec3 tint = vec3(0.0);
uniform float shift = 0.0;      // the picture has moved to the left by this part of its width; beyond its edge it is mirrored

void fragment() {
	vec4 c = texture(TEXTURE, vec2(1.0 - abs(1.0 - abs(UV.x + shift)), UV.y));
	COLOR = vec4(c.rgb, c.a * COLOR.a);
	COLOR.rgb = clamp(COLOR.rgb + tint, 0.0, 1.0);
}
