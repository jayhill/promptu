using ZachJohnson.Promptu.Skins;
using ZachJohnson.Promptu.UserModel;

namespace ZachJohnson.Promptu.Tests;

public class CommandParsingTests
{
    [Theory]
    [InlineData("edit", "edit")]
    [InlineData("edit file.txt", "edit", "file.txt")]
    [InlineData("git.log --oneline -5", "git.log", "--oneline", "-5")]
    [InlineData("open \"C:\\\\Program Files\\\\App.exe\" /q", "open", @"C:\Program Files\App.exe", "/q")]
    [InlineData("find \"a\\b\"", "find", "ab")]
    [InlineData("find  x ", "find", "", "x")]
    [InlineData("find \"two words\" \"second phrase\"", "find", "two words", "second phrase")]
    [InlineData("find \"\" tail", "find", "", "tail")]
    [InlineData("find \"still typing", "find", "still typing")]
    [InlineData("search 東京 café", "search", "東京", "café")]
    [InlineData("send a,b --name=value", "send", "a,b", "--name=value")]
    [InlineData("search \"a \\\"quote\\\" here\"", "search", "a \"quote\" here")]
    public void SimpleParsingSeparatesArguments(string text, params string[] expected) =>
        Assert.Equal(expected, Command.ExtractSimpleNameAndParametersFrom(text));

    [Fact]
    public void QuotingEscapesWindowsPathsForParsing()
    {
        const string path = @"C:\Data\logs";
        var quoted = SuggestionUtilities.QuotizeCommandExecution("open " + path);
        Assert.Equal(new[] { "open", path }, Command.ExtractSimpleNameAndParametersFrom(quoted));
    }

    [Theory]
    [InlineData("now()", "now")]
    [InlineData("join(one, two)", "join", "one", "two")]
    [InlineData("join(\"a,b\", c)", "join", "\"a,b\"", "c")]
    [InlineData("join( a , , c )", "join", "a", "", "c")]
    [InlineData("join(a, b", "join", "a", "b")]
    [InlineData("edit (draft)", "edit", "(draft)")]
    public void SuggestionsDistinguishCallsFromCommands(string text, params string[] expected) =>
        Assert.Equal(expected, SuggestionUtilities.ExtractNameAndParametersFrom(text));

    [Theory]
    [InlineData("git.log", null)]
    [InlineData("git.log --all", "git.log")]
    [InlineData("format(a,b)", "format")]
    public void SuggestionsIdentifyTheItemBeforeItsArguments(string text, string expected) =>
        Assert.Equal(expected, SuggestionUtilities.GetItemNameFrom(text));

    [Fact]
    public void EditingPreservesOriginalQuotes() =>
        Assert.Equal(new[] { "edit", "\"two words\"", "\"\"", "end" },
            Command.ExtractNameAndParametersFrom("edit \"two words\" \"\" end"));

    [Theory]
    [InlineData("edit a b", "edit \"a\" \"b\"")]
    [InlineData("edit \"a b\"", "edit \"a b\"")]
    [InlineData("edit", "edit")]
    public void QuotingIsStable(string input, string expected)
    {
        var quoted = SuggestionUtilities.QuotizeCommandExecution(input);
        Assert.Equal(expected, quoted);
        Assert.Equal(quoted, SuggestionUtilities.QuotizeCommandExecution(quoted));
    }

    [Theory]
    [InlineData("go a a", 0, "a", "go new a")]
    [InlineData("go a a", 1, "a", "go a new")]
    [InlineData("go a a", 2, "a", "go a a")]
    [InlineData("go a b", 1, "a", "go a b")]
    [InlineData("go \"a b\" c", 1, "c", "go \"a b\" new")]
    public void EditingReplacesOnlyTheMatchingPosition(string text, int index, string old, string expected) =>
        Assert.Equal(expected, SuggestionUtilities.ReplaceCommandParameter(text, index, old, "new"));

    [Theory]
    [InlineData("go", -1)]
    [InlineData("go ", 0)]
    [InlineData("go \"two words", 0)]
    [InlineData("go \"two words\" next", 1)]
    [InlineData("go one two ", 2)]
    [InlineData("fn(a,b", 1)]
    public void ParameterHelpTracksCaret(string text, int expected) =>
        Assert.Equal(expected, SuggestionUtilities.GetCurrentParameterIndex(text, text.Length));

    [Fact]
    public void InvalidInputsAreRejected()
    {
        Assert.Throws<ArgumentNullException>(() => Command.ExtractNameAndParametersFrom(null));
        Assert.Throws<ArgumentNullException>(() => Command.ExtractSimpleNameAndParametersFrom(null));
        Assert.Throws<ArgumentOutOfRangeException>(() => SuggestionUtilities.GetCurrentParameterIndex("go", 3));
        Assert.Throws<ArgumentOutOfRangeException>(() => SuggestionUtilities.ReplaceCommandParameter("go", -1, "go", "x"));
    }
}
