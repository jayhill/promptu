using ZachJohnson.Promptu.Collections;
using ZachJohnson.Promptu.UserModel;
using ZachJohnson.Promptu.UserModel.Collections;
using static ZachJohnson.Promptu.Collections.CaseSensitivity;

namespace ZachJohnson.Promptu.Tests;

public class MatchingTests
{
    [Theory]
    [InlineData("SE", "setup")]
    [InlineData("qu", "quit")]
    [InlineData("HEL", "help")]
    [InlineData("Ab", "about")]
    public void BuiltInCommandsAreAvailableWithoutUserLists(string prefix, string expected)
    {
        var composite = new FunctionsCommandsComposite(new ListCollection(), onlyEnabledLists: true);
        Assert.False(composite.Contains(prefix));
        Assert.True(composite.Contains(expected.ToUpperInvariant()));
        Assert.Equal(expected, composite.TryFind(prefix));
        Assert.Equal(expected, Assert.Single(composite.FindAllThatStartWith(prefix)).Key);
        composite.Regenerate();
        Assert.Equal(expected, composite.TryFind(prefix));
    }

    [Fact]
    public void RecentMatchesPreferLastAdditionWhileAlphabeticMatchesPreferFirstWord()
    {
        string[] names = ["edit", "edit.log", "edit.settings"];
        var recent = new TrieList(SortMode.DecendingFromLastAdded, names);
        var alphabetical = new TrieList(SortMode.Alphabetical, names);
        Assert.Equal("edit.settings", recent.TryFind("ed", Sensitive));
        Assert.Equal("edit", alphabetical.TryFind("ed", Sensitive));
        Assert.Null(recent.TryFind("ED", Sensitive));
        Assert.Equal("edit.settings", recent.TryFind("ED", Insensitive));
    }

    [Theory]
    [InlineData("git.log")]
    [InlineData("run,r")]
    [InlineData("web-search_2")]
    [InlineData("検索")]
    public void AcceptsCommandNames(string name) => Assert.True(Command.IsValidName(name));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Setup")]
    [InlineData("QUIT")]
    [InlineData("help")]
    [InlineData("About")]
    [InlineData(".leading")]
    [InlineData("trailing.")]
    [InlineData("ok,bad name")]
    [InlineData("a&b")]
    [InlineData("a/b")]
    [InlineData(@"a\b")]
    [InlineData("fn()")]
    [InlineData("a\"b")]
    public void RejectsReservedOrInvalidNames(string name) => Assert.False(Command.IsValidName(name));

    [Fact]
    public void AliasesKeepFirstSpellingAndCannotBeChangedByCallers()
    {
        var command = TestCommand.Create("Editor,ed,ED,editor");
        var aliases = command.GetAliases();
        Assert.Equal(new[] { "Editor", "ed" }, aliases);
        aliases[0] = "changed";
        Assert.Equal(new[] { "Editor,ed,ED,editor", "Editor", "ed" }, command.GetAllPossibleNames());
    }

    [Fact]
    public void ExactLookupCanExcludeAliasesAndReturnsTheCollectionPosition()
    {
        var editor = TestCommand.Create("Edit,e");
        var commands = new CommandCollection { TestCommand.Create("Edit.Settings"), editor };
        Assert.Same(editor, commands.TryGet("e", out var position));
        Assert.Equal(1, position);
        Assert.Null(commands.TryGet("e", true, out position));
        Assert.Null(position);
        Assert.Same(editor, commands.TryGet("Edit,e", true, out _));
        Assert.Null(commands.TryGet("Ed"));
        Assert.Null(commands.TryGet("edit"));
    }

    [Theory]
    [InlineData("find", 1, true)]
    [InlineData("f", 2, true)]
    [InlineData("f", 0, false)]
    [InlineData("find", 3, false)]
    [InlineData("other", 1, false)]
    public void LookupChecksBothNameAndParameterCount(string name, int count, bool matches)
    {
        var find = TestCommand.Create("find,f", "<!1!> <?2?>");
        var commands = new CommandCollection { find };
        Assert.Same(matches ? find : null, commands.TryGet(name, count));
    }

    [Fact]
    public void SuggestionIndexSearchesEachAliasIndividually()
    {
        var commands = new CommandCollection { TestCommand.Create("Git.Log,gl"), TestCommand.Create("git.status,gs") };
        var index = commands.ConstructFindOptimizedStringCollection();
        Assert.Equal("Git.Log", index.TryFind("GIT.L", Insensitive));
        Assert.Equal("git.status", index.TryFind("GIT.S", Insensitive));
        Assert.Equal("gl", index.TryFind("gl", Sensitive));
        Assert.False(index.Contains("Git.Log,gl", Insensitive));
        Assert.False(index.Contains("git", Insensitive));
        Assert.Equal("Git.Log", index.GetCorrectCasing("git.LOG"));
    }

    [Theory]
    [InlineData("g")]
    [InlineData("git")]
    [InlineData("git.")]
    [InlineData("git.log")]
    [InlineData("git.logs")]
    [InlineData("x")]
    [InlineData("É")]
    public void PrefixSearchAgreesWithFilteringInBothCaseModes(string prefix)
    {
        string[] names = ["git", "Git.log", "git.log.all", "Git.status", "go", "éditeur", "mail"];
        foreach (var order in new[] { SortMode.Alphabetical, SortMode.DecendingFromLastAdded })
        {
            // FunctionsCommandsComposite and the history popup both use TrieDictionary.
            var index = new TrieDictionary<Command>(order);
            foreach (var name in names) index.Add(name, TestCommand.Create(name));
            foreach (var mode in new[] { Sensitive, Insensitive })
            {
                var comparison = mode == Sensitive ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
                var expected = names.Where(n => n.StartsWith(prefix, comparison)).Order(StringComparer.Ordinal);
                var matches = index.FindAllThatStartWith(prefix, mode);
                Assert.Equal(expected, matches.Keys.Order(StringComparer.Ordinal));
                Assert.All(matches, pair => Assert.Equal(pair.Key, pair.Value.Name));
            }
        }
    }

    [Fact]
    public void RemovingSharedPrefixesDoesNotLoseLongerCommands()
    {
        var index = new TrieList(SortMode.Alphabetical, ["go", "gone", "going"]);
        index.Remove("go");
        Assert.False(index.Contains("go", Sensitive));
        Assert.Equal("going", index.TryFind("goi", Sensitive));
        Assert.Equal("gone", index.TryFind("gon", Sensitive));
        index.Remove("gone");
        Assert.Equal("going", index.TryFind("go", Sensitive));
        index.Clear();
        Assert.Null(index.TryFind("go", Sensitive));
        index.Add("go");
        Assert.Equal("go", Assert.Single(index));
    }
}
