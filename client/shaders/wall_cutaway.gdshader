shader_type spatial;
render_mode unshaded, shadows_disabled, specular_disabled;

uniform vec4 albedo_color : source_color = vec4(0.22, 0.22, 0.24, 1.0);
uniform bool cutaway = false;
uniform vec3 camera_pos = vec3(0.0, 0.0, 0.0);
uniform vec3 local_feet = vec3(0.0, 0.0, 0.0);
uniform float hole_radius = 0.87;
uniform float hole_height = 2.2;

varying vec3 world_pos;

bool ray_hits_local_body(vec3 origin, vec3 dir) {
	vec3 base = local_feet;
	// Vertical cylinder around the local body, tall enough for the camera box.
	vec2 oc = origin.xz - base.xz;
	vec2 d = dir.xz;
	float a = dot(d, d);
	float b = 2.0 * dot(oc, d);
	float c = dot(oc, oc) - hole_radius * hole_radius;
	float hit_t = -1.0;
	if (a < 0.0000001) {
		if (c > 0.0) {
			return false;
		}
		hit_t = 0.0;
	} else {
		float disc = b * b - 4.0 * a * c;
		if (disc < 0.0) {
			return false;
		}
		float sqrt_disc = sqrt(disc);
		float t0 = (-b - sqrt_disc) / (2.0 * a);
		float t1 = (-b + sqrt_disc) / (2.0 * a);
		hit_t = t0 >= 0.0 ? t0 : t1;
		if (hit_t < 0.0) {
			return false;
		}
	}
	float y = origin.y + dir.y * hit_t;
	return y >= base.y && y <= base.y + hole_height;
}

void vertex() {
	world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
	if (cutaway) {
		vec3 to_frag = world_pos - camera_pos;
		float frag_dist = length(to_frag);
		if (frag_dist > 0.0001) {
			vec3 dir = to_frag / frag_dist;
			vec3 to_body = (local_feet + vec3(0.0, hole_height * 0.5, 0.0)) - camera_pos;
			if (frag_dist < length(to_body) && ray_hits_local_body(camera_pos, dir)) {
				discard;
			}
		}
	}
	ALBEDO = albedo_color.rgb;
}
