using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;

namespace Lume.App.Services;

/// <summary>Janelas do sistema (abrir, salvar) e perguntas simples.</summary>
public sealed class Dialogs(Window owner)
{
    /// <summary>Janela aberta por <see cref="Show"/>; as perguntas passam a aparecer sobre ela.</summary>
    private Window? _panel;
    private Window Top => _panel ?? owner;

    public async Task Show(string title, object content)
    {
        _panel = new Window
        {
            Title = title,
            Width = 620,
            Height = 640,
            MinWidth = 560,
            MinHeight = 420,
            Icon = owner.Icon,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new ContentControl { Content = content },
        };
        try { await _panel.ShowDialog(owner); }
        finally { _panel = null; }
    }

    public async Task<string?> OpenFile(string title, params string[] patterns)
    {
        var files = await Top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = title,
            FileTypeFilter = [new FilePickerFileType(title) { Patterns = patterns }],
        });
        return files.Count > 0 ? files[0].TryGetLocalPath() : null;
    }

    public async Task<string?> SaveEpub(string suggestedName, string? folder)
    {
        var file = await Top.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Salvar como",
            SuggestedFileName = suggestedName,
            DefaultExtension = "epub",
            ShowOverwritePrompt = true,
            FileTypeChoices = [new FilePickerFileType("Livro EPUB") { Patterns = ["*.epub"] }],
            SuggestedStartLocation = folder is not null && Directory.Exists(folder) ? await Top.StorageProvider.TryGetFolderFromPathAsync(folder) : null,
        });
        return file?.TryGetLocalPath();
    }

    /// <summary>Pergunta com botões. Devolve o índice escolhido, ou -1 se a janela for fechada.</summary>
    public async Task<int> Ask(string title, string message, params string[] options)
    {
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right };
        var window = Window(title, new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap }, buttons);
        for (var i = 0; i < options.Length; i++)
        {
            var index = i;
            var button = new Button { Content = options[i] };
            if (i == options.Length - 1) button.Classes.Add("primario");
            button.Click += (_, _) => window.Close(index);
            buttons.Children.Add(button);
        }
        return await window.ShowDialog<int?>(Top) ?? -1;
    }

    public async Task<string?> Prompt(string title, string label, string value = "")
    {
        var box = new TextBox { Text = value };
        var ok = new Button { Content = "OK", IsDefault = true, Classes = { "primario" } };
        var cancel = new Button { Content = "Cancelar", IsCancel = true };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Children = { cancel, ok } };
        var window = Window(title, new StackPanel { Spacing = 8, Children = { new TextBlock { Text = label }, box } }, buttons);
        ok.Click += (_, _) => window.Close(box.Text ?? "");
        cancel.Click += (_, _) => window.Close(null);
        window.Opened += (_, _) => { box.Focus(); box.SelectAll(); };
        return await window.ShowDialog<string?>(Top);
    }

    private static Window Window(string title, Control content, Control buttons) => new()
    {
        Title = title,
        Width = 440,
        SizeToContent = SizeToContent.Height,
        CanResize = false,
        WindowStartupLocation = WindowStartupLocation.CenterOwner,
        Content = new StackPanel { Margin = new Thickness(20), Spacing = 18, Children = { content, buttons } },
    };
}
