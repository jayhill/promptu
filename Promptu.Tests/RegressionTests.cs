using ZachJohnson.Promptu.Collections;
using ZachJohnson.Promptu.Itl.AbstractSyntaxTree;
using static ZachJohnson.Promptu.Tests.TestCommand;

namespace ZachJohnson.Promptu.Tests;

public class RegressionTests
{
    [Fact]
    public void TrieListBulkLookupMatchesTheWholePrefixAndPreservesCasing()
    {
        var index = new TrieList(SortMode.Alphabetical, ["go", "gg", "gone", "GoTo"]);
        Assert.Equal(new[] { "go", "gone" }, index.FindAllThatStartWith("go", CaseSensitivity.Sensitive));
        Assert.Equal(new[] { "GoTo", "go", "gone" },
            index.FindAllThatStartWith("gO", CaseSensitivity.Insensitive).Order(StringComparer.Ordinal));
        Assert.Empty(index.FindAllThatStartWith("got", CaseSensitivity.Sensitive));
        Assert.Equal("GoTo", Assert.Single(index.FindAllThatStartWith("got", CaseSensitivity.Insensitive)));
        index.Remove("go");
        Assert.Equal("gone", Assert.Single(index.FindAllThatStartWith("go", CaseSensitivity.Sensitive)));
    }

    [Fact]
    public void RequiredRangeIncludesTheLastArgumentAndRejectsMissingValues()
    {
        var command = Create(arguments: "<!1-2!>");
        Assert.True(command.TakesParameterCountOf(2));
        Assert.False(command.TakesParameterCountOf(1));
        Assert.Throws<NotEnoughArgumentsConversionException>(() => command.GetSubstitutedArguments(WithArguments("a")));
        Assert.Equal("a b", command.GetSubstitutedArguments(WithArguments("a", "b")));
        Assert.Equal("a b", command.GetSubstitutedArguments(WithArguments("a", "b", "c")));
    }

    [Theory]
    [InlineData("<?1-2:\"missing\"?>", "missing")]
    [InlineData("<?1-2?>", "")]
    public void OptionalRangeUsesFallbackOnlyWhenIncomplete(string template, string fallback)
    {
        var command = Create(arguments: template);
        Assert.Equal(fallback, command.GetSubstitutedArguments(WithArguments("a")));
        Assert.Equal("a b", command.GetSubstitutedArguments(WithArguments("a", "b")));
        Assert.Equal("a b", command.GetSubstitutedArguments(WithArguments("a", "b", "c")));
    }

    [Theory]
    [InlineData("<!2-3!>")]
    [InlineData("<?2-3?>")]
    public void RangeCanStartAfterTheFirstArgumentAndEndAtTheLast(string template) =>
        Assert.Equal("b c", Create(arguments: template).GetSubstitutedArguments(WithArguments("a", "b", "c")));
}
