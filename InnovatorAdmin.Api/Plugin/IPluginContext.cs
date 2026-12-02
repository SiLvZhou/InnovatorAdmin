using Innovator.Client;
using Innovator.Server;
using System.Collections.Generic;

namespace InnovatorAdmin.Plugin
{
  public interface IPluginContext : ISingleItemContext
  {
    IEnumerable<ICredentials> Credentials { get; }
    void RecordProgress(int percent, string message);
  }
}
