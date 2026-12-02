using CommandLine;
using Microsoft.Extensions.Logging;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace InnovatorAdmin.Cmd
{
  [Verb("analyze", HelpText = "Analyze a package file for potential issues", Hidden = true)]
  internal class AnalyzeCommand : ICommand
  {
    [Option('f', "inputfile", HelpText = "Path to package file containing the items to import/export")]
    public string InputFile { get; set; }

    [Option("log", HelpText = "Path to XML log file")]
    public string LogFile { get; set; }

    [Option("removemeta", HelpText = "Remove package metadata")]
    public bool RemoveMetadata { get; set; }

    public async Task<int> Execute(ILogger logger)
    {
      var package = Package.Create(InputFile).Single();

      if (package.TryRead(logger, out var script))
      {
        var sorter = new DependencySorter();
        var lines = sorter.SortByDependencies(script.Lines, PackageMetadataProvider.FromScript(script), 1);
        var checks = string.Join("\r\n", lines
          .Where(l => l.Type == InstallType.DependencyCheck)
          .Select(l => l.Script.OuterXml));
        File.WriteAllText(@"C:\Users\edomke\AppData\Roaming\Innovator Admin\logs\checks.txt", checks);
        return 0;
      }
      else
      {
        return -1;
      }
    }
  }
}
