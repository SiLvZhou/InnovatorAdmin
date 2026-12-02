using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Controls;

namespace InnovatorAdmin
{
  public class EditorScript : IEditorScript
  {
    private Task<string> _script;
    private List<IEditorScript> _children;

    public bool AutoRun { get; set; }
    public IEnumerable<IEditorScript> Children
    {
      get { return _children ?? Enumerable.Empty<IEditorScript>(); }
    }
    public string Name { get; set; }
    public string Action { get; set; }
    public string Script
    {
      get
      {
        if (_script.IsCompleted)
          return _script.Result;
        return null;
      }
      set
      {
        _script = Task.FromResult(value);
      }
    }
    public Func<Task<string>> ScriptGetter { get; set; }
    public OutputType PreferredOutput { get; set; }

    public EditorScript()
    {
      this.AutoRun = false;
    }

    public EditorScript Add(IEditorScript child)
    {
      if (_children == null)
        _children = new List<IEditorScript>();
      _children.Add(child);
      return this;
    }
    public Task<string> GetScript()
    {
      if (_script == null)
      {
        _script = ScriptGetter.Invoke();
      }
      return _script;
    }

    public static void BuildMenu(ItemCollection items, IEnumerable<IEditorScript> scripts, Func<IEditorScript, Task> callback)
    {
      foreach (var script in scripts)
      {
        if (script.Name.StartsWith("----"))
        {
          items.Add(new Separator());
        }
        else if (script.Children.Any())
        {
          var item = new MenuItem { Header = new TextBlock { Text = script.Name } };
          BuildMenu(item.Items, script.Children, callback);
          items.Add(item);
        }
        else
        {
          var item = new MenuItem { Header = new TextBlock { Text = script.Name } };
          item.Click += async (_, _) =>
          {
            try
            {
              if (!string.IsNullOrEmpty(await script.GetScript()))
                await callback(script);
            }
            catch (Exception ex)
            {
              Utils.HandleError(ex);
            }
          };
          items.Add(item);
        }
      }
    }
  }
}
