using Innovator.Client;
using InnovatorAdmin.Controls;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Reflection;

namespace InnovatorAdmin.Scripts
{
  public class ScriptManager
  {
    private Dictionary<string, Type> _scripts = new Dictionary<string,Type>();

    public IEnumerable<string> ScriptNames
    {
      get { return _scripts.Keys; }
    }

    public string GetName(IAsyncScript script)
    {
      return GetName(script.GetType());
    }
    private string GetName(Type type)
    {
      var nameAttr = type.GetCustomAttribute<DisplayNameAttribute>();
      return nameAttr == null ? type.Name : nameAttr.DisplayName;
    }

    public bool TryGetNewScript(string name, out IAsyncScript script)
    {
      Type type;
      script = null;
      if (_scripts.TryGetValue(name, out type))
      {
        script = FastObjectFactory.CreateObject<IAsyncScript>(type);
        return true;
      }
      return false;
    }

    public IAsyncScript PromptForScript(IntPtr owner)
    {
      var selected = FilterSelect.Show(_scripts.Keys, "Select a script", owner);
      return selected != null && TryGetNewScript(selected, out var script) ? script : null;
    }

    private static ScriptManager _instance;

    public static ScriptManager Instance { get { return _instance; } }

    static ScriptManager()
    {
      var assemblies = new List<Assembly>();
      assemblies.Add(Assembly.GetExecutingAssembly());
      _instance = new ScriptManager();

      var types = assemblies
        .SelectMany(a => a.GetTypes())
        .Where(t => typeof(IAsyncScript).IsAssignableFrom(t));
      foreach (var type in types)
      {
        _instance._scripts[_instance.GetName(type)] = type;
      }
    }
  }
}
