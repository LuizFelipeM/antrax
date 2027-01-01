shader_type spatial;
render_mode unshaded, shadows_disabled, specular_disabled;

uniform sampler2D albedo_tex : source_color, filter_nearest;
uniform vec4 team_color = vec4(1.0, 1.0, 1.0, 1.0);
uniform float team_mix = 0.68;
uniform float lift_gamma = 0.48;
uniform float body_gain = 1.08;
uniform bool clip_sight = false;
uniform vec2 viewer_xz = vec2(0.0, 0.0);
uniform int wall_count = 0;
uniform vec4 walls[64];

varying vec3 world_pos;

bool clip_axis(float origin, float dir, float lo, float hi, inout float near_hit, inout float far_hit) {
	if (abs(dir) < 0.000000000001) {
		return origin >= lo && origin <= hi;
	}
	float a = (lo - origin) / dir;
	float b = (hi - origin) / dir;
	near_hit = max(near_hit, min(a, b));
	far_hit = min(far_hit, max(a, b));
	return near_hit <= far_hit;
}

bool wall_hit(vec2 from, vec2 to) {
	vec2 delta = to - from;
	float len = length(delta);
	if (len <= 0.000001) {
		return false;
	}
	vec2 dir = delta / len;
	for (int i = 0; i < wall_count; i++) {
		vec4 box = walls[i];
		float near_hit = -1.0e20;
		float far_hit = 1.0e20;
		if (!clip_axis(from.x, dir.x, box.x, box.y, near_hit, far_hit)) {
			continue;
		}
		if (!clip_axis(from.y, dir.y, box.z, box.w, near_hit, far_hit)) {
			continue;
		}
		if (far_hit < 0.0) {
			continue;
		}
		float entry = max(0.0, near_hit);
		if (entry < len - 0.000001) {
			return true;
		}
	}
	return false;
}

void vertex() {
	world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
	if (clip_sight && wall_hit(viewer_xz, world_pos.xz)) {
		discard;
	}
	// source_color already returns linear texels. Lift the dark Quaternius
	// costume, then multiply by a team color mixed toward white so skin,
	// cloth, armor, and held weapons stay visible.
	vec4 tex = texture(albedo_tex, UV);
	vec3 lifted = min(pow(max(tex.rgb, vec3(0.0)), vec3(lift_gamma)) * body_gain, vec3(1.0));
	vec3 tint = mix(vec3(1.0), team_color.rgb, team_mix);
	ALBEDO = clamp(lifted * tint, 0.0, 1.0);
	// Leave the alpha channel unwritten. Writing it moves the body onto
	// Godot's transparent pipeline, and the Compatibility renderer then
	// blends the floor through Brakk, Vexa, and Oryn even when every
	// sampled texel is fully opaque.
}
