using System.Drawing;

namespace ZachJohnson.Promptu;

internal sealed class FileIconLoadOrder(string path, int indexTo) : IconLoadOrder(indexTo)
{
    public override Bitmap Read(IconSize size)
    {
        using var icon = InternalGlobals.GuiManager.ToolkitHost.ExtractFileIcon(path, size);
        return icon?.ToBitmap();
    }
}
