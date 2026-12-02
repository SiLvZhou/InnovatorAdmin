using System;

namespace InnovatorAdmin.Testing
{
  public class AssertionFailedException : Exception
  {
    public AssertionFailedException() : base() { }
    public AssertionFailedException(string message) : base(message) { }
    public AssertionFailedException(string message, Exception inner) : base(message, inner) { }
  }
}
