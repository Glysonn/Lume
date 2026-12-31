using Avalonia.Controls;
using Avalonia.Input;
using Lume.App.ViewModels;

namespace Lume.App.Views;

public partial class ReadView : UserControl
{
    private ReadViewModel? _model;
    private Window? _window;

    public ReadView()
    {
        InitializeComponent();
        Reader.PlaceChanged += place => _model?.At(place);
        Reader.KeyAction += Act;
        Previous.Click += (_, _) => Act("prev");
        Next.Click += (_, _) => Act("next");
        Full.Click += (_, _) => Act("full");
        KeyDown += (_, e) =>
        {
            var action = e.Key switch { Key.Left or Key.PageUp => "prev", Key.Right or Key.PageDown or Key.Space => "next", Key.F11 => "full", Key.Escape => "esc", _ => null };
            if (action is null || e.Source is TextBox or Slider or ListBoxItem or ComboBox) return;
            e.Handled = true;
            Act(action);
        };
        AttachedToVisualTree += (_, _) => { _window = TopLevel.GetTopLevel(this) as Window; Focus(); };
        DetachedFromVisualTree += (_, _) => Leave();
        DataContextChanged += (_, _) => Bind();
    }

    private void Act(string action)
    {
        switch (action)
        {
            case "prev": Reader.Turn(-1); break;
            case "next": Reader.Turn(1); break;
            case "full" when _window is not null:
                var full = _window.WindowState == WindowState.FullScreen;
                _window.WindowState = full ? WindowState.Maximized : WindowState.FullScreen;
                Full.Content = full ? "Tela cheia" : "Sair da tela cheia";
                _model?.FullScreen(!full);
                break;
            case "esc":
                if (_window?.WindowState == WindowState.FullScreen) Act("full");
                break;
        }
    }

    private void Leave()
    {
        if (_window?.WindowState != WindowState.FullScreen) return;
        _window.WindowState = WindowState.Maximized;
        _model?.FullScreen(false);
    }

    private void Bind()
    {
        _model = DataContext as ReadViewModel;
        if (_model is null) return;
        Reader.Prefs = _model.Comfort.Prefs;
        _model.Comfort.Changed += () => Reader.Apply(_model.Comfort.Prefs);
        _model.HitRequested += hit => Reader.ShowHit(_model.Book, hit);
        _model.PlaceRequested += place => Reader.ShowPlace(_model.Book, place);
        _model.CurrentPage = Reader.CurrentPage;
        Reader.ShowPlace(_model.Book, _model.Start ?? new(0, 0));
    }
}
