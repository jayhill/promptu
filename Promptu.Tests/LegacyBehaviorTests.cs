using ZachJohnson.Promptu.Collections;
using ZachJohnson.Promptu.Itl.AbstractSyntaxTree;
using static ZachJohnson.Promptu.Tests.TestCommand;

namespace ZachJohnson.Promptu.Tests;

// Characterizations of existing defects. Change these expectations when fixing the corresponding behavior.
public class LegacyBehaviorTests
{
    [Fact]
    public void TrieListBulkLookupRepeatsTheFirstPrefixCharacter()
    {
        var index = new TrieList(SortMode.Alphabetical, ["go", "gg"]);
        Assert.Equal("go", index.TryFind("go", CaseSensitivity.Sensitive));
        Assert.Equal("gg", Assert.Single(index.FindAllThatStartWith("go", CaseSensitivity.Sensitive)));
    }

    [Fact]
    public void RequiredRangeEndingAtTheLastArgumentPassesMatchingButFailsEvaluation()
    {
        var command = Create(arguments: "<!1-2!>");
        Assert.True(command.TakesParameterCountOf(2));
        Assert.Throws<NotEnoughArgumentsConversionException>(() => command.GetSubstitutedArguments(WithArguments("a", "b")));
        Assert.Equal("a b", command.GetSubstitutedArguments(WithArguments("a", "b", "c")));
    }

    [Fact]
    public void OptionalRangeEndingAtTheLastArgumentUsesItsFallback()
    {
        var command = Create(arguments: "<?1-2:\"missing\"?>");
        Assert.Equal("missing", command.GetSubstitutedArguments(WithArguments("a", "b")));
        Assert.Equal("a b", command.GetSubstitutedArguments(WithArguments("a", "b", "c")));
    }
}
