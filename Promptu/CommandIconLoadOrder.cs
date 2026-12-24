using System.Drawing;

namespace ZachJohnson.Promptu;

internal sealed class CommandIconLoadOrder(FileSystemFile file, bool applyNamespaceOverlay, int indexTo)
    : IconLoadOrder(indexTo, applyNamespaceOverlay)
{
    public override Bitmap Read(IconSize size) => file.Exists ? IconCache.Read(file.Path) : null;
}
