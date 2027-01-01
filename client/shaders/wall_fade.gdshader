shader_type spatial;
render_mode unshaded, shadows_disabled, specular_disabled, blend_mix, depth_draw_opaque;

uniform vec4 albedo_color : source_color = vec4(0.22, 0.22, 0.24, 1.0);
uniform bool fade = false;
uniform float fade_alpha = 0.25;

void fragment() {
	ALBEDO = albedo_color.rgb;
	ALPHA = fade ? fade_alpha : 1.0;
}
