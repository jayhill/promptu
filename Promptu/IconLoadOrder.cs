using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading.Tasks;
using ZachJohnson.Promptu.SkinApi;

namespace ZachJohnson.Promptu;

internal abstract class IconLoadOrder(int indexTo, bool applyNamespaceOverlay = false)
{
    public abstract Bitmap Read(IconSize size);

    // The WPF context owns the queue and Images. A new filter replaces the
    // queue, so discard any outstanding result for the previous suggestions.
    internal static async Task ProcessAsync(Queue<IconLoadOrder> orders, IconSize size,
        Func<bool> isCurrent, Action<IconLoadOrder, Bitmap> display)
    {
        while (orders.TryDequeue(out var order))
        {
            try
            {
                if (!isCurrent()) return;
                using var bitmap = await Task.Run(() => order.Read(size));
                if (!isCurrent()) return;
                if (bitmap != null) display(order, bitmap);
            }
            catch (Exception error)
            {
                IconCache.Report("suggestion display", error);
            }
        }
    }

    public void Display(ISuggestionProvider provider, Bitmap bitmap)
    {
        var toolkit = InternalGlobals.GuiManager.ToolkitHost;
        var image = applyNamespaceOverlay
            ? toolkit.Images.CreateCompositeWithNamespaceOverlay(bitmap)
            : toolkit.ConvertImage(bitmap);
        if (image == null) return;

        while (provider.Images.Count <= indexTo) provider.Images.Add(null);
        provider.Images[indexTo] = image;
        provider.RefreshThreadSafe();
    }
}
