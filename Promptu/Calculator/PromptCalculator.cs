using System;
using System.Globalization;

namespace ZachJohnson.Promptu.Calculator;

internal static class PromptCalculator
{
    internal static bool Handles(string text) => text.StartsWith('=');

    internal static string Evaluate(string prompt)
    {
        if (!Handles(prompt)) throw new ArgumentException("Expected a calculator prompt.", nameof(prompt));
        if (prompt.Length > 4096) throw new ConversionException("Expression is too long.");

        var culture = CultureInfo.CurrentCulture;
        string expression = prompt[1..];
        if (culture.NumberFormat.NumberDecimalSeparator == ",") expression = expression.Replace(',', '.');

        double value = new Parser(expression).Parse();
        // Keep the result editable, including very small/large values in scientific notation.
        if (value == 0) return "=0";
        return "=" + value.ToString(double.IsInteger(value) ? "R" : "G15", culture);
    }

    private sealed class Parser(string text)
    {
        private int position;
        private char Current => position < text.Length ? text[position] : '\0';

        internal double Parse()
        {
            double result = Sum(0);
            if (position != text.Length) throw Error("Unexpected input");
            return result;
        }

        private double Sum(int depth)
        {
            double value = Product(depth);
            while (true)
            {
                if (Take('+')) value = Finite(value + Product(depth));
                else if (Take('-')) value = Finite(value - Product(depth));
                else return value;
            }
        }

        private double Product(int depth)
        {
            double value = Factor(depth);
            while (true)
            {
                if (Take('/') || Take('%'))
                {
                    char op = text[position - 1];
                    double divisor = Factor(depth);
                    if (divisor == 0) throw new ConversionException("Cannot divide by zero.");
                    value = Finite(op == '/' ? value / divisor : value % divisor);
                }
                else if (Take('*') || Current == '(' || char.IsAsciiLetter(Current) || Current == 'π')
                {
                    // Implicit multiplication: 2pi, 3(4+5), (1+2)(3+4).
                    value = Finite(value * Factor(depth));
                }
                else return value;
            }
        }

        private double Factor(int depth)
        {
            if (depth >= 64) throw new ConversionException("Expression is nested too deeply.");
            bool negative = false;
            while (Take('+') || Take('-'))
            {
                if (text[position - 1] == '-') negative = !negative;
            }

            double value = Primary(depth);
            // Exponentiation associates to the right and binds more tightly than negation.
            if (Take('^')) value = Finite(Math.Pow(value, Factor(depth + 1)));
            return negative ? -value : value;
        }

        private double Primary(int depth)
        {
            if (Take('(')) return Parenthesized(depth);
            if (Take('π')) return Math.PI;
            if (!char.IsAsciiLetter(Current)) return Number();

            int start = position;
            while (char.IsAsciiLetter(Current)) position++;
            string name = text[start..position].ToLowerInvariant();
            if (name == "pi") return Math.PI;
            if (name == "e") return Math.E;
            if (!Take('(')) throw Error("Expected '(' after function name");

            double x = Parenthesized(depth);
            return Finite(name switch
            {
                "abs" => Math.Abs(x),
                "sqr" or "sqrt" => Math.Sqrt(x),
                "log" => Math.Log10(x),
                "ln" => Math.Log(x),
                "lg" => Math.Log2(x),
                "sin" => Math.Sin(x),
                "cos" => Math.Cos(x),
                "tan" => Math.Tan(x),
                "csc" => 1 / Math.Sin(x),
                "sec" => 1 / Math.Cos(x),
                "cot" => 1 / Math.Tan(x),
                "asin" or "arcsin" => Math.Asin(x),
                "acos" or "arccos" => Math.Acos(x),
                "atan" or "arctan" => Math.Atan(x),
                "acsc" or "arccsc" => Math.Asin(1 / x),
                "asec" or "arcsec" => Math.Acos(1 / x),
                "acot" or "arccot" => Math.Atan(1 / x),
                _ => throw new ConversionException($"Unknown math function: {name}.")
            });
        }

        private double Parenthesized(int depth)
        {
            double value = Sum(depth + 1);
            if (!Take(')')) throw Error("Expected ')'");
            return value;
        }

        private double Number()
        {
            int start = position;
            while (char.IsAsciiDigit(Current)) position++;
            if (Current == '.')
            {
                position++;
                while (char.IsAsciiDigit(Current)) position++;
            }

            // Only consume e as an exponent when digits follow; 2e means 2 * e.
            if (Current is 'e' or 'E')
            {
                int exponent = position++;
                if (Current is '+' or '-') position++;
                if (!char.IsAsciiDigit(Current)) position = exponent;
                else while (char.IsAsciiDigit(Current)) position++;
            }

            if (!double.TryParse(text.AsSpan(start, position - start), NumberStyles.Float, CultureInfo.InvariantCulture, out double value))
                throw Error("Expected a number");
            return Finite(value);
        }

        private bool Take(char token)
        {
            while (char.IsWhiteSpace(Current)) position++;
            if (Current != token) return false;
            position++;
            return true;
        }

        private static double Finite(double value) => double.IsFinite(value)
            ? value : throw new ConversionException("The result is undefined or too large.");

        private ConversionException Error(string message) => new($"{message} at position {position + 2}.");
    }
}
