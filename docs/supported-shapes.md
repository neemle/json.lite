[← Documentation](README.md)

# Supported shapes

| Shape | Written as | Notes |
|-------|-----------|-------|
| `string`, `char` | string | `char` reads a string of exactly one character. |
| `bool` | `true` / `false` | |
| `byte` .. `ulong`, `float`, `double`, `decimal` | number | Read from a string only with `NumbersFromStrings`. |
| `Guid`, `DateTime`, `DateTimeOffset` | string | The formats `Utf8JsonWriter` writes and `Utf8JsonReader` accepts. |
| `DateOnly` | string | `yyyy-MM-dd`, as System.Text.Json writes it. Read only in that form; a date that does not exist is refused. |
| `TimeOnly` | string | `HH:mm:ss`, with seven fraction digits when the value has a fraction, as System.Text.Json writes it. Read in the forms System.Text.Json reads (`H:m` to `HH:mm:ss.fffffff`); no days, no sign. |
| `TimeSpan` | string | The constant (`c`) format, `[-][d.]hh:mm:ss[.fffffff]`, as System.Text.Json writes and reads it. |
| `Nullable<T>` | `T` or `null` | |
| enums | number, or name | Names with `JsonLiteEnumStyle=String`, a marker attribute, or `[JsonConverter(typeof(JsonStringEnumConverter<T>))]` on the enum or the member. Reading a name ignores case; a number is accepted in both styles. An undefined value is written as a number. `[Flags]` enums only as numbers. |
| `JsonElement` | the element | Passed through as it is. |
| `JsonLiteValue` | the value | JSON of any shape, written back byte for byte; `null` is read as `JsonLiteValue.Null`. See [dynamic values](dynamic-values.md). |
| `T[]`, `List<T>`, `IList<T>`, `ICollection<T>`, `IEnumerable<T>`, `IReadOnlyList<T>`, `IReadOnlyCollection<T>` | array | Interfaces are read as `List<T>`. |
| `Dictionary<string,T>`, `IDictionary<string,T>`, `IReadOnlyDictionary<string,T>` | object | Keys are not renamed. |
| classes, structs, records | object | Public instance properties with a public getter. |
| a type with an adapter | whatever the adapter writes | See [emitter API](emitter-api.md). |

## Objects

- **Constructor.** `[JsonLiteConstructor]` or `[JsonConstructor]` if present; otherwise a public parameterless constructor; otherwise the only
  public constructor (a record's copy constructor does not count). Each parameter binds to the property of the same name,
  ignoring case; a parameter's default value is used when its member is absent.
  A parameter bound to a `[JsonIgnore]` member receives its default value on read, as System.Text.Json passes it.
- **Order.** Members are written in declaration order. A member whose JSON name an earlier `[JsonIgnore]` member also
  has is written in that member's place, as System.Text.Json writes it.
- **`init` and `required`.** Set in the object initializer. A missing `required` member is refused.
- **`[JsonLiteRequired]` or `[JsonRequired]`.** A missing member that carries it is refused, as for `required`; the member is assigned the way its
  accessor allows (constructor, `init` or setter).
- **`[JsonLiteDisallowUnmapped]` or `[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]`** on a type
  refuses a member the type does not map (a get-only property counts as mapped and is skipped). Without it an unknown member is skipped.
- **Settable properties.** Assigned only when present in the input, so initializer defaults survive.
- **Get-only properties** are written and not read.
- **Renaming and ignoring.** `[JsonLiteName]` or `[JsonPropertyName]`; `[JsonLiteIgnore]` or `[JsonIgnore]` (always), and
  with the condition `WhenWritingNull`, or `WhenWritingDefault` (left out when the value equals `default(T)`, compared with
  `EqualityComparer<T>.Default`; still read), or `Never`. Other attribute names can be added by build property.
  An always-ignore attribute on an override of a virtual property leaves that member out of the type's object, written
  and read, whatever the overridden member carries. A codec is planned for one type: a value handed to the codec of its
  base type is written as that base type's object, with the base member's attributes.
  A `required` member that is ignored is set to `default` in the object initializer (C# requires it to be set), and not
  at all when the chosen constructor carries `[SetsRequiredMembers]`.
  An attribute named by `JsonLiteIgnoreAttributes` is read for a `Condition` that is one of the four values above; a
  `Condition` of any other kind (an array, a type, an unresolved value) is reported as JSONLITE004 and the member is
  kept (on an override, planning goes on to the virtual member it overrides). Without a `Condition`, any other constructor argument is not read and the attribute ignores the member always.
- **Generic and nested generic types** such as `Outer<T>.Inner` and `Dictionary<string, Foo<Bar>>` are supported in
  their closed forms, and a generic type may hold itself (`Tree<T>` with a list of `Tree<T>`) or another closed form of
  itself (`Box<Box<int>>`). A generic type that holds itself with a growing argument, `Node<T>` holding
  `Node<List<T>>`, is not supported: it is a new closed type at every level, and a codec is written per closed type.
  It is reported as JSONLITE001 when the walk is nested more than 64 types deep or reaches a type of more than 256
  parts, and planning stops there.

## Not supported (reported, never guessed)

Interfaces, abstract types, `object`, delegates, tuples, multi-dimensional arrays, sets, dictionaries with non-string
keys, `byte[]`, framework types (namespace `System`) not listed above, which are never expanded into their properties, polymorphism, extension data, number-handling and property-order attributes, custom converters, expanding generic types (`Node<T>` holding `Node<List<T>>`) and graphs nested more than 64 types deep. Each is a
JSONLITE diagnostic at build time; see [diagnostics](diagnostics.md).

## Attributes

json.lite has its own attributes, so a model needs no `System.Text.Json` attribute. It still honours the
`System.Text.Json` ones, and where a member carries both, the json.lite attribute wins.

| json.lite | `System.Text.Json` equivalent | On |
|-----------|-------------------------------|----|
| `[JsonLiteName("n")]` | `[JsonPropertyName("n")]`, and `[JsonStringEnumMemberName("n")]` on an enum member | property, enum member |
| `[JsonLiteIgnore]`, `[JsonLiteIgnore(JsonLiteIgnoreCondition.WhenWritingNull)]`, `[JsonLiteIgnore(Condition = …)]` | `[JsonIgnore]`, `[JsonIgnore(Condition = …)]` with `Never`, `Always`, `WhenWritingNull`, `WhenWritingDefault` | property |
| `[JsonLiteStringEnum]` | `[JsonConverter(typeof(JsonStringEnumConverter<T>))]` | enum, property |
| `[JsonLiteRequired]` | `[JsonRequired]` | property |
| `[JsonLiteConstructor]` | `[JsonConstructor]` | constructor |
| `[JsonLiteDisallowUnmapped]` | `[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]` | class, struct |

Attributes named by the `JsonLiteNameAttributes` and `JsonLiteIgnoreAttributes` build properties come after both: on one
member the name or ignore condition used is json.lite's, else `System.Text.Json`'s, else the first configured one in the
order listed. A `JsonLiteStringEnumAttributes` marker adds to `[JsonLiteStringEnum]`; any of them selects the string
style.
