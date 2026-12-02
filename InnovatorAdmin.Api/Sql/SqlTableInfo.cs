using System.Collections.Generic;

namespace InnovatorAdmin
{
  public class SqlTableInfo
  {
    public SqlName Name { get; set; }
    public string Alias { get; set; }
    public IEnumerable<string> Columns { get; set; }
    public IEnumerable<SqlTableInfo> AdditionalColumns { get; set; }
  }
}
