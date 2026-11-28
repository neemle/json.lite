# Changelog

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
