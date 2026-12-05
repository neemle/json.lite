using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;

namespace Neemle.JsonLite.Emit;

// A type that Planner.Admit has measured and named. It exists only as the result of Admit: the one call of Create is there
// (BannedSymbols.txt bans it everywhere else, and ISymbol.ToDisplayString with it), so a type reaches the planner's walk, its
// cache, its diagnostics and its generated code only after its parts were counted and charged to the budget, and its name was
// made from at most MaxParts parts. That is a guardrail enforced by the analyzer, not a proof: default(Sized), reflection and
// object.ToString on a symbol are not seen by it.
internal readonly struct Sized
{
    private Sized(ITypeSymbol type, string display)
    {
        Type = type;
        Display = display;
    }

    public ITypeSymbol Type { get; }

    public string Display { get; }

    internal static Sized Create(ITypeSymbol type, string display) => new(type, display);
}

internal sealed partial class Planner
{
    // The limits. A closed type that has more than MaxParts parts, a walk deeper than MaxDepth types, a plan of more than
    // MaxTypes distinct closed types, and a plan that has measured more than MaxFuel parts (every Admit is charged its
    // type's parts, a repeated visit of a type too) are each an error plan: JSONLITE001, and nothing is generated.
    //   - MaxDepth is where System.Text.Json's reader stops as well; no real model nests 64 types in one path.
    //   - MaxParts: a closed type of 256 parts is far beyond a written one (Dictionary<string, List<Foo<Bar>>> has 7).
    //   - MaxTypes: a plan holds one codec per closed type in ONE generated class; 8,192 is thousands of DTOs with the lists,
    //     dictionaries and nullables around them, and plans in well under a second (see docs/contributing/planner-budget.md).
    //     The wide fan (two members per level, each a new closed type) reaches it after 13 levels, where nothing else limits it.
    //   - MaxFuel: the work of measuring and naming types, 2,000,000 parts: 8,192 types of 256 parts would be 2,097,152, so
    //     the fuel bounds what the type cap does not: repeated visits and types near the part limit.
    internal const int MaxDepth = 64;
    internal const int MaxParts = 256;
    internal const int MaxTypes = 8192;
    internal const int MaxFuel = 2_000_000;
    private const int ShownCharacters = 64;
    private const int BriefWeight = 16;

    private static readonly SymbolDisplayFormat Format = SymbolDisplayFormat.FullyQualifiedFormat
        .WithMiscellaneousOptions(SymbolDisplayMiscellaneousOptions.EscapeKeywordIdentifiers | SymbolDisplayMiscellaneousOptions.UseSpecialTypes);

    private int fuel;

    // The one way a limit ends planning: thrown by Admit, and by Visit for the depth and the number of types, and caught once,
    // in Plan. Cancellation is not a limit and is not caught.
    private sealed class Exhausted(Diagnostic diagnostic) : Exception("the plan reached a limit")
    {
        public Diagnostic Diagnostic { get; } = diagnostic;
    }

    // THE choke point. The parts of the type are counted by one iterative walk, charged to the fuel, and only a type within
    // the limits is formatted, so no later code formats, walks, caches or reports a type it was not given by Admit.
    private Sized Admit(ITypeSymbol type, Location? site, string via)
    {
        type = Strip(type);
        var parts = Parts(type);
        fuel += parts;
        if (parts > MaxParts) throw Limit(type, site, via, $"a type has more than {MaxParts} parts");
        if (fuel > MaxFuel) throw Limit(type, site, via, $"the plan measured more than {MaxFuel} type parts");
#pragma warning disable RS0030 // the one place a type is created as Sized and the one place an admitted type is formatted
        return Sized.Create(type, type.ToDisplayString(Format));
#pragma warning restore RS0030
    }

    // The number of parts of a type: itself, its type arguments, its element or pointed-at type, a function pointer's return
    // and parameter types, and its containing types. Counted without recursion and with an early exit just past the limit, so
    // a type that is exponentially larger than its source (a type argument substituted along a chain of generic bases, or a
    // wide fan of arguments) costs at most MaxParts + 1 steps.
    private static int Parts(ITypeSymbol type)
    {
        var pending = new Stack<ITypeSymbol>();
        pending.Push(type);
        var count = 0;
        while (pending.Count > 0 && count <= MaxParts)
        {
            var part = pending.Pop();
            count++;
            if (part is IArrayTypeSymbol array) pending.Push(array.ElementType);
            else if (part is IPointerTypeSymbol pointer) pending.Push(pointer.PointedAtType);
            else if (part is IFunctionPointerTypeSymbol function)
            {
                pending.Push(function.Signature.ReturnType);
                PushChildren(pending, count, function.Signature.Parameters.Select(parameter => parameter.Type));
            }
            else if (part is INamedTypeSymbol named)
            {
                PushChildren(pending, count, named.TypeArguments);
                if (named.ContainingType is { } outer) pending.Push(outer);
            }
        }
        return count;
    }

    // The children of a part, as many as can still matter: once the parts counted and the parts waiting are more than the
    // limit the type is rejected whatever the rest is, so the rest of a very wide argument list is neither visited nor queued.
    private static void PushChildren(Stack<ITypeSymbol> pending, int count, IEnumerable<ITypeSymbol> children)
    {
        foreach (var child in children)
        {
            if (pending.Count + count > MaxParts) return;
            pending.Push(child);
        }
    }

    private Exhausted Limit(ITypeSymbol type, Location? site, string via, string what) => new(Diagnostic.Create(
        JsonLiteDiagnostics.UnsupportedType, Source(site), Shown(Brief(type)), Shown(via),
        what + ". An expanding generic type (Node<T> holding Node<List<T>>) is a new closed type at every level, never ends and "
        + $"is the usual cause. Planning stops here and nothing is generated; use a shape that does not expand (names are cut to {ShownCharacters} characters)"));

    // A name for the rejected type that is not built from the whole type, which may be exponentially larger than the source
    // that names it: a generic type is named by its definition, an array by the element's definition and a rank per array
    // (no more ranks than are shown), anything else by its kind. A definition is formatted only when it and the types that
    // contain it are small (BriefWeight); a wide one is named by its own name, since its parameter lists are source text but
    // not a bound.
    private static string Brief(ITypeSymbol type)
    {
        var ranks = 0;
        while (type is IArrayTypeSymbol array && ranks < ShownCharacters)
        {
            type = array.ElementType;
            ranks++;
        }
#pragma warning disable RS0030 // the second formatting site: the definition of a rejected type, whose size is bounded here
        var name = type is INamedTypeSymbol named
            ? Small(named) ? named.OriginalDefinition.ToDisplayString(Format) : named.Name + " (a type with a long definition)"
            : type.TypeKind.ToString();
#pragma warning restore RS0030
        return name + string.Concat(Enumerable.Repeat("[]", ranks));
    }

    // Whether the definition of the type and of the types that contain it have at most BriefWeight type parameters and
    // levels between them, counted until the answer is known.
    private static bool Small(INamedTypeSymbol type)
    {
        var weight = 0;
        for (var current = type.OriginalDefinition; current is not null && weight <= BriefWeight; current = current.ContainingType)
            weight += current.Arity + 1;
        return weight <= BriefWeight;
    }

    private static string Shown(string text) => new(text.Take(ShownCharacters).ToArray());
}
