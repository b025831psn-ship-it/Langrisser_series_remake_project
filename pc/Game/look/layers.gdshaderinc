// Needs edge.gdshaderinc before it.
// What the original lays over its map: pale cells that cannot be chosen, and the command range in the colour of its side.
uniform sampler2D layers : filter_nearest, repeat_disable, hint_default_black;     // red: pale, green: command range, blue: where enemies can strike
uniform vec2 layers_size = vec2(1.0);                       // in cells
uniform vec4 threat_color : source_color = vec4(0.0);
uniform vec4 range_color : source_color = vec4(0.0);        // alpha: how strong
uniform vec3 ground_tint = vec3(0.0);                       // what a spell adds, as the Saturn's colour offset does
uniform sampler2D patches : source_color, filter_nearest, repeat_disable, hint_default_transparent;    // cells whose picture an event has changed
uniform float dim = 0.0;
uniform float pale_tone = 0.925;                           // darker at night (MapMood.cs), or half the map would glare
uniform bool choosing = false;                             // some cells are pale now
// The land beyond the edge cannot be chosen either; the pale veil thins out there instead of ending in a line.
float pale_at(vec2 at, float here) {
	float d = past(at);
	return choosing && edge_look > 0 && !indoor && d > 0.0 ? 1.0 - smoothstep(0.0, 5.0, d) : step(0.5, here);
}
vec4 patch_at(vec3 world) {
	vec3 p = world / vec3(1.0, 1.41421, 1.41421);
	vec2 cell = vec2(p.x, p.z - p.y) / layers_size;
	return any(lessThan(cell, vec2(0.0))) || any(greaterThan(cell, vec2(1.0))) ? vec4(0.0) : textureLod(patches, cell, 0.0);
}
vec3 laid_over(vec3 a, vec3 world) {
	a = pow(clamp(pow(max(a, vec3(0.0)), vec3(1.0 / 2.2)) + ground_tint, 0.0, 1.0), vec3(2.2));
	vec3 p = world / vec3(1.0, 1.41421, 1.41421);           // the stage is stretched like this
	vec2 cell = vec2(p.x, p.z - p.y) / layers_size;         // the art is slanted: what is higher is drawn further up
	bool there = all(greaterThanEqual(cell, vec2(0.0))) && all(lessThanEqual(cell, vec2(1.0)));
	vec3 l = there ? textureLod(layers, cell, 0.0).rgb : vec3(0.0);
	vec3 seen = pow(max(a, vec3(0.0)), vec3(1.0 / 2.2));    // the original mixes the colours as they are seen
	seen = mix(seen, vec3(pale_tone), 0.5 * pale_at(cell * layers_size, l.r));
	seen = mix(seen, pow(threat_color.rgb, vec3(1.0 / 2.2)), threat_color.a * step(0.5, l.b));
	seen = mix(seen, pow(range_color.rgb, vec3(1.0 / 2.2)), range_color.a * step(0.5, l.g));
	return pow(max(seen - dim, vec3(0.0)), vec3(2.2));
}
// How much of a mark lies here: 0 to 1. Pale cells count little, they are bright enough.
float marked(vec3 world) {
	vec3 p = world / vec3(1.0, 1.41421, 1.41421);
	vec2 cell = vec2(p.x, p.z - p.y) / layers_size;
	bool there = all(greaterThanEqual(cell, vec2(0.0))) && all(lessThanEqual(cell, vec2(1.0)));
	vec3 l = there ? step(vec3(0.5), textureLod(layers, cell, 0.0).rgb) : vec3(0.0);
	return max(max(.15 * pale_at(cell * layers_size, l.r), threat_color.a * l.b), range_color.a * l.g);
}
