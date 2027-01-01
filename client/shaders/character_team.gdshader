shader_type spatial;
render_mode unshaded, shadows_disabled, specular_disabled;

uniform sampler2D albedo_tex : source_color, filter_nearest;
uniform vec4 team_color = vec4(1.0, 1.0, 1.0, 1.0);
uniform float team_mix = 0.68;
uniform float lift_gamma = 0.48;
uniform float body_gain = 1.08;

void fragment() {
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
