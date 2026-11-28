using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;

namespace OcarinaForge.Builder;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args) =>
        AppBuilder.Configure<BuilderApp>().UsePlatformDetect().StartWithClassicDesktopLifetime(args);
}

public sealed class BuilderApp : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            desktop.MainWindow = new BuilderWindow();
        base.OnFrameworkInitializationCompleted();
    }
}
