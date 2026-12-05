[← Documentation](README.md)

# Changelog

## Unreleased

- A generic type that holds itself with a growing argument (`Node<T>` holding `Node<List<T>>`, used as `Node<int>`) no
  longer makes the planner expand without end (a generator run that never finished, and a fatal stack overflow in
  `JsonLiteEmitter.Plan(...).RegisteredTypes` that killed the host). Every level is a new closed type, which the cycle guard
  (the same closed type met again) never saw twice. The walk now stops at 64 types deep or at a type of more than 256 parts,
  reports JSONLITE001 (an expanding generic type has no finite set of codecs, so it is not treated as its definition),
  and plans nothing more: a root planned before it keeps its codec in the plan, the root it stopped in and every later
  root or member is not planned. The same part limit cuts a setter-only member whose inherited type is that large, a
  function pointer whose signature is, and a root handed to `JsonLiteEmitter.Plan` that is. The diagnostic names the type
  by its generic definition, never by formatting the whole type, which can be exponentially larger than the source that
  names it (a chain of generic base types). Finite generic graphs are unchanged (`Box<Box<int>>`, `Tree<T>` with a list of
  `Tree<T>`), as is any graph that is nested less than 64 types deep and has no type of more than 256 parts, and a graph
  that comes back to a type it is already building (a cycle) however many types it holds. A graph nested more deeply than
  that, or with a type that large, is now reported as well, whether or not it would end.
- A configured ignore attribute (`JsonLiteIgnoreAttributes`) whose `Condition` is an array no longer makes the generator
  throw (`TypedConstant is an array`). A `Condition` that is an array, a type or a value that does not resolve is reported
  as JSONLITE004, on a property and on an override alike, and the member is kept (on an override, planning goes on to the
  virtual member it overrides, with that member's own attributes). A null of such a kind used to count as
  "no condition", an unconditional ignore, and now is reported too. An attribute that only has a constructor argument
  other than the condition enum (for example `params int[]`) is still an unconditional ignore.
  An array constructor argument on an attribute that is also configured as a name attribute no longer throws either; it
  is not taken for a name.
- An always-ignore attribute (`[JsonLiteIgnore]`, `[JsonIgnore]`, or one named by `JsonLiteIgnoreAttributes`) on an
  override of a virtual property is honoured. The codec used to read only the attributes of the virtual member, so the
  override's value was still written and the member was still read, although the attribute marked it as left out. An
  ignore attribute on an override that carries an unsupported condition is now reported as JSONLITE004, as on any other
  property.
- A `required` property that is ignored no longer breaks the generated codec (CS9035: the member was left out of the
  object initializer). It is set to `default` there, unless the chosen constructor carries `[SetsRequiredMembers]`.
- A constructor parameter bound to an ignored property gets a typed `default`, so a type with overloaded constructors no
  longer fails to compile with an ambiguous call (CS0121), whether the parameter has no default, `= null` or `= default`.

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
