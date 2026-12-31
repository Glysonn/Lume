using System.Runtime.CompilerServices;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Lume.Core.Projects;
using Lume.Core.Reading;

namespace Lume.App.ViewModels;

/// <summary>Os controles de "Aa": cada mudança vale na hora e fica guardada.</summary>
public sealed partial class ComfortViewModel(ProjectStore store) : ObservableObject
{
    public ReadingPrefs Prefs { get; private set; } = store.LoadSettings().Reading;
    public event Action? Changed;

    public string[] Themes => ReadingPrefs.Themes;
    public string[] Fonts => ReadingPrefs.Fonts;

    public int Theme { get => Prefs.Theme; set { if (value >= 0) Set(() => Prefs.Theme = value); } }
    public int Font { get => Prefs.Font; set { if (value >= 0) Set(() => Prefs.Font = value); } }
    public double Warmth { get => Prefs.Warmth; set => Set(() => Prefs.Warmth = (int)value); }
    public double Brightness { get => Prefs.Brightness; set => Set(() => Prefs.Brightness = (int)value); }
    public double FontSize { get => Prefs.FontSize; set => Set(() => Prefs.FontSize = (int)value); }
    public double LineHeight { get => Prefs.LineHeight; set => Set(() => Prefs.LineHeight = value); }
    public double LetterSpacing { get => Prefs.LetterSpacing; set => Set(() => Prefs.LetterSpacing = (int)value); }
    public double Margin { get => Prefs.Margin; set => Set(() => Prefs.Margin = (int)value); }
    public double Width { get => Prefs.Width; set => Set(() => Prefs.Width = (int)value); }
    public bool TwoPages { get => Prefs.TwoPages; set => Set(() => Prefs.TwoPages = value); }
    public bool Justify { get => Prefs.Justify; set => Set(() => Prefs.Justify = value); }

    [RelayCommand]
    private void Reset()
    {
        Prefs = new ReadingPrefs();
        Save();
        OnPropertyChanged(string.Empty);
    }

    private void Set(Action change, [CallerMemberName] string name = "")
    {
        change();
        // avisa a tela, para o número ao lado do controle mudar na hora
        OnPropertyChanged(name);
        Save();
    }

    private void Save()
    {
        var settings = store.LoadSettings();
        settings.Reading = Prefs;
        store.SaveSettings(settings);
        Changed?.Invoke();
    }
}
