using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Lume.Core.Model;

namespace Lume.App.ViewModels;

public sealed partial class ReadViewModel(Book book, Action close) : ObservableObject
{
    public Book Book { get; } = book;
    public string Title => Book.Metadata.Title;
    public string Authors => string.Join(", ", Book.Metadata.Authors);
    [RelayCommand] private void Close() => close();
}
