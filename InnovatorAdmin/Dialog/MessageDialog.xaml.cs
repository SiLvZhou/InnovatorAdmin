using System;
using System.Text;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace InnovatorAdmin.Dialog
{
  public partial class MessageDialog : Window
  {
    private MessageDialog()
    {
      InitializeComponent();
    }

    public static MessageBoxResult Show(string message, string caption = null, string okText = null,
      string cancelText = null, string details = null, Brush captionColor = null, IntPtr owner = default)
    {
      var dispatcher = Program.UiDispatcher;
      if (dispatcher != null && !dispatcher.CheckAccess())
        return dispatcher.Invoke(() => Show(message, caption, okText, cancelText, details, captionColor, owner));

      var dialog = new MessageDialog();
      dialog.Title = string.IsNullOrEmpty(caption) ? "InnovatorAdmin" : caption;
      if (captionColor != null)
      {
        dialog.captionLabel.Text = dialog.Title;
        dialog.captionLabel.Foreground = captionColor;
        dialog.captionLabel.Visibility = Visibility.Visible;
      }
      dialog.messageText.Text = message;
      dialog.okButton.Content = AccessText(okText, "确定(_O)");
      dialog.cancelButton.Content = AccessText(cancelText, "取消(_C)");
      dialog.cancelButton.Visibility = string.IsNullOrEmpty(cancelText) ? Visibility.Collapsed : Visibility.Visible;
      if (!string.IsNullOrEmpty(details))
      {
        dialog.detailSection.Visibility = Visibility.Visible;
        dialog.detailsText.Text = details;
      }

      return ModalWindow.Show(dialog, owner) == true ? MessageBoxResult.OK : MessageBoxResult.Cancel;
    }

    internal static string AccessText(string value, string fallback)
    {
      if (string.IsNullOrEmpty(value))
        return fallback;

      var result = new StringBuilder(value.Length);
      for (var i = 0; i < value.Length; i++)
      {
        switch (value[i])
        {
          case '&' when i + 1 < value.Length && value[i + 1] == '&':
            result.Append('&');
            i++;
            break;
          case '&' when i + 1 < value.Length:
            result.Append('_');
            break;
          case '_':
            result.Append("__");
            break;
          default:
            result.Append(value[i]);
            break;
        }
      }

      return result.ToString();
    }

    private void Accept_Click(object sender, RoutedEventArgs e)
    {
      DialogResult = true;
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
      if (e.Key == Key.Escape)
      {
        e.Handled = true;
        DialogResult = false;
      }
    }
  }
}
