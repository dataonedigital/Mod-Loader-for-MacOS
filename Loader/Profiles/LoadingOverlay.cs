using Godot;
namespace MelvorModLoader.Profiles;
// Full-screen cover shown while the game restarts into another mod profile.
internal sealed class LoadingOverlay
{
    CanvasLayer? _layer;
    public LoadingOverlay(SceneTree tree, string title, string detail)
    {
        _layer = new CanvasLayer { Layer = 200, Name = "LoaderLoadingOverlay" };
        var background = new ColorRect { Color = new Color(0.05f, 0.06f, 0.09f, 1f), MouseFilter = Control.MouseFilterEnum.Stop };
        background.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _layer.AddChild(background);
        var text = new Label
        {
            Text = title + "\n" + detail,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
        };
        text.AddThemeFontSizeOverride("font_size", 32);
        text.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _layer.AddChild(text);
        tree.Root.AddChild(_layer);
        // Failsafe: never leave the player stuck behind the cover.
        tree.CreateTimer(45).Timeout += Hide;
    }
    public void HideAfter(double seconds)
    {
        if (_layer != null && GodotObject.IsInstanceValid(_layer))
            _layer.GetTree().CreateTimer(seconds).Timeout += Hide;
    }
    public void Hide()
    {
        if (_layer != null && GodotObject.IsInstanceValid(_layer)) _layer.QueueFree();
        _layer = null;
    }
}
