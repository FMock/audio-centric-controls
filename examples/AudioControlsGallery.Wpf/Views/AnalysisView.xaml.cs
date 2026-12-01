using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using AudioCentric.Controls.Wpf.Controls;
using AudioControlsGallery.ViewModels;

namespace AudioControlsGallery.Views;

public partial class AnalysisView : UserControl
{
    private static readonly Color[] Colors =
    {
        Color.FromRgb(0xFF, 0xB0, 0x3A), Color.FromRgb(0x7C, 0xC8, 0xF0), Color.FromRgb(0xFF, 0x7A, 0x9A), Color.FromRgb(0xF4, 0xEE, 0xDC),
    };

    public AnalysisView()
    {
        InitializeComponent();
        Analyzer.Markers = new[] { new SpectrumMarker(1000, "1k", Colors[3]) };
        Analyzer.SelectedFrequency = 440;
        ShowPicked(this, EventArgs.Empty);
        var selected = DependencyPropertyDescriptor.FromProperty(SpectrumAnalyzer.SelectedFrequencyProperty, typeof(SpectrumAnalyzer));
        Loaded += (_, _) =>
        {
            selected.AddValueChanged(Analyzer, ShowPicked);
            if (DataContext is GalleryViewModel vm) vm.SetDisplayViewer(true);
        };
        Unloaded += (_, _) =>
        {
            selected.RemoveValueChanged(Analyzer, ShowPicked);
            if (DataContext is GalleryViewModel vm) vm.SetDisplayViewer(false);
        };
    }

    private void ShowPicked(object? sender, EventArgs e) =>
        FrequencyReadout.Text = Analyzer.SelectedFrequency.ToString("0.0", CultureInfo.InvariantCulture);

    private void OnStore(object sender, RoutedEventArgs e)
    {
        if (Analyzer.Spectrum is not { } spectrum) return;
        var overlays = (Analyzer.Overlays ?? Array.Empty<SpectrumOverlay>()).ToList();
        if (overlays.Count == Colors.Length) overlays.RemoveAt(0);
        int slot = Enumerable.Range(0, Colors.Length).First(i => overlays.All(o => o.Color != Colors[i]));
        overlays.Add(new SpectrumOverlay(((char)('A' + slot)).ToString(), spectrum, Colors[slot]));
        Analyzer.Overlays = overlays;
    }

    private void OnClear(object sender, RoutedEventArgs e) => Analyzer.Overlays = null;
}
