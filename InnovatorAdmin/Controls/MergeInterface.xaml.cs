using InnovatorAdmin.Dialog;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Xml;
using System.Xml.Linq;

namespace InnovatorAdmin.Controls
{
  public partial class MergeInterface : UserControl, IWizardStep
  {
    private const string WorktreeMarker = ":worktree:";
    private readonly string _persistedPath;
    private readonly StatusFilter[] _filters;
    private IMergeOperation _mergeOp;
    private MergeRow[] _rows;
    private ICollectionView _view;

    public bool ContinueLastMerge { get; set; }

    public MergeInterface() : this(GetPersistedFile()) { }

    internal MergeInterface(string persistedPath)
    {
      _persistedPath = persistedPath;
      InitializeComponent();
      _filters = Enum.GetValues<MergeStatus>().Select(status => new StatusFilter(status, UpdateFilter)).ToArray();
      statusFilters.ItemsSource = _filters;
    }

    public MergeInterface Initialize(IMergeOperation operation)
    {
      _mergeOp = operation;
      var existing = ContinueLastMerge ? ReadDecisions() : new Dictionary<string, MergeStatus>(StringComparer.Ordinal);
      _rows = operation.GetChanges()
        .Select(file =>
        {
          if (existing.TryGetValue(file.Path, out var status))
            file.ResolutionStatus = status;
          return new MergeRow(file);
        })
        .OrderBy(row => row.Path, StringComparer.OrdinalIgnoreCase).ToArray();
      _view = CollectionViewSource.GetDefaultView(_rows);
      _view.Filter = item =>
      {
        var row = (MergeRow)item;
        return _filters[(int)row.File.ResolutionStatus].Enabled
          && row.Path.Contains(filterText.Text, StringComparison.OrdinalIgnoreCase);
      };
      mergeGrid.ItemsSource = _view;
      UpdateFilter();
      return this;
    }

    public void Configure(IWizard wizard)
    {
      wizard.NextEnabled = _mergeOp != null;
      wizard.NextLabel = "处理剩余项(&P)";
      wizard.Message = "检查文件状态，处理冲突或应用所选版本。";
    }

    public void GoNext()
    {
      var decisions = _rows.Select(row => row.File)
        .Where(file => file.ResolutionStatus is MergeStatus.TakeLocal or MergeStatus.TakeRemote).ToArray();
      if (decisions.Length == 0)
        return;

      ProgressDialog.Display(ModalWindow.OwnerHandle(this), "处理合并文件", "正在准备…", progress =>
      {
        for (var index = 0; index < decisions.Length; index++)
        {
          var file = decisions[index];
          ApplyVersion(file);
          progress.SetProgress((index + 1) * 100 / decisions.Length, $"已处理 {file.Path}（{index + 1}/{decisions.Length}）");
        }
      });
    }

    private void ApplyVersion(FileCompare file)
    {
      var takeLocal = file.ResolutionStatus == MergeStatus.TakeLocal;
      var path = _mergeOp.MergePath(file.Path);
      if ((takeLocal ? file.InLocal : file.InRemote) == FileStatus.DoesntExist)
      {
        if (File.Exists(path))
          File.Delete(path);
        return;
      }

      var directory = Path.GetDirectoryName(path);
      Directory.CreateDirectory(directory);
      var temporaryPath = Path.Combine(directory, Path.GetRandomFileName());
      using var source = takeLocal ? _mergeOp.GetLocal(file.Path) : _mergeOp.GetRemote(file.Path);
      var stagedFile = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write);
      try
      {
        using (stagedFile)
          source.CopyTo(stagedFile);

        if (!string.Equals(HashFile(path), HashFile(temporaryPath), StringComparison.Ordinal))
          File.Move(temporaryPath, path, overwrite: true);
      }
      finally
      {
        File.Delete(temporaryPath);
      }
    }

    private static string StatusLabel(MergeStatus status) => status switch
    {
      MergeStatus.NoChange => "无更改",
      MergeStatus.TakeLocal => "采用本地版本",
      MergeStatus.TakeRemote => "采用远程版本",
      MergeStatus.UnresolvedConflict => "冲突未解决",
      MergeStatus.ResolvedConflict => "冲突已解决",
      _ => status.ToString()
    };

    private void Filter_TextChanged(object sender, TextChangedEventArgs e) => UpdateFilter();

    private void UpdateFilter()
    {
      if (_view == null)
        return;

      _view.Refresh();
      filterLabel.Content = $"筛选（{mergeGrid.Items.Count} 项）";
    }

    private void Grid_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
      if (e.OriginalSource is DependencyObject source
        && ItemsControl.ContainerFromElement(mergeGrid, source) is DataGridRow row && !row.IsSelected)
      {
        mergeGrid.UnselectAll();
        row.IsSelected = true;
      }
    }

    private void Grid_ContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
      FillMenu(mergeGrid.ContextMenu);
      e.Handled = mergeGrid.ContextMenu.Items.Count == 0;
    }

    private void Actions_Click(object sender, RoutedEventArgs e)
    {
      var menu = new ContextMenu { Placement = PlacementMode.Bottom, PlacementTarget = actionsButton };
      FillMenu(menu);
      if (menu.Items.Count > 0)
        menu.IsOpen = true;
    }

    private void FillMenu(ContextMenu menu)
    {
      menu.Items.Clear();
      var selected = mergeGrid.SelectedItems.Cast<MergeRow>().ToArray();
      if (selected.Length == 0)
        return;

      AddAction(menu, "标记为未解决", () => SetStatus(selected, MergeStatus.UnresolvedConflict));
      AddAction(menu, "合并…", () => MergeFiles(selected));
      AddAction(menu, "采用本地版本", () => SetStatus(selected, MergeStatus.TakeLocal));
      AddAction(menu, "采用远程版本", () => SetStatus(selected, MergeStatus.TakeRemote));
    }

    private static void AddAction(ContextMenu menu, string label, Action action)
    {
      var item = new MenuItem { Header = label };
      item.Click += (_, _) => Run(action);
      menu.Items.Add(item);
    }

    private void Grid_DoubleClick(object sender, MouseButtonEventArgs e)
    {
      if (e.ChangedButton == MouseButton.Left && e.OriginalSource is DependencyObject source
        && ItemsControl.ContainerFromElement(mergeGrid, source) is DataGridRow)
      {
        Run(() => MergeFiles(mergeGrid.SelectedItems.Cast<MergeRow>().ToArray()));
        e.Handled = true;
      }
    }

    private void Grid_PreviewKeyDown(object sender, KeyEventArgs e)
    {
      if (e.Key == Key.Enter && mergeGrid.SelectedItems.Count > 0)
      {
        Run(() => MergeFiles(mergeGrid.SelectedItems.Cast<MergeRow>().ToArray()));
        e.Handled = true;
      }
    }

    private void SetStatus(IEnumerable<MergeRow> selection, MergeStatus status)
    {
      foreach (var row in selection)
        row.SetStatus(status);
      UpdateFilter();
      SaveDecisions();
    }


    private void MergeFiles(MergeRow[] selection)
    {
      if (selection.Length == 0)
        return;

      var owner = ModalWindow.OwnerHandle(this);
      var settings = Settings.Current;
      var command = settings.PromptMergeTool(owner);
      if (string.IsNullOrWhiteSpace(command))
        return;

      foreach (var row in selection)
      {
        var paths = _mergeOp.GetPaths(row.Path);
        try
        {
          Directory.CreateDirectory(Path.GetDirectoryName(paths.Merged));
          var before = HashFile(paths.Merged);
          ProgressDialog.Display(owner, "合并文件", $"正在等待合并工具处理 {row.Path}…",
            _ => settings.RunMergeTool(command, paths));
          if (ConfirmMergedFile(paths.Merged, before, owner))
            SetStatus(new[] { row }, MergeStatus.ResolvedConflict);
        }
        finally
        {
          CleanupInputs(paths);
        }
      }
    }

    private static bool ConfirmMergedFile(string path, string before, IntPtr owner)
    {
      var after = HashFile(path);
      if (after == before)
        return ConfirmResolution("合并文件没有变化。仍要标记为已解决吗？", owner);
      if (after == null)
        return ConfirmResolution("合并工具未留下结果文件。仍要标记为已解决吗？", owner);

      var extension = Path.GetExtension(path);
      if (!string.Equals(extension, ".xml", StringComparison.OrdinalIgnoreCase)
        && !string.Equals(extension, ".aml", StringComparison.OrdinalIgnoreCase))
        return true;

      try
      {
        XElement.Load(path);
        return true;
      }
      catch (XmlException ex)
      {
        return ConfirmResolution($"合并结果的 XML 格式无效。仍要标记为已解决吗？\n{ex.Message}", owner);
      }
    }

    private static bool ConfirmResolution(string message, IntPtr owner)
    {
      return MessageDialog.Show(message, "解决合并冲突", "标记为已解决(&R)", "忽略(&I)", owner: owner) == MessageBoxResult.OK;
    }

    private static void CleanupInputs(MergeFilePaths paths)
    {
      var temp = Path.GetTempPath();
      foreach (var path in new[] { paths.Base, paths.Local, paths.Remote })
      {
        if (string.IsNullOrWhiteSpace(path) || string.Equals(path, paths.Merged, StringComparison.OrdinalIgnoreCase))
          continue;

        var relative = Path.GetRelativePath(temp, path);
        if (Path.IsPathRooted(relative) || relative == ".." || relative.StartsWith("..\\", StringComparison.Ordinal))
          continue;

        try { File.Delete(path); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
      }
    }

    private static string HashFile(string path)
    {
      if (!File.Exists(path))
        return null;

      using var stream = File.OpenRead(path);
      return Convert.ToHexString(SHA256.HashData(stream));
    }

    private void SaveDecisions()
    {
      var directory = Path.GetDirectoryName(_persistedPath);
      Directory.CreateDirectory(directory);
      var temporaryPath = Path.Combine(directory, Path.GetRandomFileName());
      try
      {
        var workspace = $"{WorktreeMarker}{WorktreePath()}|0";
        var decisions = _rows.Where(row => row.File.IsModified)
          .Select(row => $"{row.Path}|{(int)row.File.ResolutionStatus}");
        File.WriteAllLines(temporaryPath, decisions.Prepend(workspace));
        File.Move(temporaryPath, _persistedPath, overwrite: true);
      }
      finally
      {
        File.Delete(temporaryPath);
      }
    }

    private Dictionary<string, MergeStatus> ReadDecisions()
    {
      var result = new Dictionary<string, MergeStatus>(StringComparer.Ordinal);
      if (!File.Exists(_persistedPath))
        return result;

      foreach (var line in File.ReadLines(_persistedPath))
      {
        var separator = line.LastIndexOf('|');
        if (separator > 0 && line.StartsWith(WorktreeMarker, StringComparison.Ordinal))
        {
          var savedWorktree = line.Substring(WorktreeMarker.Length, separator - WorktreeMarker.Length);
          if (!string.Equals(savedWorktree, WorktreePath(), StringComparison.OrdinalIgnoreCase))
            return new Dictionary<string, MergeStatus>(StringComparer.Ordinal);
          continue;
        }
        if (separator > 0 && int.TryParse(line.AsSpan(separator + 1), out var value) && Enum.IsDefined((MergeStatus)value))
          result[line.Substring(0, separator)] = (MergeStatus)value;
      }
      return result;
    }

    private string WorktreePath() => Path.TrimEndingDirectorySeparator(Path.GetFullPath(_mergeOp.MergePath(string.Empty)));

    internal static string GetPersistedFile() =>
      Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Innovator Admin", "MergeStatus.txt");

    private static void Run(Action action)
    {
      try
      {
        action();
      }
      catch (Exception ex)
      {
        Utils.HandleError(ex);
      }
    }

    private sealed class StatusFilter
    {
      private readonly Action _changed;
      private bool _enabled = true;

      public string Label { get; }

      public bool Enabled
      {
        get => _enabled;
        set
        {
          if (_enabled == value)
            return;
          _enabled = value;
          _changed();
        }
      }

      public StatusFilter(MergeStatus status, Action changed)
      {
        Label = StatusLabel(status);
        _changed = changed;
      }
    }

    private sealed class MergeRow : INotifyPropertyChanged
    {
      public FileCompare File { get; }
      public string Path => File.Path;
      public MergeStatus Status => File.ResolutionStatus;
      public string StatusLabel => MergeInterface.StatusLabel(Status);
      public string Description => File.StatusDescription;

      public MergeRow(FileCompare file) => File = file;

      public void SetStatus(MergeStatus status)
      {
        File.ResolutionStatus = status;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Status)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(StatusLabel)));
      }

      public event PropertyChangedEventHandler PropertyChanged;
    }
  }
}
