using Avalonia;
using Velopack;

namespace Lume.App;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        // só trata a instalação e a desinstalação no Windows; não procura atualização nem usa a rede
        VelopackApp.Build().Run();
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>().UsePlatformDetect().LogToTrace();
}
