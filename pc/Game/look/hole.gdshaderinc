// Something is seen through a hole that grows about a point of the screen; at the usual size of 10 all of it.
uniform vec2 hole_middle = vec2(0.5, 0.5);
uniform float hole = 10.0;
float seen(vec2 at, vec2 pixel) {
	return 1.0 - smoothstep(hole * 0.6, hole, length((at - hole_middle) * vec2(pixel.y / pixel.x, 1.0)));
}
