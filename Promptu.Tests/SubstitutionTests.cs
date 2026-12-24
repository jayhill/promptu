using ZachJohnson.Promptu.Itl;
using ZachJohnson.Promptu.Itl.AbstractSyntaxTree;
using ZachJohnson.Promptu.UserModel;
using static ZachJohnson.Promptu.Tests.TestCommand;

namespace ZachJohnson.Promptu.Tests;

public class SubstitutionTests
{
    [Fact]
    public void DriveUsesTheApplicationDirectoryForBundledAndLooseBuilds()
    {
        string root = Path.GetPathRoot(AppContext.BaseDirectory);
        var command = Create(arguments: @"$drive$\Tools\editor.exe");
        Assert.Equal(root.TrimEnd(Path.DirectorySeparatorChar) + @"\Tools\editor.exe",
            command.GetSubstitutedArguments(WithArguments()));
    }

    [Theory]
    [InlineData("", "")]
    [InlineData("literal only", "literal only")]
    [InlineData("<!1!>", "first")]
    [InlineData("<!2!>", "two words")]
    [InlineData("<!3!>-<!1!>-<!3!>", "三-first-三")]
    [InlineData("--query=\"<!2!>\"", "--query=\"two words\"")]
    [InlineData("<!n!>", "first two words 三 last")]
    [InlineData("<!N!>", "first two words 三 last")]
    [InlineData("<!2-n!>", "two words 三 last")]
    [InlineData("<!1-2!>", "first two words")]
    [InlineData("<?2-3?>", "two words 三")]
    [InlineData("<?n?>", "first two words 三 last")]
    [InlineData("<?2-n?>", "two words 三 last")]
    [InlineData("<?1:\"fallback\"?>", "first")]
    [InlineData("<?5:\"two words\"?>", "two words")]
    [InlineData("[<?5?>]", "[]")]
    [InlineData("<!1!><?2?><!3!>", "firsttwo words三")]
    public void ExpandsArgumentTemplates(string template, string expected)
    {
        var command = Create(arguments: template);
        Assert.Equal(expected, command.GetSubstitutedArguments(WithArguments("first", "two words", "三", "last")));
    }

    [Fact]
    public void TargetCanBeSelectedFromInputWithoutStartingAProcess()
    {
        var command = Create(target: "<!1!>.exe");
        Assert.Equal("editor.exe", command.GetSubstitutedExecutionPath(WithArguments("editor")));
        Assert.Equal("viewer.exe", command.GetSubstitutedExecutionPath(WithArguments("viewer")));
    }

    [Fact]
    public void EnvironmentExpansionRunsAfterArgumentReplacement()
    {
        var name = "PROMPTU_TEST_" + Guid.NewGuid().ToString("N");
        Environment.SetEnvironmentVariable(name, "two words");
        try
        {
            var command = Create(arguments: $"%{name}% / <!1!> / %{name}_MISSING%");
            Assert.Equal($"two words / two words / %{name}_MISSING%", command.GetSubstitutedArguments(WithArguments($"%{name}%")));
        }
        finally
        {
            Environment.SetEnvironmentVariable(name, null);
        }
    }

    [Fact]
    public void NestedFunctionsAreParsedWithoutInvokingPlugins()
    {
        var expression = new ItlCompiler().Compile(ItlType.Standard, "<outer(inner(\"a,b\"),!1!)>", out var feedback);
        Assert.False(feedback.Has(FeedbackType.Error));
        var outer = Assert.IsType<FunctionCall>(OnlyChild(OnlyChild(expression)));
        Assert.Equal("outer", outer.Identifier.Name);
        var inner = Assert.IsType<FunctionCall>(OnlyChild(outer.Parameters[0]));
        Assert.Equal("inner", inner.Identifier.Name);
        Assert.Equal("a,b", Assert.Single(inner.Parameters).ConvertToString(WithArguments()));
        Assert.Equal("supplied", outer.Parameters[1].ConvertToString(WithArguments("supplied")));

        static Expression OnlyChild(Expression group) => Assert.Single(Assert.IsType<ExpressionGroup>(group).Expressions);
    }

    [Theory]
    [InlineData("1", 1, null, false)]
    [InlineData("n", 1, null, true)]
    [InlineData("2-n", 2, null, true)]
    [InlineData("3-5", 3, 5, true)]
    public void ParameterHelpUnderstandsRanges(string display, int start, int? end, bool range)
    {
        CommandParameterMetaInfo.ConvertParameterNumberOrRange(display, out var first, out var last, out var isRange);
        Assert.Equal((start, end, range), (first, last, isRange));
        var info = new CommandParameterMetaInfo(display, first, isRange, last, "", null, false);
        Assert.True(info.Encompasses(start));
        Assert.False(info.Encompasses(start - 1));
        Assert.Equal(range && end == null, info.Encompasses(99));
        if (end.HasValue)
        {
            Assert.True(info.Encompasses(end.Value));
            Assert.False(info.Encompasses(end.Value + 1));
        }
    }

    [Theory]
    [InlineData("0")]
    [InlineData("2-1")]
    [InlineData("2-2")]
    [InlineData("2147483648")]
    public void ParameterHelpRejectsInvalidBounds(string display) =>
        Assert.Throws<ArgumentException>(() => CommandParameterMetaInfo.ConvertParameterNumberOrRange(display, out _, out _, out _));

    [Fact]
    public void MissingAndExplicitlyEmptyArgumentsAreDifferent()
    {
        var command = Create(arguments: "<?1:\"default\"?>");
        Assert.Equal("default", command.GetSubstitutedArguments(WithArguments()));
        Assert.Equal("", command.GetSubstitutedArguments(WithArguments("")));
        Assert.Equal("override", command.GetSubstitutedArguments(WithArguments("override")));
    }

    [Fact]
    public void ParsingAndSubstitutionPreserveQuotedValuesAndDoNotReinterpretInputAsCode()
    {
        var parts = Command.ExtractSimpleNameAndParametersFrom("search \"two words\" <!1!>");
        var command = Create(parts[0], "--term=\"<!1!>\" --literal=<!2!>", directory: @"C:\Work\<!1!>");
        var data = WithArguments(parts[1..]);
        Assert.Equal("--term=\"two words\" --literal=<!1!>", command.GetSubstitutedArguments(data));
        Assert.Equal(@"C:\Work\two words", command.GetSubstitutedStartupDirectory(data));
    }

    [Theory]
    [InlineData("<!1!>")]
    [InlineData("<!n!>")]
    [InlineData("prefix <!2!>")]
    public void MissingRequiredValuesFailAtEvaluation(string template) =>
        Assert.Throws<NotEnoughArgumentsConversionException>(() => Create(arguments: template).GetSubstitutedArguments(WithArguments()));

    [Theory]
    [InlineData("<?1?>", "")]
    [InlineData("<?n?>", "")]
    [InlineData("<?2-n?>", "")]
    [InlineData("<?n:\"all\"?>", "all")]
    public void EmptyInputSupportsOptionalValues(string template, string expected) =>
        Assert.Equal(expected, Create(arguments: template).GetSubstitutedArguments(WithArguments()));

    [Theory]
    [InlineData("constant", 0, 0)]
    [InlineData("<!1!>", 1, 1)]
    [InlineData("<!2!>", 2, 2)]
    [InlineData("<?3?>", 0, 3)]
    [InlineData("<!1!> <?2?>", 1, 2)]
    [InlineData("<!n!>", 1, null)]
    [InlineData("<?n?>", 0, null)]
    [InlineData("<!1-3!>", 3, 3)]
    public void ParameterCountsDriveCommandMatching(string template, int minimum, int? maximum)
    {
        var command = Create(arguments: template);
        Assert.Equal(minimum, command.GetMininumNumberOfParameters());
        Assert.Equal(maximum, command.GetMaximumNumberOfParameters());
        for (int count = 0; count <= 6; count++)
            Assert.Equal(count >= minimum && (maximum == null || count <= maximum), command.TakesParameterCountOf(count));
    }

    [Fact]
    public void CountsIncludeExecutionPathAndWorkingDirectory()
    {
        var command = Create(target: "<!1!>.exe", arguments: "<?2?>", directory: @"D:\<?3?>");
        Assert.Equal(1, command.GetMininumNumberOfParameters());
        Assert.Equal(3, command.GetMaximumNumberOfParameters());
    }

    [Theory]
    [InlineData("<!0!>")]
    [InlineData("<!abc!>")]
    [InlineData("<!3-1!>")]
    [InlineData("<!n-3!>")]
    [InlineData("<?1:?>")]
    [InlineData("test <!1!")]
    public void InvalidTemplatesProvideEditorFeedbackAndCannotExecute(string template)
    {
        new ItlCompiler().Compile(ItlType.Standard, template, out var feedback, out var plain);
        Assert.False(plain);
        Assert.Contains(feedback, message => message.MessageType == FeedbackType.Error && !string.IsNullOrWhiteSpace(message.Description));
        Assert.Throws<ParseException>(() => Create(arguments: template).GetSubstitutedArguments(WithArguments("a")));
    }
}
