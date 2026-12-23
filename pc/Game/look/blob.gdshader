shader_type spatial;
render_mode unshaded, depth_draw_never, shadows_disabled;
void fragment() { float d = length(UV - .5) * 2.0; ALBEDO = vec3(0.0, 0.005, 0.02); ALPHA = .62 * pow(clamp(1.0 - d, 0.0, 1.0), 1.1); }
