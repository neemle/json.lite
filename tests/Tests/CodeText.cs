using System.Text.RegularExpressions;
using Xunit;

namespace Neemle.JsonLite.Tests;

// Composer formats every render (four-space indentation, lists and chains broken at 120 columns), so where a line
// breaks in the generated code is layout, not meaning. These checks look for a piece of code whatever its whitespace.
internal static class CodeText
{
    public static void Contains(string expected, string text) => Assert.Contains(Squash(expected), Squash(text));

    public static void DoesNotContain(string expected, string text) => Assert.DoesNotContain(Squash(expected), Squash(text));

    private static string Squash(string code) => Regex.Replace(code, @"\s+", "");
}
