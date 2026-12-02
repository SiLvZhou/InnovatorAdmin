using Microsoft.Win32;
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Navigation;
using System.Xml;

namespace InnovatorAdmin.Controls
{
  public partial class InstallSource : UserControl, IWizardStep
  {
    private IWizard _wizard;
    private InstallScript _packageScript;
    private Func<InstallProcessor, Task<InstallScript>> _readManifest;

    public InstallSource()
    {
      InitializeComponent();
      SetMetadata(null);
    }

    public void Configure(IWizard wizard)
    {
      _wizard = wizard;
      wizard.Message = "请选择要安装的包";
      wizard.InstallScript = _packageScript;
      wizard.NextEnabled = _packageScript != null || _readManifest != null;
    }

    private void ChoosePackage_Click(object sender, RoutedEventArgs e)
    {
      try
      {
        var dialog = new OpenFileDialog
        {
          Title = "打开要安装的包",
          Filter = "Innovator 包（.innpkg）|*.innpkg|清单文件（.mf）|*.mf"
        };
        var owner = Window.GetWindow(this);
        var accepted = owner == null ? dialog.ShowDialog() : dialog.ShowDialog(owner);
        if (accepted == true)
          LoadPackage(dialog.FileName);
      }
      catch (Exception ex)
      {
        Utils.HandleError(ex);
      }
    }

    private void LoadPackage(string path)
    {
      switch (Path.GetExtension(path).ToLowerInvariant())
      {
        case ".innpkg":
          using (var package = Package.Create(path).Single())
            _packageScript = package.Read();
          _readManifest = null;
          SetMetadata(_packageScript.Title, _packageScript);
          break;
        case ".mf":
          var document = new ManifestFolder(path).Read(out var title);
          _readManifest = processor => processor.ConvertManifestXml((XmlDocument)document.CloneNode(true), title);
          _packageScript = null;
          SetMetadata(title);
          break;
        default:
          throw new InvalidDataException("请选择 .innpkg 安装包或 .mf 清单文件。");
      }

      _wizard.InstallScript = _packageScript;
      _wizard.NextEnabled = true;
    }

    private void SetMetadata(string title, InstallScript package = null)
    {
      var website = package?.Website;
      var loaded = package != null || _readManifest != null;
      packageHeading.Text = loaded ? "安装包信息" : "选择安装包";
      packageDetails.Visibility = loaded ? Visibility.Visible : Visibility.Collapsed;
      packageName.Text = loaded && string.IsNullOrWhiteSpace(title) ? "未命名包" : title ?? "";
      packageAuthor.Text = DisplayMetadata(package?.Creator);
      packageWebsite.Text = DisplayMetadata(website?.ToString());
      packageDescription.Text = DisplayMetadata(package?.Description);
      websiteLink.NavigateUri = website;
      websiteLink.IsEnabled = website?.IsAbsoluteUri == true
        && (website.Scheme == Uri.UriSchemeHttp || website.Scheme == Uri.UriSchemeHttps);
    }

    private static string DisplayMetadata(string value) => string.IsNullOrWhiteSpace(value) ? "未提供" : value;

    public void GoNext()
    {
      var package = _packageScript;
      var readManifest = _readManifest;
      if (package == null && readManifest == null)
        return;

      var wizard = _wizard;
      var connectionStep = new ConnectionSelection { MultiSelect = true, NextLabel = "安装(&I)" };
      connectionStep.GoNextAsyncAction = async () =>
      {
        var script = readManifest == null ? package : await readManifest(wizard.InstallProcessor).ConfigureAwait(false);
        connectionStep.Dispatcher.Invoke(() =>
        {
          if (PresentationSource.FromVisual(connectionStep) == null)
            return;

          wizard.InstallScript = script;
          wizard.GoToStep(new InstallProgress());
        });
      };
      wizard.GoToStep(connectionStep);
    }

    private void Website_RequestNavigate(object sender, RequestNavigateEventArgs e)
    {
      try
      {
        if (websiteLink.IsEnabled && e.Uri != null)
          Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true });
        e.Handled = true;
      }
      catch (Exception ex)
      {
        Utils.HandleError(ex);
      }
    }
  }
}
