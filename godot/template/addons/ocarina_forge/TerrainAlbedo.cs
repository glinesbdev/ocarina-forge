using Godot;

namespace OcarinaForge.Generated;

/// <summary>
/// Builds the terrain <see cref="Texture2DArray"/> from the layer PNGs.
/// <c>ResourceSaver</c> writes a <c>Texture2DArray</c> whose images are null on the next load
/// (<c>img.is_null()</c>, <c>_create_from_images != OK</c>), which is the editor's magenta checker.
/// The PNGs are the copy that survives. This runs in the editor and at play.
/// </summary>
[Tool]
public partial class TerrainAlbedo : MeshInstance3D
{
    public override void _EnterTree() => Bind();

    /// <summary>
    /// A hidden occluder hides nothing behind it. The editor hides it for its lines, which are not drawn at play.
    /// </summary>
    public override void _Ready()
    {
        if (!Engine.IsEditorHint() && GetNodeOrNull<OccluderInstance3D>("../TerrainOccluder") is { } occluder)
            occluder.Visible = true;
    }

    public void Bind()
    {
        if (MaterialOverride is not ShaderMaterial material || Mesh is not { } mesh) return;
        string directory = mesh.ResourcePath.GetBaseDir();
        var images = new Godot.Collections.Array<Image>();
        for (int i = 0; ; i++)
        {
            string disk = ProjectSettings.GlobalizePath($"{directory}/layer_{i}.png");
            if (!File.Exists(disk)) break;
            var image = Image.LoadFromFile(disk);
            if (image is null || image.IsEmpty()) break;
            if (image.GetFormat() != Image.Format.Rgba8) image.Convert(Image.Format.Rgba8);
            if (!image.HasMipmaps()) image.GenerateMipmaps();
            images.Add(image);
        }
        if (images.Count == 0) return;
        var array = new Texture2DArray();
        if (array.CreateFromImages(images) != Error.Ok) return;
        material.SetShaderParameter("albedo", array);
    }
}
