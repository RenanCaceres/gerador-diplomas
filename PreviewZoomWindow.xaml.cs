using System.Windows;
using System.Windows.Media.Imaging;

namespace GeradorDiplomas;

public partial class PreviewZoomWindow : Window
{
    private readonly Func<bool, BitmapSource> _renderer;

    public PreviewZoomWindow(string title, Func<bool, BitmapSource> renderer)
    {
        InitializeComponent();
        var wa = SystemParameters.WorkArea;
        if (wa.Width > 0 && wa.Height > 0)
        {
            MinWidth = Math.Min(MinWidth, wa.Width - 24);
            MinHeight = Math.Min(MinHeight, wa.Height - 24);
            Width = Math.Min(Width, wa.Width - 24);
            Height = Math.Min(Height, wa.Height - 24);
        }
        _renderer = renderer;
        TxtHeader.Text = title;
        RefreshImage();
    }

    private void RefreshImage() => ImgPreview.Source = _renderer(ChkGuides.IsChecked == true);
    private void ChkGuides_Changed(object sender, RoutedEventArgs e) { if (IsLoaded) RefreshImage(); }
    private void BtnClose_Click(object sender, RoutedEventArgs e) => Close();
}
