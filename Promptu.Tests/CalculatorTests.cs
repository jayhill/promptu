using System.Globalization;
using ZachJohnson.Promptu.Calculator;

namespace ZachJohnson.Promptu.Tests;

public class CalculatorTests
{
    [Theory]
    [InlineData("", false)]
    [InlineData("edit", false)]
    [InlineData("search a=b", false)]
    [InlineData("https://example.test/?x=2", false)]
    [InlineData("=", true)]
    [InlineData("=2+2", true)]
    [InlineData("=invalid", true)]
    public void OnlyALeadingEqualsReservesThePrompt(string text, bool expected) =>
        Assert.Equal(expected, PromptCalculator.Handles(text));

    [Theory]
    [InlineData("=2+2", "=4")]
    [InlineData("= 2 + 3 * 4 ", "=14")]
    [InlineData("=(2+3)*4", "=20")]
    [InlineData("=1-2-3", "=-4")]
    [InlineData("=8/4/2", "=1")]
    [InlineData("=17%5", "=2")]
    [InlineData("=2^3^2", "=512")]
    [InlineData("=-2^2", "=-4")]
    [InlineData("=(-2)^2", "=4")]
    [InlineData("=3*-4--5", "=-7")]
    [InlineData("=2(3+4)", "=14")]
    [InlineData("=(2+3)(4-1)", "=15")]
    [InlineData("=2pi/pi", "=2")]
    [InlineData("=2e/e", "=2")]
    [InlineData("=2.5e-3 * 4E3", "=10")]
    [InlineData("=.5 + .5", "=1")]
    [InlineData("=2^-2 * 4", "=1")]
    [InlineData("=SQRT(abs(-81))", "=9")]
    [InlineData("=sqr(25)+2sqrt(9)", "=11")]
    [InlineData("=lg(8)+log(100)+ln(e)", "=6")]
    [InlineData("=sin(PI/2)+cos(0)", "=2")]
    [InlineData("=sin(π/2)", "=1")]
    [InlineData("=arcsin(1)/asin(1)", "=1")]
    [InlineData("=sec(0)+csc(pi/2)", "=2")]
    [InlineData("=-0", "=0")]
    public void EvaluatesInPlace(string prompt, string expected) =>
        Assert.Equal(expected, PromptCalculator.Evaluate(prompt));

    [Theory]
    [InlineData("en-US", "=0.1+0.2", "=0.3")]
    [InlineData("de-DE", "=0,1+0,2", "=0,3")]
    [InlineData("de-DE", "=0.1+0.2", "=0,3")]
    public void ResultsCanBeUsedForTheNextCalculation(string culture, string prompt, string expected)
    {
        var original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
            string result = PromptCalculator.Evaluate(prompt);
            Assert.Equal(expected, result);
            Assert.Equal("=3", PromptCalculator.Evaluate(result + "*10"));
            Assert.Equal("=1", PromptCalculator.Evaluate(PromptCalculator.Evaluate("=1/1e20") + "*1e20"));
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    [Theory]
    [InlineData("=")]
    [InlineData("= ")]
    [InlineData("=2+")]
    [InlineData("=1 2")]
    [InlineData("=1.2.3")]
    [InlineData("=(1+2")]
    [InlineData("=1+2)")]
    [InlineData("=sqrt()")]
    [InlineData("=1/0")]
    [InlineData("=1%0")]
    [InlineData("=sqrt(-1)")]
    [InlineData("=log(0)")]
    [InlineData("=asin(2)")]
    [InlineData("=10^9999")]
    [InlineData("=1e9999")]
    [InlineData("=unknown(1)")]
    [InlineData("=2+2;quit")]
    public void InvalidExpressionsProduceAnEditablePromptError(string input)
    {
        var error = Assert.Throws<ConversionException>(() => PromptCalculator.Evaluate(input));
        Assert.NotEmpty(error.Message);
    }

    [Fact]
    public void PastedInputCannotExhaustTheParserStack()
    {
        Assert.Throws<ConversionException>(() => PromptCalculator.Evaluate("=" + new string('(', 500) + "1" + new string(')', 500)));
        Assert.Throws<ConversionException>(() => PromptCalculator.Evaluate("=" + string.Join("^", Enumerable.Repeat("1", 500))));
        Assert.Throws<ConversionException>(() => PromptCalculator.Evaluate("=" + new string('1', 5000)));
    }
}
