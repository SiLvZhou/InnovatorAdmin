using Innovator.Client;
using InnovatorAdmin.Dialog;
using InnovatorAdmin.Editor;
using System;
using System.Windows;
using System.Windows.Interop;
using System.Xml;

namespace InnovatorAdmin
{
  public partial class ErrorWindow : Window
  {
    private readonly IAsyncConnection _connection;
    private RecoveryOption _choice = RecoveryOption.Abort;
    private XmlNode _newQuery;

    private ErrorWindow(RecoverableErrorEventArgs args, IAsyncConnection connection)
    {
      InitializeComponent();
      _connection = connection;
      errorMessage.Text = args.Message ?? args.Exception?.Message ?? "安装项处理失败。";
      errorEditor.Helper = new AmlSimpleEditorHelper();
      queryEditor.Helper = new AmlSimpleEditorHelper();
      errorEditor.Editor.IsReadOnly = true;
      queryEditor.Editor.IsReadOnly = true;
      errorEditor.Editor.Text = FormatXml(args.Exception?.ToAml());
      queryEditor.Editor.Text = FormatXml(args.Exception?.Query);
      editQuery.IsEnabled = !string.IsNullOrWhiteSpace(queryEditor.Editor.Text);
      openStudio.IsEnabled = connection != null;
      if (args.Labels.TryGetValue(RecoveryOption.Retry, out var retryLabel))
        retryButton.Content = retryLabel;
      if (args.Labels.TryGetValue(RecoveryOption.Skip, out var skipLabel))
        skipButton.Content = skipLabel;
    }

    internal static void HandleEvent(RecoverableErrorEventArgs args, IAsyncConnection connection, IntPtr owner)
    {
      var dialog = new ErrorWindow(args, connection);
      ModalWindow.Show(dialog, owner);
      args.RecoveryOption = dialog._choice;
      if (dialog._choice == RecoveryOption.Retry)
        args.NewQuery = dialog._newQuery;
    }

    private static string FormatXml(string xml)
    {
      if (string.IsNullOrWhiteSpace(xml))
        return string.Empty;

      try
      {
        return SharedUtils.TidyXml(xml, indent: true);
      }
      catch (XmlException)
      {
        return xml;
      }
    }

    private void Retry_Click(object sender, RoutedEventArgs e)
    {
      var query = queryEditor.Editor.Text;
      if (!string.IsNullOrWhiteSpace(query))
      {
        try
        {
          var doc = new XmlDocument();
          doc.LoadXml(query);
          _newQuery = doc.DocumentElement;
        }
        catch (XmlException)
        {
          validationMessage.Text = "查询格式无效，请修正 XML 后重试。";
          validationMessage.Visibility = Visibility.Visible;
          details.IsExpanded = true;
          detailTabs.SelectedItem = queryTab;
          EnableQueryEditing();
          return;
        }
      }

      _choice = RecoveryOption.Retry;
      DialogResult = true;
    }

    private void Skip_Click(object sender, RoutedEventArgs e)
    {
      _choice = RecoveryOption.Skip;
      DialogResult = true;
    }

    private void EditQuery_Click(object sender, RoutedEventArgs e) => EnableQueryEditing();

    private void EnableQueryEditing()
    {
      queryEditor.Editor.IsReadOnly = false;
      queryEditor.Editor.Focus();
    }

    private void OpenStudio_Click(object sender, RoutedEventArgs e)
    {
      try
      {
        using var studio = new EditorWindow();
        studio.SetConnection(_connection);
        var owner = new FileDialogControlBase.WindowWrapper(new WindowInteropHelper(this).Handle);
        studio.ShowDialog(owner);
      }
      catch (Exception ex)
      {
        Utils.HandleError(ex);
      }
    }

    protected override void OnClosed(EventArgs e)
    {
      errorEditor.Dispose();
      queryEditor.Dispose();
      base.OnClosed(e);
    }
  }
}
