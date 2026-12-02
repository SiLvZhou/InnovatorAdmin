using System.Collections.Generic;
using System.IO;

namespace InnovatorAdmin
{
  public interface IMergeOperation
  {
    IEnumerable<FileCompare> GetChanges();
    Stream GetLocal(string relPath);
    Stream GetRemote(string relPath);
    string MergePath(string relPath);
    MergeFilePaths GetPaths(string relPath);
  }
}
