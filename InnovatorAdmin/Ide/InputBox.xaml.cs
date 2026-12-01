using System.Windows;

namespace InnovatorAdmin
{
  public partial class InputBox : Window
  {
    public InputBox()
    {
      InitializeComponent();
    }

    public string Message
    {
      get { return (string)lblMessage.Content; }
      set { lblMessage.Content = value; }
    }

    public string Value
    {
      get { return txtInput.Text; }
      set { txtInput.Text = value; }
    }

    private void Accept_Click(object sender, RoutedEventArgs e)
    {
      DialogResult = true;
    }
  }
}
