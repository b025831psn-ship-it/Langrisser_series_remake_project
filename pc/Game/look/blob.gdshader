shader_type spatial;
render_mode unshaded, depth_draw_never, shadows_disabled;
// as in figure.gdshader
void vertex() {
	vec4 seen = MODELVIEW_MATRIX * vec4(VERTEX, 1.0);
	POSITION = PROJECTION_MATRIX * seen;
	if (!IN_SHADOW_PASS) {
		vec4 near = PROJECTION_MATRIX * vec4(seen.xyz * min(0.08 - 1.05 / seen.z, 1.0), 1.0);
		POSITION.z = near.z / near.w * POSITION.w;
	}
}
void fragment() { float d = length(UV - .5) * 2.0; ALBEDO = vec3(0.0, 0.005, 0.02); ALPHA = .62 * pow(clamp(1.0 - d, 0.0, 1.0), 1.1); }
