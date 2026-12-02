using System;

namespace InnovatorAdmin.Testing
{
  public class TestRun : ITestVisitable
  {
    public string Name { get; set; }
    public DateTime Start { get; set; }
    public long ElapsedMilliseconds { get; set; }
    public TestResult Result { get; set; }
    public int ErrorLine { get; set; }
    public string Message { get; set; }
    public string ErrorXml { get; set; }

    public void Visit(ITestVisitor visitor)
    {
      visitor.Visit(this);
    }
  }
}
