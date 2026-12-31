using Avalonia.Controls;
using Lume.App.ViewModels;

namespace Lume.App.Views;

public partial class ReadView : UserControl
{
    public ReadView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) =>
        {
            if (DataContext is ReadViewModel model && model.Book.Chapters.FirstOrDefault() is { } first) Reader.Show(model.Book, first, null);
        };
    }
}
