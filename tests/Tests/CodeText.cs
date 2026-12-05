using System.Text.RegularExpressions;
using Xunit;

namespace Neemle.JsonLite.Tests;

// Composer formats every render (four-space indentation, lists and chains broken at 120 columns), so where a line
// breaks in the generated code is layout, not meaning. These checks look for a piece of code whatever its whitespace.
internal static class CodeText
{
    public static void Contains(string expected, string text) => Assert.Contains(Squash(expected), Squash(text));

    public static void DoesNotContain(string expected, string text) => Assert.DoesNotContain(Squash(expected), Squash(text));

    // The display string of a type as the planner names it, for tests that need the name of a root.
    public static string Display(Microsoft.CodeAnalysis.ITypeSymbol type) => (type.IsReferenceType
        ? type.WithNullableAnnotation(Microsoft.CodeAnalysis.NullableAnnotation.NotAnnotated) : type)
        .ToDisplayString(Microsoft.CodeAnalysis.SymbolDisplayFormat.FullyQualifiedFormat.WithMiscellaneousOptions(
            Microsoft.CodeAnalysis.SymbolDisplayMiscellaneousOptions.EscapeKeywordIdentifiers
            | Microsoft.CodeAnalysis.SymbolDisplayMiscellaneousOptions.UseSpecialTypes));

    private static string Squash(string code) => Regex.Replace(code, @"\s+", "");
}
