using Microsoft.Win32;
using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace InnovatorAdmin.Controls
{
  public partial class CompareSelect : UserControl, IWizardStep
  {
    private IWizard _wizard;

    public CompareSelect()
    {
      InitializeComponent();
    }

    public void Configure(IWizard wizard)
    {
      _wizard = wizard;
      wizard.Message = "请选择要比较的两个包。";
      wizard.NextLabel = "比较(&C)";
      UpdateNext();
    }

    public void GoNext()
    {
      if (!_wizard.NextEnabled)
        return;

      var left = ReadPackage(leftPath.Text.Trim());
      var right = ReadPackage(rightPath.Text.Trim());
      _wizard.InstallScript = right;
      _wizard.GoToStep(new Compare { BaseInstall = left });
    }

    private static InstallScript ReadPackage(string path)
    {
      using var package = Package.Create(path).Single();
      return package.Read();
    }

    private void Path_TextChanged(object sender, TextChangedEventArgs e) => UpdateNext();

    private void UpdateNext()
    {
      if (_wizard == null)
        return;

      var hasLeft = !string.IsNullOrWhiteSpace(leftPath.Text);
      var hasRight = !string.IsNullOrWhiteSpace(rightPath.Text);
      _wizard.NextEnabled = hasLeft && hasRight;
      swapSources.IsEnabled = hasLeft || hasRight;
    }

    private void SwapSources_Click(object sender, RoutedEventArgs e)
    {
      (leftPath.Text, rightPath.Text) = (rightPath.Text, leftPath.Text);
    }

    private void BrowseFile_Click(object sender, RoutedEventArgs e)
    {
      var field = sender == leftFile ? leftPath : rightPath;
      Browse(field, new OpenFileDialog
      {
        Title = "选择要比较的包",
        Filter = "Innovator 包（.innpkg）|*.innpkg|清单文件（.mf）|*.mf"
      });
    }

    private void BrowseFolder_Click(object sender, RoutedEventArgs e)
    {
      var field = sender == leftFolder ? leftPath : rightPath;
      Browse(field, new OpenFolderDialog { Title = "选择包文件夹" });
    }

    private void Browse(TextBox field, CommonItemDialog dialog)
    {
      try
      {
        var owner = Window.GetWindow(this);
        if ((owner == null ? dialog.ShowDialog() : dialog.ShowDialog(owner)) == true)
          field.Text = dialog switch
          {
            OpenFileDialog file => file.FileName,
            OpenFolderDialog folder => folder.FolderName,
            _ => field.Text
          };
      }
      catch (Exception ex)
      {
        Utils.HandleError(ex);
      }
    }
  }
}
