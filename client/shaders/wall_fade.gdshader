shader_type spatial;
render_mode unshaded, shadows_disabled, specular_disabled, blend_mix, depth_draw_opaque;

uniform vec4 top_color : source_color = vec4(0.40, 0.40, 0.43, 1.0);
uniform vec4 side_east_west_color : source_color = vec4(0.26, 0.26, 0.28, 1.0);
uniform vec4 side_north_south_color : source_color = vec4(0.12, 0.12, 0.14, 1.0);
uniform bool fade = false;
uniform float fade_alpha = 0.25;

varying vec3 world_normal;

vec3 face_shade(vec3 normal) {
	vec3 axis = abs(normal);
	if (axis.y >= axis.x && axis.y >= axis.z) {
		return top_color.rgb;
	}
	if (axis.x >= axis.z) {
		return side_east_west_color.rgb;
	}
	return side_north_south_color.rgb;
}

void vertex() {
	world_normal = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
}

void fragment() {
	ALBEDO = face_shade(world_normal);
	ALPHA = fade ? fade_alpha : 1.0;
}
