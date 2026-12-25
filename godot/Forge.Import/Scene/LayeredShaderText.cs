namespace OcarinaForge.Import;

/// <summary>
/// Forge's own shader for a <see cref="MaterialMix"/>. The colour math follows what the game's compiled shaders do
/// (docs/formats/materials-and-textures.md, "Model shaders"); light, wetness and normals are left to Godot. COLOR is
/// <see cref="ImportedPart.MixColours"/>. One shader serves every kind: a material only turns its own steps on, and
/// the choice is the same for all of its pixels.
/// </summary>
public static class LayeredShaderText
{
    /// <param name="masked">For a part cut out where its base picture is see-through.</param>
    public static string Code(bool doubleSided, bool masked = false) =>
        "// Written by Ocarina Forge. It is written again when it is changed.\nshader_type spatial;\nrender_mode "
        + (doubleSided ? "cull_disabled" : "cull_back") + ";\n"
        + (masked ? Body.Replace("ROUGHNESS = 0.85;", "ROUGHNESS = 0.85;\n    ALPHA = base.a;\n    ALPHA_SCISSOR_THRESHOLD = 0.5;", StringComparison.Ordinal) : Body);

    const string Body = """

        uniform sampler2D base_picture : source_color, repeat_enable, filter_linear_mipmap;
        uniform vec3 base_tint = vec3(1.0);
        uniform vec3 base_u = vec3(1.0, 0.0, 0.0);
        uniform vec3 base_v = vec3(0.0, 1.0, 0.0);

        group_uniforms second_picture;
        uniform bool use_over = false;
        // Laid over by its own alpha, or by the painted one, on the second set of coordinates.
        uniform bool use_cover = false;
        uniform bool cover_by_paint = false;
        uniform sampler2D over_picture : source_color, repeat_enable, filter_linear_mipmap;
        uniform vec3 over_tint = vec3(1.0);
        uniform vec3 over_u = vec3(1.0, 0.0, 0.0);
        uniform vec3 over_v = vec3(0.0, 1.0, 0.0);
        // Heights are in blue, or in the alpha of a ground picture. A material without one gets a flat middle.
        uniform sampler2D base_height : repeat_enable, filter_linear_mipmap;
        uniform sampler2D over_height : repeat_enable, filter_linear_mipmap;
        uniform bool use_base_height = false;
        uniform bool use_over_height = false;
        uniform bool base_height_in_alpha = false;
        uniform bool over_height_in_alpha = false;
        // Threshold, softness, and how far the upper height and the painted mask move the threshold.
        uniform vec4 blend = vec4(0.5, 0.2, 0.0, 0.0);

        group_uniforms patches;
        uniform bool use_patches = false;
        uniform vec3 patch_first = vec3(1.0);
        uniform vec3 patch_second = vec3(1.0);
        uniform vec4 patch_edge = vec4(0.0, 0.2, 0.0, 0.0);

        group_uniforms dirt;
        uniform bool use_dirt = false;
        uniform bool use_dirt_edges = false;
        uniform bool use_paint = false;
        // Where the dirt is, or where the paint is.
        uniform sampler2D noise : repeat_enable, filter_linear_mipmap;
        uniform vec3 noise_u = vec3(1.0, 0.0, 0.0);
        uniform vec3 noise_v = vec3(0.0, 1.0, 0.0);
        uniform vec3 dirt_low = vec3(0.5);
        uniform vec3 dirt_high = vec3(0.5);
        uniform vec4 dirt_levels = vec4(0.0, 1.0, 0.0, 1.0);
        uniform float dirt_amount = 0.0;
        uniform vec3 edge_high = vec3(0.5);
        uniform vec3 edge_low = vec3(0.5);

        // How far a height is above an edge: 0 at the edge, 1 once it is the softness above it.
        float above(float height, float edge, float softness) {
            return clamp((height - edge) / softness, 0.0, 1.0);
        }

        vec3 overlay(vec3 under, vec3 on) {
            return mix(2.0 * under * on, 1.0 - 2.0 * (1.0 - under) * (1.0 - on), step(vec3(0.5), under));
        }

        void fragment() {
            vec3 at = vec3(UV, 1.0);
            vec2 base_at = vec2(dot(base_u, at), dot(base_v, at));
            vec2 noise_at = vec2(dot(noise_u, at), dot(noise_v, at));
            vec4 base = texture(base_picture, base_at);
            vec3 colour = base.rgb * base_tint;
            if (use_cover) {
                vec3 second_at = vec3(UV2, 1.0);
                vec4 cover = texture(over_picture, vec2(dot(over_u, second_at), dot(over_v, second_at)));
                colour = mix(colour, cover.rgb * over_tint, cover_by_paint ? COLOR.a : cover.a);
            }
            if (use_over) {
                vec2 over_at = vec2(dot(over_u, at), dot(over_v, at));
                vec4 low_picture = texture(base_height, base_at);
                vec4 high_picture = texture(over_height, over_at);
                float low = use_base_height ? (base_height_in_alpha ? low_picture.a : low_picture.b) : 0.5;
                float high = use_over_height ? (over_height_in_alpha ? high_picture.a : high_picture.b) : 0.5;
                float edge = blend.x + (high - 0.5) * blend.z + (COLOR.r - 0.5) * blend.w;
                colour = mix(texture(over_picture, over_at).rgb * over_tint, colour, above(low, edge, blend.y));
                if (use_patches) {
                    float height = max(low, edge);
                    float second = patch_edge.x + (COLOR.a - 0.5) * patch_edge.z;
                    colour *= mix(patch_first, vec3(1.0), above(height, second + patch_edge.w, patch_edge.y));
                    colour *= mix(patch_second, vec3(1.0), above(height, second, patch_edge.y));
                }
            }
            if (use_dirt) {
                float spread = (texture(noise, noise_at).r - dirt_levels.x) / (dirt_levels.y - dirt_levels.x);
                float grain = min(max(spread * (dirt_levels.w - dirt_levels.z) + dirt_levels.z, dirt_levels.z), dirt_levels.w);
                vec3 dirt = mix(vec3(0.5), mix(dirt_low, dirt_high, grain), dirt_amount);
                dirt = mix(vec3(0.5), dirt, COLOR.g);
                if (use_dirt_edges) {
                    float side = COLOR.b * 2.0 - 1.0;
                    dirt = side > 0.0 ? mix(dirt, mix(vec3(0.5), edge_high, grain), side) : mix(dirt, mix(edge_low, vec3(0.5), grain), -side);
                }
                colour = overlay(clamp(colour, vec3(0.0), vec3(1.0)), dirt);
            }
            if (use_paint) colour *= mix(vec3(1.0), COLOR.rgb, texture(noise, noise_at).r);
            ALBEDO = max(colour, vec3(0.0));
            ROUGHNESS = 0.85;
        }
        """;
}
