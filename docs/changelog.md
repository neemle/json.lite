[← Documentation](README.md)

# Changelog

## Unreleased

- Neemle.CSharpComposer 0.8.0 (was 0.7.1). The code generated for the test fixtures is byte for byte what 0.7.1 produced.
- Emitter contract version 5: an embedding generator must be built against Composer 0.8.0 and move to it together with
  json.lite (the contract pins the Composer version, see [emitter API](emitter-api.md)).

## 0.1.2

- A required marker on a member that nothing can assign is now JSONLITE009, instead of a generated reader that does not
  compile. A property with no setter or `init` accessor that is public and no binding constructor parameter, carrying
  `[JsonLiteRequired]` or `[JsonRequired]` (or the C# `required` modifier with a setter that is not public), made the reader
  test a "seen" flag that was never declared (CS0103, `s0` does not exist). The generator now reports the member as an error
  naming the type and the member, once per member, and still writes a reader that compiles, so no second error follows.
  A get-only property without a marker is unchanged (written, not read); a marked member that is also ignored is not a member
  and stays silent; a get-only member that a constructor parameter binds may be required, as before. A required marker on an override of a
  get-only virtual property (a covariant override included), which was ignored in 0.1.1 and before because only the virtual
  member was read, now applies to the member as the entry below says, and is therefore reported as JSONLITE009 when no
  constructor parameter binds the member.
- The name, `required`, string-enum and `[JsonConverter]` attributes of a property slot, and the attributes json.lite reports as
  unsupported, are read as the ignore attribute is (0.1.1): from the most derived declaration of the slot (the virtual member
  and its overrides) that carries one of the kind, each kind on its own, and not from the virtual member alone. This changes
  the wire of a type whose override carries a different attribute than the virtual member: `[JsonLiteName("b")]` on an override
  over a virtual member named `"a"` is now written as `"b"` (it was `"a"`), a `[JsonLiteRequired]`, `[JsonRequired]` or string-enum
  marker on any declaration of the chain (the virtual member, a middle override or the leaf) applies to the member, and an override's `[JsonConverter]` replaces the virtual member's (the string
  enum converter on an override over a custom converter is no longer reported, a custom one over a string enum converter is). An
  ignored override keeps its own JSON name and its place in the order. A JSON name now comes from the most derived declaration
  that carries a name, so an override renamed to the JSON name of another member of the type that is written is reported as JSONLITE006 (it
  was not, while the virtual member's name differed), and an override renamed away from the name another member has,
  where the virtual member's name collided, is no longer reported. A covariant override reads its attributes by the same rule (its
  name and required marker now apply); the type is still the virtual member's. A member that hides a base member (`new`) still starts a
  slot of its own and inherits nothing. See [supported shapes](supported-shapes.md).
- The optional constructor parameter of type `float` or `double` (or nullable) whose default is `NaN`, `PositiveInfinity` or
  `NegativeInfinity` no longer produces a reader that does not compile. The default was written as its round-trip text with a
  suffix, so `double.NaN` became `NaND` and the infinities `InfinityD` (CS0103, whether the parameter is bound to a serialized
  or to an ignored member). They are now written as `float.NaN`, `float.PositiveInfinity`, `float.NegativeInfinity` and the
  `double` equivalents; a finite default is unchanged, and `-0.0` keeps its sign (`-0D`, `-0F`). The shape grammar test
  gains a defaults axis (type, value, how the member is bound, accessor).
- Planning a type takes time linear in its number of properties. The slot resolution searched the whole list of declarations
  once per property, the constructor binding scanned the slots and the members once per parameter, the hiding check walked the
  chain of bases once per slot and the object initializer scanned its list once per required member, so the work of a class with
  thousands of properties grew with the square of their number. Each is now an index built once (the declarations of a root, the
  member that hides a name, the slots a parameter can bind to, the names already initialized), and the root of an override is
  found once per property symbol, so a property overridden at each of 8,000 levels of a chain reads the overridden property 8,000
  times and not 32,004,000. The algorithms are written over the data they read (`Algorithms.cs`) and the tests assert their cost
  as numbers of operations. The generated code, the order of the members and every diagnostic are unchanged.

## 0.1.1

- The planner no longer expands without end, or overflows the stack, on a generic type that holds itself with a growing
  argument (`Node<T>` holding `Node<List<T>>`, used as `Node<int>`). Every level is a new closed type, which the cycle guard
  (the same closed type met again) never saw twice: a generator run never finished, and `JsonLiteEmitter.Plan(...)`
  overflowed the stack and killed the host. A wide fan (`L0<T>` holding `L1<Pair<T, int>>` and `L1<Pair<T, long>>`, and so
  on) is the same defect with every path shallow and every type small: it planned 2^(n+2) - 3 closed types, 262,141 at 16
  levels in 17 seconds, and never ended past 18. The planner now has one choke point, `Planner.Admit`, which counts the
  parts of every type it is given (type arguments, element, pointed-at and containing types, function pointer signatures,
  by one walk without recursion) before anything formats, walks or caches it, and charges a planner-wide budget. It stops
  at 64 types deep (cycles are resolved before the depth is looked at), at 256 parts in one closed type, at 8,192 distinct
  closed types in one plan, and when the plan has measured 2,000,000 parts in all. Each is reported as JSONLITE001 (an
  expanding generic has no finite set of codecs, so it is not treated as its definition), and a plan that reached a limit
  generates nothing: it is an error plan, so no shape can name one that was abandoned, and what the root being planned had
  reported is dropped with it. The name in the message is the generic definition (an array: its element's), never a whole
  type, which can be exponentially larger than the source that names it. A root handed to `JsonLiteEmitter.Plan`, an
  inherited setter-only member type and a function pointer signature are measured like every other type. Finite generic
  graphs are unchanged (`Box<Box<int>>`, `Tree<T>` with a list of `Tree<T>`, a cycle of 64 types, a few thousand real
  types); a graph beyond a limit is now reported whether or not it would end. `JsonLiteRoots.Collect` returns the roots in
  declaration order (it sorted them by display name). The limits and the argument that planning ends are in
  [the planner budget](contributing/planner-budget.md); ISymbol formatting is banned in `src/Emit` outside
  `Admission.cs`.
- An ignore attribute (`[JsonLiteIgnore]`, `[JsonIgnore]`, or one named by `JsonLiteIgnoreAttributes`) on an override of a
  virtual property is honoured. The codec used to read only the attributes of the virtual member, so an override marked
  `Always` was still written and still assigned from input (a value leak when the attribute was meant to keep a value off
  the wire). A property is now one slot across its base chain and the ignore attribute of the most derived declaration
  that carries one decides: an `Always` on an override leaves the member out, a `Never` on an override keeps it, and a
  declaration that carries none defers to its base declaration. See [supported shapes](supported-shapes.md). The name,
  `required` and other attributes of a slot are still read from its root declaration.
- A property that a more derived type hides with a field, a method, a nested type or a non-public property of the same name
  that the generated code can reach is no longer written or read through that other member (it was bound by name); it is
  left out of the codec. A constructor parameter binds to the property of exactly its name before one that differs only in
  case, and several that differ only in case are reported as JSONLITE003.
- The generated reader holds every constructor argument in a local of the parameter's own type and passes the local by name.
  Before, an argument for a parameter bound to an ignored member was an untyped `default!` (or a bare `default`), so with
  overloaded constructors the call was ambiguous (CS0121) or, for `int? p = 5` beside `int p`, bound to another constructor
  than the chosen one without a word. The generated text of every object with a constructor changes (`new T(a0, a1)`
  with the locals declared above it); what is read and written does not. A constructor parameter passed by reference
  (`ref`, `in`, `out`) is now reported as JSONLITE003.
- The object initializer is computed from the type: every `required` property or field of the type and its base types is
  set, whether or not it is serialized (read, else `default`), so an ignored or unserialized required member no longer
  breaks the generated code (CS9035). With a `[SetsRequiredMembers]` constructor a settable required member is no longer
  set in the initializer (which overwrote what the constructor set) but assigned afterwards, when the input has it.
- An attribute argument that is an array no longer makes the generator throw (`TypedConstant is an array`). The planner
  read arguments in several places and Roslyn throws when an array is read as a value; every argument is now read
  through one function that reads only a primitive, an enum value or a type of the expected type, and a banned-API
  analyzer (Microsoft.CodeAnalysis.BannedApiAnalyzers, build-time only, not part of the package) fails the build on any
  other read of `TypedConstant.Value` or `.Values` in `src/Emit`. The ban covers statically bound accesses, not reflection.
- An ignore attribute named by `JsonLiteIgnoreAttributes` whose `Condition` is an array, a type or a value that does not
  resolve is reported as JSONLITE004 and the member is kept, instead of crashing the generator. So is a `Condition` that
  is written as `null`: it used to read as "no condition", which ignored the member without a word. An attribute
  without a `Condition` and with another constructor argument (for example `params int[]`) still ignores the member always.
- A name attribute (`NameAttributes`) or an enum member name attribute (`EnumMemberNameAttributes`) with a `params`
  array constructor no longer throws; it is not taken for a name. `EnumMemberNameAttributes` is set only through
  `JsonLiteEmitOptions` (an embedding generator), not by an MSBuild property, so only an embedder could meet this one. The
  fixed root attribute `[JsonLiteRoot]` and the configured root attributes (matched by name only) never threw.

## 0.1.0

- Pushing a `v*` tag publishes to NuGet after all CI gates pass. The tag supplies the package and assembly versions.

- The package icon is rendered at pack time from `src/PackageAssets/icon.svg` by an MSBuild target in a pinned
  Alpine image (packing needs Docker); `scripts/render-icon.sh` and the committed `icon.png` are gone. The rendered
  PNG is byte-identical to the one 0.1.0-pre.6 shipped.
- Neemle.CSharpComposer 0.7.1 (was 0.6.0). Composer formats every render since 0.7.0, so the generated codecs are laid
  out by its formatter: four-space indentation, and argument lists and `&&`/`||`/`??` chains broken at 120 columns. The
  generated code is token for token what 0.6.0 produced; only whitespace and line breaks differ.
- Emitter contract version 4: an embedding generator must be built against Composer 0.7.1 (the contract pins the
  Composer version, see [emitter API](emitter-api.md)).
- `JsonCodec<T>.Deserialize` leaves an input without a JSON token, or with more than one value, to `Utf8JsonReader`,
  which refuses it with its own `JsonException` message instead of json.lite's.

## 0.1.0-pre.6 (proposed as 0.1.0: ready for release)

This pre-release is the proposed first stable version. Cutting 0.1.0 from it changes the version and nothing else.

- One artifact per version: 0.1.0-pre.5 was packed twice, before and after the package icon, and the two packages differ.
  0.1.0-pre.6 is the package icon build under a version of its own; the library is unchanged from 0.1.0-pre.5.

## 0.1.0-pre.5

- `JsonLiteValue`: an immutable JSON value of any shape (`Null`, `Bool`, `Number`, `String`, `Array`, `Object`). A number
  keeps its text, an object its member order and repeated names, so a value is written back byte for byte as
  System.Text.Json writes the `JsonElement` read from the same input. Typed accessors (`TryGetString`, `TryGetBool`,
  `TryGetInt32`, `TryGetInt64`, `TryGetDouble`, `TryGetDecimal`, `TryGetNumberText`, the `Get…` forms, `this[int]`,
  `this[string]`, `TryGetProperty`), factories and implicit conversions, and equality as `JsonElement.DeepEquals` decides
  it. It can be a member, list item or dictionary value of any root, and its codec is built into the runtime. A string
  holding invalid UTF-8 or a lone surrogate escape is refused, where `JsonElement` accepts it.
- json.lite's own attributes, so a model needs no System.Text.Json attribute: `JsonLiteName` (members and enum members),
  `JsonLiteIgnore` with `JsonLiteIgnoreCondition` (`Never`, `Always`, `WhenWritingNull`, `WhenWritingDefault`, as a named
  or a constructor argument), `JsonLiteStringEnum`, `JsonLiteRequired`, `JsonLiteConstructor` and
  `JsonLiteDisallowUnmapped`. The System.Text.Json attributes are still honoured; on one member json.lite's wins.
- `JsonLiteRootAttributes` is documented and tested for attributes from an assembly json.lite does not reference, on
  properties, fields and constructor parameters: the attribute is matched by its full name.
- A string or property name that is not valid UTF-8, or holds a lone surrogate escape, is refused with a
  `JsonLiteException` wherever System.Text.Json refuses it. It was an `InvalidOperationException` from the reader. A name
  holding invalid UTF-8 bytes that matches no member is skipped, as System.Text.Json skips it.
- Emitter contract version 3: the default `NameAttributes`, `IgnoreAttributes`, `StringEnumAttributes` and
  `EnumMemberNameAttributes` start with json.lite's attributes, and their order is their precedence; `JsonLiteValue` is
  planned as a primitive.
- Package: release notes point at this file, the repository URL is published, and `PackCheck` checks the metadata and
  restores its consumer into a package folder of its own.
- Package icon and logo: `src/PackageAssets/` holds `icon.svg`, `mark.svg`, `logo.svg` and `logo-dark.svg`; `icon.png`
  (128x128, rendered by `scripts/render-icon.sh`) ships as the package icon, and `PackCheck` checks that it does.

## 0.1.0-pre.4

- `DateOnly`, `TimeOnly` and `TimeSpan` are written and read as the strings System.Text.Json writes and reads: `yyyy-MM-dd`;
  `HH:mm:ss` with seven fraction digits when there is a fraction; and the constant `[-][d.]hh:mm:ss[.fffffff]` format. A
  malformed value is refused with a `JsonLiteException`. In 0.1.0-pre.3 each was planned as an object of its get-only
  properties: written as that object and read as `default`, whatever the input held.
- A framework type (namespace `System`) that is not a supported shape, such as `Half`, `Int128`, `Version` or
  `KeyValuePair<,>`, is JSONLITE001 instead of being expanded into its public properties, so no other framework value is
  written in a form System.Text.Json does not write or read back as `default`.
- `byte[]` is JSONLITE001: System.Text.Json writes it as a base64 string, and 0.1.0-pre.3 wrote it as an array of numbers.

## 0.1.0-pre.3

- `[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]` is honoured: the member is left out when it equals
  `default(T)` (by `EqualityComparer<T>.Default`, as System.Text.Json compares it) and written otherwise; it is still read.
  On a struct with an adapter that keeps absent as `default`, this is a member written in three states: left out, `null`,
  or a value. It was JSONLITE004 in 0.1.0-pre.2.
- `[JsonLiteRoot]` may be placed on a class, struct or enum: without an argument it names that type, with one it names the
  type given. It was assembly-only in 0.1.0-pre.2.
- Emitter contract version 2: `JsonLiteRoots.Collect` also returns the types named by `[JsonLiteRoot]` on a type, and the
  `IgnoreAttributes` option honours `WhenWritingDefault`.

## 0.1.0-pre.2

- `[JsonRequired]` is honoured: a missing member that carries it is refused, as System.Text.Json refuses it.
- `[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]` on a type refuses a member the type does not map.
- Both were JSONLITE004 in 0.1.0-pre.1.
- A constructor parameter bound to a `[JsonIgnore]` member no longer stops the type from being planned: on read the parameter
  receives its default value, as System.Text.Json passes it. It was JSONLITE003 in 0.1.0-pre.1.
- A member whose JSON name an earlier `[JsonIgnore]` member also has is written in that member's place, as
  System.Text.Json orders it.

## 0.1.0-pre.1

- First pre-release: `JsonCodec<T>` filled by a generated module initializer; records and classes with constructor
  binding, `required` and `init`; nullable values; lists, arrays and string-keyed dictionaries; GUIDs, dates, numbers,
  booleans, strings and enums as numbers or names; `JsonElement` pass-through; adapters for types another generator owns.
- The emitter (`Neemle.JsonLite.Emit`, contract version 1) can be embedded by another source generator.
- Diagnostics JSONLITE001 to JSONLITE008 instead of expanding or guessing at unsupported shapes.
