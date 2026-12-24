shader_type canvas_item;
#include "hole.gdshaderinc"
void fragment() {
	COLOR.a *= seen(SCREEN_UV, SCREEN_PIXEL_SIZE);
}
