shader_type canvas_item;
// The painted background of a fight, with depth and light added to it. The picture itself stays as it is; places are
// counted in the original's dots, 320 x 136 for the whole stage.
#include "hole.gdshaderinc"
uniform sampler2D picture : filter_linear, repeat_disable;
uniform float from = 0.0;            // the part of the picture shown here, and where it lies on the stage
uniform float width = 320.0;
uniform float to = 0.0;
uniform bool mirrored = false;
uniform vec4 place = vec4(0.0, 0.0, 320.0, 136.0);   // what of the stage this rectangle covers; it may go beyond it
uniform vec3 tint = vec3(0.0);       // from spells, like the shaking
uniform float shake = 0.0;
uniform float time = 0.0;
uniform float sway = 0.0;            // the eye's way to the side: what is far away moves less than the ground at the front

uniform float horizon = 48.0;        // here the ground begins
uniform float far = 1.0;             // how far away the things behind it are: 1 mountains, 0 a wall
uniform vec3 haze = vec3(.7, .8, .9);
uniform float haze_strength = .3;
uniform vec3 light = vec3(1.0);      // colour of the light on the ground, and of the shade
uniform vec3 shade = vec3(.6);
uniform vec2 sun = vec2(230.0, 10.0);
uniform vec3 sun_colour = vec3(0.0);
uniform float clouds = 0.0;
uniform float water_from = 0.0;      // rows with water, or with glowing lava
uniform float water_to = 0.0;
uniform vec3 glint = vec3(1.0);
uniform float mist = 0.0;
uniform vec4 lamps[4];               // x, y, reach, strength; they flicker
uniform vec3 lamp_colour = vec3(1.0, .6, .25);
uniform vec4 flashes[8];             // the same for whatever burns in the fight
uniform vec3 flash_colours[8];

uniform float sky_mix = 0.0;         // how much of the painted sky another one takes the place of (FightSky.cs)
uniform vec3 sky_high = vec3(0.0);
uniform vec3 sky_low = vec3(0.0);
uniform float sky_end = 200.0;
uniform float veil = 0.0;
uniform float stars = 0.0;

const vec2 STAGE = vec2(320.0, 136.0);
const float EYE_LEVEL = 104.0;       // the row that does not move: the feet of the middle rank

float hash(vec2 p) { p = fract(p * vec2(123.34, 456.21)); p += dot(p, p + 45.32); return fract(p.x * p.y); }
float noise(vec2 p) {
	vec2 i = floor(p), f = fract(p); f = f * f * (3.0 - 2.0 * f);
	return mix(mix(hash(i), hash(i + vec2(1, 0)), f.x), mix(hash(i + vec2(0, 1)), hash(i + vec2(1, 1)), f.x), f.y);
}
float cloud(vec2 p) { return noise(p) * .6 + noise(p * 2.1 + 7.3) * .28 + noise(p * 4.3 + 1.7) * .12; }

// Dots stay sharp although the picture moves by parts of a dot.
vec3 dot_at(vec2 p) {
	vec2 grid = STAGE * 2.0, u = p / STAGE * grid, w = max(fwidth(u), vec2(1e-4));
	vec2 q = floor(u - .5) + .5 + clamp((fract(u - .5) - .5) / w + .5, 0.0, 1.0);
	return textureLod(picture, clamp(q / grid, vec2(.001), vec2(.999)), 0.0).rgb;
}

void fragment() {
	vec2 s = place.xy + UV * place.zw;       // place on the stage; beyond it everything is mirrored
	s = STAGE - abs(STAGE - abs(s));
	float ground = clamp((s.y - horizon) / (STAGE.y - horizon), 0.0, 1.0);
	float beyond = 1.0 - smoothstep(horizon - 1.5, horizon + 1.5, s.y);
	float near = s.y < horizon ? -1.0 : (s.y - EYE_LEVEL) / (s.y < EYE_LEVEL ? EYE_LEVEL - horizon : 32.0);
	if (s.y < horizon) near = -1.0 - .5 * far * smoothstep(horizon, horizon - 24.0, s.y);

	float x = s.x - to + sway * near + shake;                         // mirrored at its edges, so nothing is missing there
	x = width - abs(width - abs(x));
	vec2 p = vec2(from + (mirrored ? width - x : x), s.y);
	vec3 c = dot_at(p);
	float soft = far * smoothstep(horizon + 2.0, horizon - 10.0, s.y) * .7 + smoothstep(124.0, 136.0, s.y) * 1.1;
	if (soft > .05) {
		vec3 sum = vec3(0.0);
		for (int i = 0; i < 12; i++) {
			float r = sqrt((float(i) + .5) / 12.0), t = float(i) * 2.399963;
			sum += dot_at(p + vec2(cos(t), sin(t)) * r * soft);
		}
		c = sum / 12.0;
	}

	vec3 painted = c;
	// air between here and there; blue things in the picture were painted further away already
	float blue = clamp((c.b - max(c.r, c.g * .92)) * 4.0, 0.0, 1.0);
	c = mix(c, haze, haze_strength * (beyond * (1.0 - .6 * blue) * smoothstep(-10.0, horizon, s.y) * far + (1.0 - beyond) * exp(-ground * 7.0) * .75));

	// light on the ground: bright in the middle, falling off to the front and the sides
	float l = dot(c, vec3(.3, .59, .11));
	vec2 off = (s - vec2(mix(160.0, sun.x, .35), 92.0)) / vec2(210.0, 62.0);
	float lit = clamp(1.0 - dot(off, off) * .62, 0.0, 1.0);
	if (clouds > 0.0) {
		float depth = 1.0 / (.10 + ground);
		vec2 w = vec2((s.x - 160.0) * depth * .006 + time * .10, depth * .75 + time * .03);
		float k = smoothstep(.42, .62, cloud(w));
		lit *= mix(1.0, .45, k * clouds * (1.0 - beyond));
	}
	vec3 lighting = mix(shade, light, lit);
	c *= mix(lighting, mix(vec3(1.0), light, .5), beyond * .8);
	c = mix(c, c * c * (3.0 - 2.0 * c), .22);
	if (sky_mix > 0.0) {
		float bright = dot(painted, vec3(.3, .59, .11));
		float open_ = beyond * step(s.y, sky_end) * max(smoothstep(.02, .09, painted.b - max(painted.r, painted.g * .97)), smoothstep(.55, .72, bright) * step(painted.r - .04, painted.b));
		c *= mix(vec3(1.0), light, beyond * .5 * sky_mix);          // hills and houses behind lie in the same light
		vec3 air = mix(sky_high, sky_low, smoothstep(-6.0, horizon, s.y));
		air *= .82 + .55 * bright;                                  // the painted clouds stay
		if (stars > 0.0) {
			vec2 cell = floor(s * 2.0);
			air += vec3(.75, .85, 1.0) * step(.994, hash(cell)) * (.35 + .65 * noise(vec2(time * 1.5 + cell.x, cell.y))) * smoothstep(horizon, horizon * .4, s.y) * smoothstep(.62, .4, bright);
			float moon = length(floor(s * 2.0) / 2.0 - sun);
			air = mix(air, vec3(.93, .95, .86) - .16 * step(.55, noise(s * .55)), step(moon, 6.0));
		}
		c = mix(c, air, open_ * sky_mix);
	}
	c = mix(c, haze, veil * (1.0 - beyond));
	painted = mix(c, painted, sky_mix * .7);       // fire shows the true colours again

	// the sun, or whatever shines behind
	float d = length((s - sun) * vec2(1.0, 1.25));
	c += sun_colour * (exp(-d / 46.0) * .55 + exp(-d / 14.0) * .35) * (.35 + .65 * beyond);

	if (s.y > water_from && s.y < water_to) {
		// short dashes, each row for itself; they grow longer to the front
		float deep = (floor(s.y) - water_from) / (water_to - water_from), row = floor(p.y), at = floor(p.x * 2.0) / 2.0 / (3.0 + 7.0 * deep);
		float way = hash(vec2(row, 3.1)) - .5, dash = noise(vec2(at + time * way * 1.6 + row * 17.3, floor(time * 1.5 + row * .37) + fract(time * 1.5 + row * .37)));
		bool hot = glint.r > glint.b * 2.0;
		float wet = hot ? smoothstep(.35, .5, c.r - c.b) : smoothstep(.04, .14, c.b - c.r);
		c += glint * smoothstep(.74, .90, dash) * wet * .5 * smoothstep(0.0, .06, deep) * smoothstep(1.0, .9, deep) * (.35 + .65 * exp(-abs(s.x - sun.x) / 80.0));
	}

	for (int i = 0; i < 4; i++) if (lamps[i].w > 0.0) {
		float flicker = .86 + .14 * noise(vec2(time * 6.0, float(i) * 17.0));
		float e = length((s - lamps[i].xy) * vec2(1.0, 1.15)) / lamps[i].z;
		c += (painted * 1.5 + .05) * lamp_colour * lamps[i].w * flicker * exp(-e * e * 2.2);
	}
	vec3 burst = vec3(0.0);
	for (int i = 0; i < 8; i++) if (flashes[i].w > 0.0) {
		float e = length((s - flashes[i].xy) * vec2(1.0, 1.9)) / flashes[i].z;
		burst = max(burst, flash_colours[i] * flashes[i].w * exp(-e * e * 2.0));
	}
	c += (painted * 1.5 + .03) * burst * (1.0 - .7 * beyond);

	if (mist > 0.0) {
		float m = cloud(vec2(s.x * .018 + time * .06, s.y * .05 - time * .015));
		float band = exp(-pow((s.y - horizon - 4.0) / 16.0, 2.0));
		c = mix(c, haze, mist * smoothstep(.3, .75, m) * band);
	}
	// a spell's colour lies on dark ground more thinly, so that the ground stays to be seen under it
	vec3 thin = c * (1.0 + clamp(tint, -1.0, 0.0)) + max(tint, 0.0) * mix(.35, .8, clamp(dot(light, vec3(.3, .59, .11)), 0.0, 1.0));
	c = sky_mix > 0.0 ? thin : c + tint;
	COLOR = vec4(clamp(c, 0.0, 1.0), COLOR.a * seen(SCREEN_UV, SCREEN_PIXEL_SIZE));
}
