using InnovatorAdmin.Editor;
using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Xml;

namespace InnovatorAdmin.Dialog
{
  internal partial class CompareDetails : Window
  {
    private readonly InstallItemDiff _diff;

    internal CompareDetails(InstallItemDiff diff, string name)
    {
      InitializeComponent();
      _diff = diff;
      itemName.Text = name;
      SetScript(leftEditor, diff.LeftScript);
      SetScript(rightEditor, diff.RightScript);
      if (!diff.LeftExists)
        leftGroup.Header = "左侧无此项";
      if (!diff.RightExists)
        rightGroup.Header = "右侧无此项";
      externalButton.Visibility = diff.DiffType == DiffType.Different ? Visibility.Visible : Visibility.Collapsed;
    }

    private static void SetScript(ExtendedEditor editor, XmlElement script)
    {
      editor.Helper = new AmlSimpleEditorHelper();
      editor.Editor.IsReadOnly = true;
      editor.Editor.Text = script == null ? string.Empty : Utils.FormatXml(script);
    }

    private async void External_Click(object sender, RoutedEventArgs e)
    {
      try
      {
        externalButton.IsEnabled = false;
        await Settings.Current.PerformDiff("左侧", stream => WriteAml(stream, _diff.LeftScript),
          "右侧", stream => WriteAml(stream, _diff.RightScript), ModalWindow.OwnerHandle(this));
      }
      catch (Exception ex)
      {
        Utils.HandleError(ex);
      }
      finally
      {
        externalButton.IsEnabled = true;
      }
    }

    private static Task WriteAml(Stream stream, XmlElement script)
    {
      using var writer = XmlWriter.Create(stream, new XmlWriterSettings { OmitXmlDeclaration = true, Indent = true });
      script.WriteTo(writer);
      return Task.CompletedTask;
    }

    protected override void OnClosed(EventArgs e)
    {
      leftEditor.Dispose();
      rightEditor.Dispose();
      base.OnClosed(e);
    }
  }
}
