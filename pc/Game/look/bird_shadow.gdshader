shader_type spatial;
render_mode unshaded, cull_disabled, shadows_disabled, depth_draw_never;
uniform sampler2D picture : source_color, filter_nearest;
uniform float frame = 0.0;
void fragment() { ALBEDO = vec3(0.0); ALPHA = .26 * step(.5, texture(picture, vec2((UV.x + frame) / 9.0, UV.y)).a); }
