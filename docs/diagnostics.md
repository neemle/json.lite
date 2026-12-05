[← Documentation](README.md)

# Diagnostics

Every diagnostic is an error: the generator never expands a shape it cannot write faithfully.

| Id | Meaning | Fix |
|----|---------|-----|
| JSONLITE001 | A member's type has no supported JSON shape: an interface, abstract type, delegate, `object`, tuple, multi-dimensional array, set, a dictionary whose key is not `string`, `byte[]` (base64 in System.Text.Json), or a framework type (namespace `System`) that is not in the supported shapes, which is never expanded into its properties. The walk follows data members only, so a service graph behind an interface is reported here and not expanded. Also reported here: a type graph nested more than 64 types deep, or with a type of more than 256 parts (type arguments, element types and containing types counted), which is how an expanding generic type ends, such as `Node<T>` holding `Node<List<T>>`: every level is a new closed type, and a codec is written for each closed type, so no finite set of codecs covers it. The message says so, and the names in it are cut to 96 characters. Planning stops at this error (the build fails on it): a root planned before it keeps its codec in the plan, a root after it is not planned, so fix this one to see the rest. | Use a concrete data type, `JsonLiteValue` for JSON of any shape, or an adapter; for the limit, a shape that does not grow (`Node<T>` holding a list of `Node<T>`). |
| JSONLITE002 | A reached type is not accessible from the assembly that generates the codecs (for example a private nested type). | Make it public or internal to that assembly. |
| JSONLITE003 | No constructor can be used: several public constructors and none without parameters, more than one `[JsonLiteConstructor]` or `[JsonConstructor]`, or a constructor parameter that matches no property (or has a different type). | Mark one constructor with `[JsonLiteConstructor]` or align the parameter with its property. |
| JSONLITE004 | An attribute json.lite does not implement: `[JsonExtensionData]`, `[JsonPolymorphic]`, `[JsonDerivedType]`, `[JsonNumberHandling]`, `[JsonPropertyOrder]`, `[JsonInclude]`, `[JsonObjectCreationHandling]`, a custom `[JsonConverter]`, or an ignore condition other than `Always`, `Never`, `WhenWritingNull` and `WhenWritingDefault`, including a `Condition` that is not an enum value at all (an array, a type, a value that does not resolve) on an attribute named by `JsonLiteIgnoreAttributes`. The member is kept in the codec, as a schema built from the same attributes keeps it (on an override, planning goes on to the virtual member it overrides, with that member's own attributes), and the error stops the build. | Remove it or model the shape differently. |
| JSONLITE005 | A `[Flags]` enum is configured to be written as a string. | Use the number style for that enum. |
| JSONLITE006 | Two members of one type have the same JSON name. | Rename one. |
| JSONLITE007 | A root is an open generic type such as `typeof(Box<>)`. | Name a closed type, `typeof(Box<int>)`. |
| JSONLITE008 | A build property has a value json.lite does not recognise. | Use one of the values the message lists. |
