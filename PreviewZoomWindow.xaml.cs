using System.Windows;
using System.Windows.Media.Imaging;

namespace GeradorDiplomas;

public partial class PreviewZoomWindow : Window
{
    private readonly Func<bool, BitmapSource> _renderer;

    public PreviewZoomWindow(string title, Func<bool, BitmapSource> renderer)
    {
        InitializeComponent();
        _renderer = renderer;
        TxtHeader.Text = title;
        RefreshImage();
    }

    private void RefreshImage() => ImgPreview.Source = _renderer(ChkGuides.IsChecked == true);
    private void ChkGuides_Changed(object sender, RoutedEventArgs e) { if (IsLoaded) RefreshImage(); }
    private void BtnClose_Click(object sender, RoutedEventArgs e) => Close();
}
