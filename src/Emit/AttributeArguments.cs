using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Microsoft.CodeAnalysis;

namespace Neemle.JsonLite.Emit;

// The one reader of an attribute argument. Roslyn's TypedConstant.Value throws InvalidOperationException for an array, and
// is null for a value that did not resolve; TypedConstant.Values is the array accessor and throws for anything else. So no
// code reads either directly: BannedSymbols.txt bans both (RS0030, an error under -warnaserror) and the single access
// below is the only one allowed. An argument is read only when it is a primitive, an enum value or a type, AND is a T;
// every other argument (an array, an error, a null, a value of another type) reads as false. The ban is on statically
// bound accesses in this project; it does not see reflection.
internal static class AttributeArguments
{
    public static bool TryRead<T>(TypedConstant argument, [MaybeNullWhen(false)] out T value)
    {
        if (argument.Kind is TypedConstantKind.Primitive or TypedConstantKind.Enum or TypedConstantKind.Type)
        {
#pragma warning disable RS0030 // the one place an argument's value is read
            if (argument.Value is T read)
#pragma warning restore RS0030
            {
                value = read;
                return true;
            }
        }
        value = default;
        return false;
    }

    // The string a constructor's first argument carries: a name attribute's name. Null when there is none or it is no string.
    public static string? FirstString(AttributeData attribute) =>
        TryRead<string>(attribute.ConstructorArguments.FirstOrDefault(), out var text) ? text : null;
}
