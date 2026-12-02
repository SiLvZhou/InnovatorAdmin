using System.IO;

namespace InnovatorAdmin.Plugin
{
  public interface IPluginResult
  {
    int Count { get; }
    void Write(TextWriter writer);
  }
}
