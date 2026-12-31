using Avalonia.Controls;
using Lume.App.ViewModels;

namespace Lume.App.Views;

public partial class StyleView : UserControl
{
    public StyleView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) =>
        {
            if (DataContext is not StyleViewModel model) return;
            model.PreviewChanged += () => Show(model);
            Show(model);
        };
    }

    private void Show(StyleViewModel model)
    {
        var chapter = model.Book.Chapters.FirstOrDefault();
        if (chapter is not null) Reader.Show(model.Book, chapter, null);
    }
}
