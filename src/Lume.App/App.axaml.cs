using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Lume.App.Services;
using Lume.App.ViewModels;
using Lume.App.Views;
using Lume.Core.Projects;

namespace Lume.App;

public partial class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var window = new MainWindow();
            var main = new MainViewModel(new ProjectStore(ProjectStore.DefaultFolder), new Dialogs(window));
            window.DataContext = main;
            window.Closing += (_, _) => main.SaveNow();
            desktop.MainWindow = window;
            if (desktop.Args is [var file, ..] && File.Exists(file)) main.OpenCommand.Execute(file);
        }
        base.OnFrameworkInitializationCompleted();
    }
}
