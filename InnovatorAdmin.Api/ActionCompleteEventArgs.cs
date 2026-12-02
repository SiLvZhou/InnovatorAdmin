using System;

namespace InnovatorAdmin
{
  public class ActionCompleteEventArgs : EventArgs
  {
    public Exception Exception { get; set; }
  }
}
