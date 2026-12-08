using System.Windows.Controls;
using AudioControlsGallery.ViewModels;

namespace AudioControlsGallery.Views;

public partial class MidiView : UserControl
{
    private readonly MidiDemoModel _model = new();

    public MidiView()
    {
        InitializeComponent();
        DataContext = _model;
        Loaded += (_, _) => _model.SetRunning(true);
        Unloaded += (_, _) => _model.SetRunning(false);
    }
}
