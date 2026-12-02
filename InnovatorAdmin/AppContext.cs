using Microsoft.Extensions.Logging;
using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Shell;

namespace InnovatorAdmin
{
  internal sealed class AppContext : Application
  {
    public AppContext()
    {
      ShutdownMode = ShutdownMode.OnLastWindowClose;
      Resources.MergedDictionaries.Add(new ResourceDictionary
      {
        Source = new Uri("pack://application:,,,/InnovatorAdmin;component/themes/BlueWhite.xaml")
      });
    }

    protected override void OnStartup(StartupEventArgs e)
    {
      GenerateBatFile();
      AppDomain.CurrentDomain.UnhandledException += CurrentDomain_UnhandledException;
      if (MainWindow != null)
        MainWindow.ContentRendered += MainWindow_ContentRendered;
      base.OnStartup(e);
    }

    private static void MainWindow_ContentRendered(object sender, EventArgs e)
    {
      ((Window)sender).ContentRendered -= MainWindow_ContentRendered;
      UpdateJumpList();
    }

    protected override void OnExit(ExitEventArgs e)
    {
      AppDomain.CurrentDomain.UnhandledException -= CurrentDomain_UnhandledException;
      GenerateBatFile();
      base.OnExit(e);
    }

    private static void CurrentDomain_UnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
      Utils.HandleError(e.ExceptionObject as Exception);
    }

    public static void UpdateJumpList()
    {
      if (Current is not AppContext app)
        return;

      try
      {
        var executable = ExecutablePath();
        var list = new JumpList();
        foreach (var conn in ConnectionManager.Current.Library.Connections)
        {
          list.JumpItems.Add(new JumpTask
          {
            ApplicationPath = executable,
            IconResourcePath = executable,
            Arguments = "\"/amlstudio:" + conn.ConnectionName + "\"",
            Title = conn.ConnectionName,
            CustomCategory = "AML Studio"
          });
        }
        JumpList.SetJumpList(app, list);
      }
      catch (Exception ex)
      {
        Utils.Logger?.LogWarning(ex, "无法更新 AML Studio 连接跳转列表。");
      }
    }

    private static string ExecutablePath() => Path.ChangeExtension(typeof(Program).Assembly.Location, ".exe");

    private static void GenerateBatFile()
    {
      try
      {
        var executable = new FileInfo(ExecutablePath());
        var current = executable.Directory;
        if (!executable.Exists || current?.Parent == null)
          return;

        var version = typeof(Program).Assembly.GetName().Version.ToString();
        var search = current.Name.EndsWith(version, StringComparison.Ordinal)
          ? current.Name.Substring(0, current.Name.Length - version.Length) + "*"
          : current.Name;
        var latest = current.Parent.GetDirectories(search)
          .OrderByDescending(dir => dir.Name)
          .Select(dir => Path.Combine(dir.FullName, executable.Name))
          .FirstOrDefault(File.Exists);
        if (latest != null)
          File.WriteAllText(Path.Combine(current.Parent.FullName, "run.bat"), $"start \"\" \"{latest}\" %*");
      }
      catch (Exception ex)
      {
        Utils.Logger?.LogWarning(ex, "无法更新 AML Studio 启动脚本。");
      }
    }
  }
}
