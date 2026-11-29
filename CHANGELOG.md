# Changelog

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
