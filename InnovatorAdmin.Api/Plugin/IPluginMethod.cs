using System.Threading.Tasks;

namespace InnovatorAdmin.Plugin
{
  public interface IPluginMethod
  {
    Task<IPluginResult> Execute(IPluginContext arg);
  }
}
