# Changelog

## 0.1.0-pre.1

- First pre-release: `JsonCodec<T>` filled by a generated module initializer; records and classes with constructor
  binding, `required` and `init`; nullable values; lists, arrays and string-keyed dictionaries; GUIDs, dates, numbers,
  booleans, strings and enums as numbers or names; `JsonElement` pass-through; adapters for types another generator owns.
- The emitter (`Neemle.JsonLite.Emit`, contract version 1) can be embedded by another source generator.
- Diagnostics JSONLITE001 to JSONLITE008 instead of expanding or guessing at unsupported shapes.
