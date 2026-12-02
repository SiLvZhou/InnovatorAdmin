using System.Collections.Generic;

namespace InnovatorAdmin
{
  public class GitDirectorySearch
  {
    public string Sha { get; set; }

    public IList<string> BranchNames { get; } = new List<string>();

    public string Path { get; set; }
  }
}
