using Avalonia.Controls;
using Lume.App.ViewModels;

namespace Lume.App.Views;

public partial class ReadView : UserControl
{
    private ReadViewModel? _model;

    public ReadView()
    {
        InitializeComponent();
        Reader.PlaceChanged += place => _model?.Remember(place);
        DataContextChanged += (_, _) => Bind();
    }

    private void Bind()
    {
        _model = DataContext as ReadViewModel;
        if (_model is null) return;
        _model.HitRequested += hit => Reader.ShowHit(_model.Book, hit);
        _model.PlaceRequested += place => Reader.ShowPlace(_model.Book, place);
        _model.CurrentPage = Reader.CurrentPage;
        Reader.ShowPlace(_model.Book, _model.Start ?? new(0, 0));
    }
}
