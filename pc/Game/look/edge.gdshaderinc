// Where the map ends (StageEdge.cs). 0: as it was, 1: the land goes on and sinks into the dark.
uniform int edge_look = 0;
uniform vec4 inside = vec4(0.0);                // x0 z0 x1 z1 of the map in cells
uniform bool own = true;                        // what belongs to the map itself stays bright where it leans over the edge
uniform bool indoor = false;
uniform bool gorge = false;                    // scenario 8: its foot sinks into the dark, and beside it the two bridges are not seen once more
uniform float edge_dark = 1.0;                  // 0 while the camera is down among the figures and sees the horizon
// Cells from the edge, outside is positive; round at the corners.
float past(vec2 at) {
	vec2 d = max(inside.xy - at, at - inside.zw);
	return length(max(d, vec2(0.0))) + min(max(d.x, d.y), 0.0);
}
// The relief of the picture's outermost dots would draw a line along the edge.
float smooth_seam(vec3 world) { return edge_look == 0 || indoor ? 1.0 : smoothstep(.05, .12, abs(past(world.xz / vec2(1.0, 1.41421)))); }
vec3 at_edge(vec3 c, vec3 world) {
	if (edge_look == 0) return c;
	vec3 p = world / vec3(1.0, 1.41421, 1.41421);
	if (indoor)                                 // the outermost cell sinks into the dark; walls count where they are drawn
		return c * smoothstep(-.1, 1.5, -past(vec2(p.x, p.z - p.y)));
	float reach = 6.0;
	if (gorge) {
		float row = p.z - p.y;
		c *= smoothstep(-.1, 1.8, inside.w - row);
		reach = mix(6.0, 1.1, smoothstep(9.0, 14.0, row));
	}
	float d = past(p.xz);
	if (own || d <= 0.0) return c;
	float left = 1.0 - smoothstep(0.0, reach, d);
	return mix(vec3(dot(c, vec3(.3, .59, .11))), c, .8) * mix(vec3(1.0), vec3(.40, .45, .52) * left, edge_dark);
}
