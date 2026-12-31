using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Platform.Storage;
using Lume.App.ViewModels;

namespace Lume.App.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        AddHandler(DragDrop.DragOverEvent, (_, e) =>
            e.DragEffects = e.DataTransfer.TryGetFiles() is { Length: > 0 } ? DragDropEffects.Copy : DragDropEffects.None);
        AddHandler(DragDrop.DropEvent, (_, e) =>
        {
            if (e.DataTransfer.TryGetFiles()?.FirstOrDefault()?.TryGetLocalPath() is { } path && DataContext is MainViewModel main)
                main.OpenCommand.Execute(path);
        });
    }
}
