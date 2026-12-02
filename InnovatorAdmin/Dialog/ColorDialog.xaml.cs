using InnovatorAdmin.ColorTheory;
using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Color = System.Drawing.Color;

namespace InnovatorAdmin.Dialog
{
  public partial class ColorDialog : Window
  {
    private Color _color;
    private HSB _hsb;
    private bool _refreshing = true;

    public Color SelectedColor => _color;

    public ColorDialog(Color current)
    {
      InitializeComponent();

      var initial = current.IsEmpty ? Color.Gray : Color.FromArgb(current.R, current.G, current.B);
      currentSwatch.Background = BrushFor(initial);
      currentHex.Text = current.IsEmpty ? "未设置" : Hex(initial);
      AddPalette(current);
      SetRgb(initial);
    }

    internal static Color? Pick(Color current, IntPtr owner)
    {
      var dialog = new ColorDialog(current);
      return ModalWindow.Show(dialog, owner) == true ? dialog.SelectedColor : (Color?)null;
    }

    private void AddPalette(Color current)
    {
      var columns = Palette.Max(row => row.Length);
      Button initialFocus = null;
      foreach (var colors in Palette)
      {
        var row = new UniformGrid { Rows = 1, Columns = columns };
        foreach (var color in colors)
        {
          var hex = Hex(color);
          var button = new Button
          {
            Background = BrushFor(color),
            BorderBrush = Brushes.Gray,
            BorderThickness = new Thickness(1),
            Height = 16,
            Margin = new Thickness(1, 0.5, 1, 0.5),
            ToolTip = hex
          };
          AutomationProperties.SetName(button, $"选择颜色 {hex}");
          button.Click += (_, _) =>
          {
            _color = color;
            DialogResult = true;
          };
          row.Children.Add(button);

          if (initialFocus == null && color.ToArgb() == current.ToArgb())
            initialFocus = button;
        }
        paletteRows.Children.Add(row);
      }
      FocusManager.SetFocusedElement(this, initialFocus ?? modeButton);
    }

    private void Mode_Click(object sender, RoutedEventArgs e)
    {
      var showCustom = customPanel.Visibility != Visibility.Visible;
      customPanel.Visibility = showCustom ? Visibility.Visible : Visibility.Collapsed;
      palettePanel.Visibility = showCustom ? Visibility.Collapsed : Visibility.Visible;
      applyButton.Visibility = customPanel.Visibility;
      modeButton.Content = showCustom ? "返回色板(_U)" : "自定义(_U)…";
      if (showCustom)
      {
        hexText.Focus();
        hexText.SelectAll();
      }
    }

    private void Apply_Click(object sender, RoutedEventArgs e)
    {
      if (customPanel.Visibility == Visibility.Visible && applyButton.IsEnabled)
        DialogResult = true;
    }

    private void Rgb_Changed(object sender, TextChangedEventArgs e)
    {
      if (_refreshing)
        return;

      if (TryReadByte(redText.Text, out var red) && TryReadByte(greenText.Text, out var green)
        && TryReadByte(blueText.Text, out var blue))
      {
        SetRgb(Color.FromArgb(red, green, blue), updateRgb: false);
      }
      else
      {
        SetValidation("红、绿、蓝都需要输入 0 至 255 的整数。");
      }
    }

    private static bool TryReadByte(string text, out byte value)
    {
      return byte.TryParse(text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out value);
    }

    private void Hex_Changed(object sender, TextChangedEventArgs e)
    {
      if (_refreshing)
        return;

      var hex = hexText.Text.Trim();
      if (hex.StartsWith("#", StringComparison.Ordinal))
        hex = hex.Substring(1);

      if (hex.Length == 6 && int.TryParse(hex, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var rgb))
      {
        SetRgb(Color.FromArgb(rgb >> 16, (rgb >> 8) & 255, rgb & 255), updateHex: false);
      }
      else
      {
        SetValidation("请输入 6 位十六进制颜色，例如 #3366CC。");
      }
    }

    private void SetRgb(Color color, bool updateRgb = true, bool updateHex = true)
    {
      var previous = _hsb;
      _color = color;
      _hsb = ColorSpaceHelper.RGBtoHSB(color);
      if (_hsb.Saturation == 0)
        _hsb.Hue = previous.Hue;

      Refresh(updateRgb, updateHex);
    }

    private void SetSpectrum(double hue, double saturation, double brightness)
    {
      _hsb = new HSB(hue, saturation, brightness);
      _color = ColorSpaceHelper.HSBtoColor(_hsb.Hue % 360, _hsb.Saturation, _hsb.Brightness);
      Refresh(updateRgb: true, updateHex: true);
    }

    private void Refresh(bool updateRgb, bool updateHex)
    {
      _refreshing = true;
      try
      {
        if (updateRgb)
        {
          redText.Text = _color.R.ToString(CultureInfo.InvariantCulture);
          greenText.Text = _color.G.ToString(CultureInfo.InvariantCulture);
          blueText.Text = _color.B.ToString(CultureInfo.InvariantCulture);
        }
        if (updateHex)
          hexText.Text = Hex(_color);

        hueSlider.Value = _hsb.Hue;
        spectrum.Background = BrushFor(ColorSpaceHelper.HSBtoColor(_hsb.Hue % 360, 1.0, 1.0));
        previewSwatch.Background = BrushFor(_color);
        UpdateMarker();
        SetValidation(string.Empty);
      }
      finally
      {
        _refreshing = false;
      }
    }

    private void SetValidation(string message)
    {
      validationText.Text = message;
      applyButton.IsEnabled = string.IsNullOrEmpty(message);
    }

    private void Hue_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
      if (!_refreshing)
        SetSpectrum(e.NewValue, _hsb.Saturation, _hsb.Brightness);
    }

    private void Spectrum_MouseDown(object sender, MouseButtonEventArgs e)
    {
      spectrum.Focus();
      spectrum.CaptureMouse();
      SelectSpectrumPoint(e.GetPosition(spectrum));
      e.Handled = true;
    }

    private void Spectrum_MouseMove(object sender, MouseEventArgs e)
    {
      if (spectrum.IsMouseCaptured && e.LeftButton == MouseButtonState.Pressed)
        SelectSpectrumPoint(e.GetPosition(spectrum));
    }

    private void Spectrum_MouseUp(object sender, MouseButtonEventArgs e)
    {
      if (spectrum.IsMouseCaptured)
      {
        spectrum.ReleaseMouseCapture();
        e.Handled = true;
      }
    }

    private void SelectSpectrumPoint(Point point)
    {
      if (spectrum.ActualWidth > 0 && spectrum.ActualHeight > 0)
        SetSpectrum(_hsb.Hue, point.X / spectrum.ActualWidth, 1 - point.Y / spectrum.ActualHeight);
    }

    private void Spectrum_KeyDown(object sender, KeyEventArgs e)
    {
      var (saturation, brightness) = e.Key switch
      {
        Key.Left => (-0.02, 0.0),
        Key.Right => (0.02, 0.0),
        Key.Up => (0.0, 0.02),
        Key.Down => (0.0, -0.02),
        _ => (0.0, 0.0)
      };
      if (saturation != 0 || brightness != 0)
      {
        SetSpectrum(_hsb.Hue, _hsb.Saturation + saturation, _hsb.Brightness + brightness);
        e.Handled = true;
      }
    }

    private void Spectrum_SizeChanged(object sender, SizeChangedEventArgs e)
    {
      UpdateMarker();
    }

    private void UpdateMarker()
    {
      if (spectrumMarker == null)
        return;

      Canvas.SetLeft(spectrumMarker, _hsb.Saturation * spectrum.ActualWidth - spectrumMarker.Width / 2);
      Canvas.SetTop(spectrumMarker, (1 - _hsb.Brightness) * spectrum.ActualHeight - spectrumMarker.Height / 2);
    }

    private static string Hex(Color color) => ColorSpaceHelper.RGBToHex(color).ToUpperInvariant();

    private static SolidColorBrush BrushFor(Color color)
    {
      var brush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(color.R, color.G, color.B));
      brush.Freeze();
      return brush;
    }
  }
}
