using System;
using System.Windows;

namespace InnovatorAdmin.Dialog
{
  public partial class ConfigDialog : Window
  {
    protected ConfigDialog()
    {
      InitializeComponent();
      Loaded += (_, _) => editor.SetSource(EditingSource, EditingFilter);
    }

    public string Message
    {
      get => promptText.Text;
      set
      {
        promptText.Text = value;
        promptText.Visibility = string.IsNullOrEmpty(value) ? Visibility.Collapsed : Visibility.Visible;
      }
    }

    public bool? ShowDialog(IntPtr owner) => ModalWindow.Show(this, owner);

    protected virtual object EditingSource => null;
    protected virtual IPropertyFilter EditingFilter => null;
    protected virtual void OnOk() { }

    private void Accept_Click(object sender, RoutedEventArgs e)
    {
      if (editor.TryApply(out var error, OnOk))
      {
        DialogResult = true;
      }
      else
      {
        validationText.Text = error;
        validationText.Visibility = Visibility.Visible;
      }
    }
  }

  public class ConfigDialog<T> : ConfigDialog
  {
    public T DataSource { get; set; }
    public PropertyFilter<T> Filter { get; } = new PropertyFilter<T>();
    protected override object EditingSource => DataSource;
    protected override IPropertyFilter EditingFilter => Filter;
  }
}
