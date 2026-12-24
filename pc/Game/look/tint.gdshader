shader_type canvas_item;
// adds a colour to the picture; negative values darken, as the Saturn's colour offset does

uniform vec3 tint = vec3(0.0);

void fragment() {
	COLOR.rgb = clamp(COLOR.rgb + tint, 0.0, 1.0);
}
