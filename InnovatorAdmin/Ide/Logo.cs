using System;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DrawingColor = System.Drawing.Color;

namespace InnovatorAdmin
{
  internal static class Logo
  {
    internal static BitmapSource Neutral { get; } = LoadNeutral();

    internal static BitmapSource Tint(DrawingColor color)
    {
      var source = Neutral;
      var stride = source.PixelWidth * 4;
      var pixels = new byte[stride * source.PixelHeight];
      source.CopyPixels(pixels, stride, 0);

      for (var i = 0; i < pixels.Length; i += 4)
      {
        pixels[i] = (byte)Math.Min(255, pixels[i] + color.B);
        pixels[i + 1] = (byte)Math.Min(255, pixels[i + 1] + color.G);
        pixels[i + 2] = (byte)Math.Min(255, pixels[i + 2] + color.R);
      }

      var image = BitmapSource.Create(source.PixelWidth, source.PixelHeight, source.DpiX, source.DpiY,
        PixelFormats.Bgra32, null, pixels, stride);
      image.Freeze();
      return image;
    }

    private static BitmapSource LoadNeutral()
    {
      var uri = new Uri("pack://application:,,,/InnovatorAdmin;component/resources/icons/logo-black-opaque.png");
      var source = new FormatConvertedBitmap(new BitmapImage(uri), PixelFormats.Bgra32, null, 0);
      source.Freeze();
      return source;
    }
  }
}
