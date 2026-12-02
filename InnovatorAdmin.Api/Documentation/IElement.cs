namespace InnovatorAdmin.Documentation
{
  public interface IElement
  {
    T Visit<T>(IElementVisitor<T> visitor);
  }
}
