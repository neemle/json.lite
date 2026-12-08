[← Contributing](README.md)

# Planner budget

The planner walks a type graph and writes one codec per **closed type** it reaches. A graph can be endless, or finite and
astronomically large, without any type in it being large or any path being deep: `Node<T>` holding `Node<List<T>>` is a new
closed type at every level, and a fan of two members per level (`L0<T>` holding `L1<Pair<T, int>>` and `L1<Pair<T, long>>`)
holds 2^(n+2) - 3 of them. The cycle guard (the same closed type met again) sees neither. So every type the planner touches
passes **one choke point**, and the planner owns a budget.

## The choke point

`Planner.Admit(ITypeSymbol, site, via)` returns a `Sized` (the type and its display string). `Sized` can be created only by
`Admit` (`Sized.Create` is a banned API, with one suppression at that call), and `ISymbol.ToDisplayString`,
`ToDisplayParts` and `ToMinimalDisplay…` are banned in `src/Emit` (`BannedSymbols.txt`, RS0030, an error), with two
suppressions, both in `Admission.cs`: `Admit` formatting an admitted type, and `Brief` naming a rejected one. `Visit`,
`Build`, `ObjectShape`, the slot code and the constructor binding take `Sized`, never a raw `ITypeSymbol`; each place that
holds a raw symbol (a property type, a type argument, a parameter type, a root) calls `Admit` first.

`Admit` counts the parts of the type with one iterative walk (a stack, no recursion) over type arguments, array element
types, pointed-at types, function pointer return and parameter types and containing types, and stops counting just past the
limit; the children of a part are queued only while they can still matter, so a type of thousands of type arguments costs the same few hundred steps. It charges the parts to the fuel, and only a type within the limits is formatted. A rejected type is named by its generic definition when the definition and the types that contain it have at most 16 type parameters and levels between them (an array by that of its element and at most 64 ranks), and by its own name otherwise.

This is a guardrail enforced by the analyzer, not a proof: `default(Sized)`, reflection and `object.ToString()` on a symbol
are not seen by it.

## The limits

| Limit | Value | Why |
|---|---|---|
| Depth | 64 types in one path | System.Text.Json's reader stops at the same depth; no model nests 64 types in one path. Checked after the already-building and already-planned lookups, so a cycle of any length is fine |
| Parts of one closed type | 256 | `Dictionary<string, List<Foo<Bar>>>` has 7; a type of 256 is far beyond a written one |
| Distinct closed types in one plan | 8,192 | One codec per closed type goes into one generated class. 8,191 real classes plan in about a second; the wide fan reaches the cap after 13 levels, where no other limit fires |
| Fuel | 2,000,000 parts | Every `Admit` is charged its type's parts, so a repeated visit of a cached type is charged too. 8,192 types of 256 parts would be 2,097,152, so the fuel bounds what the type cap does not |

Reaching a limit throws one private exception from `Admit` (or from `Visit`, for the depth and the number of types), caught
once in `Plan`. The result is an **error plan**: JSONLITE001, no type, nothing registered, and the diagnostics the root
being planned had reported before the limit are dropped with it (the diagnostics of roots completed before it stay). A
completed shape may name one that was abandoned, so none is kept. Which root reports follows the order of the roots.
Cancellation is not a limit: `OperationCanceledException` propagates.

## Why planning ends

- Every step of the walk is a `Visit`, and every `Visit` of a type is preceded by an `Admit` of it, which charges at least
  one unit of fuel. So the number of steps is at most the fuel, 2,000,000.
- A `Visit` either returns from the cache (the type is being built or was planned) or builds a **new** shape, and the
  number of new closed types is at most 8,192 (an enum is built as a number and as a string, two shapes of one closed type, so
  the shapes are at most twice that).
- The recursion is at most 64 `Visit`s deep (the depth check comes after the cache lookups and before the descent), so the
  stack is bounded; a loop inside one type runs over that type's declared members, which are source text.
- Formatting happens only after counting, so the cost of naming a type is at most 256 parts; a rejected type is named by
  its generic definition when that is small (16 type parameters and levels), by its own name when it is not, and an array
  by its element and at most 64 ranks, never by formatting it whole.

The one thing these do not bound is work that a type does without visiting a type: a member loop is as long as the member list
of the type, and the chain of bases of a type is walked twice (once to collect the declared properties, once to find for each
name the most derived member that hides it), so that work is the number of members on the chain (source text). Each loop
over the properties of a type reads an index built once: the declarations of a root, the member that hides a name, the
constructor parameters that a slot can bind to and the names the object initializer already sets. So a class of 20,000
properties is planned in time linear in them (`A_class_of_thousands_of_properties_is_planned_in_time_linear_in_their_number`
holds the output and a time bound), where it took seconds and, with a constructor of that many parameters, 9 GB of
allocation. The root of each override (`RootOf`) is found once per property symbol, memoised for the type being resolved
(the cache lives in one call of `ResolveSlots`, no static state), so a property overridden at each level of an N-deep chain is
planned in time linear in N (`A_property_overridden_at_each_level_of_a_deep_chain_is_planned_in_time_linear_in_the_depth`
next to the test above). Measured at 8,000 levels: 32,004,000 reads of `OverriddenProperty` before and 8,000 after, planning
1.2 to 1.8 s before and about 0.1 s after with the symbols already bound; Roslyn's own binding of the levels is linear and
the larger part (1.3 to 1.8 s cold), which is why the test binds first and times only the plan. The constructed base types
on the chain are not admitted: their declared members are read, but the planner walks and formats no type argument of a base
(a member type is admitted before anything reads it). A base chain whose type arguments double at each level
(`D0<T> : D1<Pair<T, T>>`) was measured at 400 levels: about 80 ms and 2 MB, and 800 levels about 270 ms and 8 MB, so the
cost follows the length of the chain and not the size of the constructed types (`A_chain_of_generic_bases_that_doubles_its_type_argument_costs_work_by_its_length`).

## Testing a limit

A planner that does not stop must fail a test, not hang or kill the test host. The tests that can hit a limit run on a thread
with a 512 MB stack, with a cancellation token and a join (`Bounded` in `GeneratorExpandingGenericTests.cs`). A real stack
overflow cannot be caught in the process, so no test depends on catching one. Each limit has a test at the limit and one past
it (`GeneratorFuelBudgetTests.cs`), and families that would use unbounded memory without the limit (a type whose size doubles
at every level) are tested as finite chains.
