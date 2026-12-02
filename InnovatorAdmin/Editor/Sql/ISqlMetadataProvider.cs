using System.Collections.Generic;
using Innovator.Client;

namespace InnovatorAdmin.Editor
{
  public interface ISqlMetadataProvider
  {
    IEnumerable<string> GetFunctionNames(bool tableValued);
    IEnumerable<string> GetSchemaNames();
    IEnumerable<string> GetTableNames();
    IPromise<IEnumerable<IListValue>> GetColumnNames(string tableName);
  }
}
