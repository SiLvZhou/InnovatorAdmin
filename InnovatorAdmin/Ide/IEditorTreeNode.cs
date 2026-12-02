using System.Collections.Generic;

namespace InnovatorAdmin
{
  public interface IEditorTreeNode
  {
    InnovatorAdmin.Editor.IconInfo Image { get; }
    string Name { get; }
    string Description { get; }
    bool HasChildren { get; }

    IEnumerable<IEditorScript> GetScripts();
    IEnumerable<IEditorTreeNode> GetChildren();
  }
}
