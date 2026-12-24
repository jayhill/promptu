using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;

namespace ZachJohnson.Promptu;

internal static class IconCache
{
    internal const int MaxBytes = 1024 * 1024;

    // Icons are optional. Isolate each operation, including third-party shell handlers
    // and GDI+, which can report malformed images as OutOfMemoryException.
    internal static void Try(string operation, Action action)
    {
        try
        {
            action();
        }
        catch (Exception error)
        {
            Report(operation, error);
        }
    }

    internal static void Report(string operation, Exception error) =>
        Trace.TraceWarning("Skipping icon during {0}: {1} (0x{2:X8})", operation, error.GetType().Name, error.HResult);

    internal static void Replace(string path, Action<Stream> write)
    {
        string directory = Path.GetDirectoryName(path);
        Directory.CreateDirectory(directory);
        string temporary = Path.Combine(directory, Path.GetRandomFileName() + ".tmp");
        var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        try
        {
            using (output) write(output);
            File.Move(temporary, path, overwrite: true);
        }
        catch
        {
            File.Delete(temporary);
            throw;
        }
    }

    internal static Bitmap Read(string path)
    {
        using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        if (input.Length is <= 0 or > MaxBytes)
            throw new InvalidDataException("Invalid cached icon length.");

        byte[] bytes = new byte[input.Length];
        input.ReadExactly(bytes);
        return Decode(bytes);
    }

    internal static Bitmap Decode(byte[] bytes)
    {
        if (bytes.Length is 0 or > MaxBytes)
            throw new InvalidDataException("Invalid icon length.");

        using var stream = new MemoryStream(bytes, writable: false);
        if (bytes is [0, 0, 1, 0, ..])
        {
            using var icon = new Icon(stream, new Size(32, 32));
            return icon.ToBitmap();
        }

        // Reject HTML error pages before handing them to the native decoder.
        // Sites often serve PNG, JPEG, GIF or BMP instead of ICO.
        if (bytes is not ([137, 80, 78, 71, 13, 10, 26, 10, ..] or [255, 216, 255, ..]
            or [71, 73, 70, 56, ..] or [66, 77, ..]))
            throw new InvalidDataException("Unrecognized icon format.");

        // Delay pixel decoding until after checking the dimensions. Return a copy
        // so the bitmap owns its pixels after the source stream closes.
        using var image = Image.FromStream(stream, useEmbeddedColorManagement: false, validateImageData: false);
        if (image.Width > 1024 || image.Height > 1024)
            throw new InvalidDataException("Icon dimensions exceed the cache limit.");
        return new Bitmap(image);
    }
}
