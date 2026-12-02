using Microsoft.Win32;
using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace InnovatorAdmin.Editor
{
  public partial class FilePathControl : UserControl, IOptionsControl
  {
    private string[] _macros = Array.Empty<string>();
    private bool _folder;

    public FilePathControl()
    {
      InitializeComponent();
    }

    public string Text
    {
      get => pathText.Text;
      set => pathText.Text = value ?? string.Empty;
    }

    internal TextBox Input => pathText;

    public void SetOptions(string options)
    {
      _folder = string.Equals(options, "Folder", StringComparison.OrdinalIgnoreCase);
      _macros = _folder ? Array.Empty<string>() : (options ?? string.Empty)
        .Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Select(name => "$(" + name.ToLowerInvariant() + ")").ToArray();
      macroButton.Visibility = _macros.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
      macroButton.ToolTip = string.Join("、", _macros);
    }

    private void Browse_Click(object sender, RoutedEventArgs e)
    {
      try
      {
        var owner = Window.GetWindow(this);
        if (_folder)
        {
          var dialog = new OpenFolderDialog { Title = "选择文件夹" };
          if ((owner == null ? dialog.ShowDialog() : dialog.ShowDialog(owner)) == true)
            Text = dialog.FolderName;
        }
        else
        {
          var dialog = new OpenFileDialog
          {
            Title = _macros.Length > 0 ? "选择工具程序" : "选择文件",
            Filter = _macros.Length > 0 ? "可执行文件（.exe）|*.exe|所有文件|*.*" : "所有文件|*.*"
          };
          if ((owner == null ? dialog.ShowDialog() : dialog.ShowDialog(owner)) == true)
          {
            if (_macros.Length == 0)
              Text = dialog.FileName;
            else
            {
              var input = Text.Trim();
              var arguments = input.StartsWith("$(", StringComparison.Ordinal) ? input : Settings.GetFilePathAndArguments(input).Item2;
              Text = "\"" + dialog.FileName + "\"" + (arguments.Length == 0 ? string.Empty : " " + arguments);
              pathText.CaretIndex = Text.Length;
            }
          }
        }
      }
      catch (Exception ex)
      {
        Utils.HandleError(ex);
      }
    }

    private void Macro_Click(object sender, RoutedEventArgs e)
    {
      var menu = new ContextMenu { Placement = PlacementMode.Bottom, PlacementTarget = macroButton };
      foreach (var macro in _macros)
      {
        var item = new MenuItem { Header = macro };
        item.Click += (_, _) => InsertMacro(macro);
        menu.Items.Add(item);
      }
      menu.IsOpen = true;
    }

    private void InsertMacro(string macro)
    {
      var index = pathText.SelectionStart;
      if (index == Text.Length && index > 0 && !char.IsWhiteSpace(Text[index - 1]))
        macro = " " + macro;
      pathText.SelectedText = macro;
      pathText.Select(index + macro.Length, 0);
      pathText.Focus();
    }
  }
}
