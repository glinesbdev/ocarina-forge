namespace OcarinaForge.Import;

/// <summary>
/// Terrain blend shader. UV2.x is a vertex's MaterialAlb layer, UV2.y is its other layer, COLOR.r is the blend toward
/// the other layer, and COLOR.g is which of its triangle's three corners it is (0, 0.5 or 1). A layer below 0 is the flat
/// earth colour. A pixel mixes the materials of all three corners by how near each is. A layer number cannot be
/// interpolated as it is: each corner has a slot of its own, and a slot's value over its weight is the number again.
/// A material lies on the ground from above, and on steep ground from the side it faces, or a cliff would be streaks.
/// </summary>
public static class TerrainShaderText
{
    public const string Code = """
        shader_type spatial;
        render_mode cull_disabled;
        uniform sampler2DArray albedo : source_color, repeat_enable, filter_linear_mipmap;
        const float METRES = 8.0;
        uniform vec3 earth = vec3(0.45, 0.38, 0.22);
        varying vec3 corner;
        varying vec3 layer_a;
        varying vec3 layer_b;
        varying vec3 blend_w;
        varying vec3 place;
        varying vec3 up_or_side;
        vec3 paint(float layer, vec2 at[3], vec2 dx[3], vec2 dy[3], vec3 faces) {
            vec3 colour = vec3(0.0);
            for (int axis = 0; axis < 3; axis++)
                if (faces[axis] > 0.0) colour += textureGrad(albedo, vec3(at[axis], layer), dx[axis], dy[axis]).rgb * faces[axis];
            return colour;
        }
        void vertex() {
            place = VERTEX / METRES;
            up_or_side = NORMAL;
            int slot = int(round(COLOR.g * 2.0));
            corner = vec3(slot == 0 ? 1.0 : 0.0, slot == 1 ? 1.0 : 0.0, slot == 2 ? 1.0 : 0.0);
            layer_a = corner * UV2.x;
            layer_b = corner * UV2.y;
            blend_w = corner * COLOR.r;
        }
        void fragment() {
            vec3 faces = pow(abs(normalize(up_or_side)), vec3(6.0));
            faces = max(faces / (faces.x + faces.y + faces.z) - 0.05, 0.0);
            faces /= faces.x + faces.y + faces.z;
            vec2 at[3] = { vec2(place.z, -place.y), place.xz, vec2(place.x, -place.y) };
            vec2 dx[3] = { dFdx(at[0]), dFdx(at[1]), dFdx(at[2]) };
            vec2 dy[3] = { dFdy(at[0]), dFdy(at[1]), dFdy(at[2]) };
            vec3 weights = corner;
            vec3 firsts = layer_a;
            vec3 seconds = layer_b;
            vec3 blends = blend_w;
            vec3 colour = vec3(0.0);
            float total = 0.0;
            for (int i = 0; i < 3; i++) {
                float weight = weights[i];
                if (weight < 0.004) continue;
                int first = int(round(firsts[i] / weight));
                int second = int(round(seconds[i] / weight));
                float blend = clamp(blends[i] / weight, 0.0, 1.0);
                vec3 primary = first < 0 ? earth : paint(float(first), at, dx, dy, faces);
                vec3 secondary = second < 0 || blend <= 0.0 ? primary : paint(float(second), at, dx, dy, faces);
                colour += mix(primary, secondary, blend) * weight;
                total += weight;
            }
            ALBEDO = colour / max(total, 0.004);
            ROUGHNESS = 1.0;
        }
        """;
}
