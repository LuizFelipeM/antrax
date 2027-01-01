shader_type spatial;
render_mode unshaded, shadows_disabled, specular_disabled, cull_disabled, depth_test_disabled;

uniform vec4 albedo_color : source_color = vec4(1.0, 1.0, 1.0, 1.0);
uniform sampler2D albedo_tex : source_color, filter_nearest;
uniform bool use_texture = false;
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
	vec4 color = albedo_color;
	if (use_texture) {
		color *= texture(albedo_tex, UV);
	}
	ALBEDO = color.rgb;
	ALPHA = color.a;
}
