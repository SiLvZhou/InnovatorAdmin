namespace InnovatorAdmin.Editor
{
  public class SqlColumn
  {
    public string Name { get; set; }
    public string Type { get; set; }

    public SqlColumn() { }
    public SqlColumn(string name, string type)
    {
      this.Name = name;
      this.Type = type;
    }
  }
}
