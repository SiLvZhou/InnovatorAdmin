using System;

namespace InnovatorAdmin.Controls
{
  internal static class ExportDraft
  {
    internal static InstallScript Create(InstallScript source = null)
    {
      var draft = new InstallScript { Lines = Array.Empty<InstallItem>() };
      if (source == null)
        return draft;

      if (source.Title != null)
        draft.Title = source.Title;
      draft.Created = source.Created;
      draft.Creator = source.Creator;
      draft.Description = source.Description;
      draft.ExportUri = source.ExportUri;
      draft.ExportDb = source.ExportDb;
      draft.IsMerge = source.IsMerge;
      draft.Modified = source.Modified;
      draft.Version = source.Version;
      draft.Website = source.Website;
      draft.DependencySorted = source.DependencySorted;
      draft.SupportedVersions.AddRange(source.SupportedVersions);
      return draft;
    }

    internal static ItemReference CopyReference(ItemReference source)
    {
      var copy = source.Clone();
      copy.Levels = source.Levels;
      copy.SystemProps = source.SystemProps;
      return copy;
    }
  }
}
