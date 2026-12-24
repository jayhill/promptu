using ZachJohnson.Promptu.UIModel;

namespace ZachJohnson.Promptu.Tests;

public class CellPasteTests
{
    private readonly List<(int Row, int Column, string Value)> writes = [];
    private readonly List<int> refreshed = [];

    private void Paste(string text, IEnumerable<CellAddress> selection, bool showTranslations = true)
    {
        CellPaste.Apply(text, selection, 5, 2, column => column == 0 || showTranslations,
            (row, column, value) =>
            {
                if (column == 0 && value == "duplicate") return false;
                writes.Add((row, column, value));
                return true;
            }, refreshed.Add);
    }

    [Theory]
    [InlineData("hello")]
    [InlineData("  preserve spaces  ")]
    [InlineData(@"C:\Program Files\editor.exe")]
    [InlineData("東京 & café")]
    public void PasteInTranslationDoesNotTouchTheValue(string text)
    {
        Paste(text, [new(3, 1)]);
        Assert.Equal((3, 1, text), Assert.Single(writes));
        Assert.Equal(3, Assert.Single(refreshed));
    }

    [Fact]
    public void ExtraFieldsCannotWrapFromTranslationBackToValue()
    {
        Paste("first\tsecond\r\nthird", [new(2, 1)]);
        Assert.Equal((2, 1, "first"), Assert.Single(writes));
    }

    [Fact]
    public void PastingAPairFromValueFillsBothVisibleColumnsOnce()
    {
        Paste("key\ttranslation\r\n", [new(1, 0)]);
        Assert.Equal(new[] { (1, 0, "key"), (1, 1, "translation") }, writes);
        Assert.Equal(1, Assert.Single(refreshed));
    }

    [Fact]
    public void AnExplicitlyEmptyTranslationClearsItButAnAbsentFieldDoesNot()
    {
        Paste("first\t\nsecond", [new(0, 0), new(0, 1), new(1, 0), new(1, 1)]);
        Assert.Equal(new[] { (0, 0, "first"), (0, 1, ""), (1, 0, "second") }, writes);
    }

    [Fact]
    public void HiddenTranslationIsPreserved()
    {
        Paste("key\treplacement", [new(1, 0), new(1, 1)], showTranslations: false);
        Assert.Equal((1, 0, "key"), Assert.Single(writes));
    }

    [Fact]
    public void MultipleTranslationsAreFilledTopDownRegardlessOfSelectionOrder()
    {
        Paste("one\r\ntwo\r\nthree", [new(3, 1), new(2, 1)]);
        Assert.Equal(new[] { (2, 1, "one"), (3, 1, "two") }, writes);
        Assert.Equal(new[] { 2, 3 }, refreshed);
    }

    [Fact]
    public void SparseSelectionsKeepClipboardOffsetsAndSkipUnselectedCells()
    {
        Paste("a\tb\nc\td\ne\tf", [new(1, 0), new(3, 1)]);
        Assert.Equal(new[] { (1, 0, "a"), (3, 1, "f") }, writes);
    }

    [Fact]
    public void DuplicateValueRejectsItsTranslationAndAllowsFollowingRows()
    {
        Paste("duplicate\twrong\nnew\tright", [new(0, 0), new(0, 1), new(1, 0), new(1, 1)]);
        Assert.Equal(new[] { (1, 0, "new"), (1, 1, "right") }, writes);
        Assert.Equal(1, Assert.Single(refreshed));
    }

    [Fact]
    public void NoValidDestinationOrEmptyClipboardDoesNothing()
    {
        Paste("text", []);
        Paste("text", [new(-1, 0), new(5, 0), new(1, 2)]);
        Paste("text", [new(1, 1)], showTranslations: false);
        Paste("", [new(1, 1)]);
        Assert.Empty(writes);
        Assert.Empty(refreshed);
    }
}
