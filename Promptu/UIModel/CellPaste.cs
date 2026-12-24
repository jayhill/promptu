using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace ZachJohnson.Promptu.UIModel;

internal static class CellPaste
{
    internal static void Apply(string text, IEnumerable<CellAddress> selection, int rowCount, int columnCount,
        Func<int, bool> isVisible, Func<int, int, string, bool> tryWrite, Action<int> refreshRow)
    {
        if (string.IsNullOrEmpty(text)) return;

        // Snapshot before writing: grid notifications can change the live selection.
        var cells = selection.Where(cell => cell.Row >= 0 && cell.Row < rowCount &&
                cell.Column >= 0 && cell.Column < columnCount && isVisible(cell.Column))
            .Select(cell => (cell.Row, cell.Column)).ToHashSet();
        if (cells.Count == 0) return;

        int firstColumn = cells.Min(cell => cell.Column);
        int lastRow = cells.Max(cell => cell.Row);
        using var reader = new StringReader(text);
        for (int row = cells.Min(cell => cell.Row); row <= lastRow; row++)
        {
            if (reader.ReadLine() is not string line) break;
            var fields = line.Split('\t');
            bool changed = false;
            for (int offset = 0; offset < fields.Length && firstColumn + offset < columnCount; offset++)
            {
                int column = firstColumn + offset;
                // A single starting cell can receive a tab-separated pair. A range
                // limits the paste to the explicitly selected cells and rows.
                if (!isVisible(column) || (cells.Count > 1 && !cells.Contains((row, column)))) continue;
                // A rejected value must not attach its translation to the old value.
                if (!tryWrite(row, column, fields[offset])) break;
                changed = true;
            }

            if (changed) refreshRow(row);
        }
    }
}
