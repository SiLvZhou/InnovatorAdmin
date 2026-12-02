using System;

namespace InnovatorAdmin
{
  [Flags]
  public enum PropertyVisibility
  {
    None = 0,
    MainGrid = 1,
    RelationshipGrid = 2,
    Both = 3
  }
}
