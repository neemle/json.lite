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
  A `float` or `double` default may be `NaN`, an infinity or `-0.0`; it reaches the constructor as the same value (the sign of zero included; a NaN stays a NaN).
  A parameter bound to a `[JsonIgnore]` member receives its default value on read, as System.Text.Json passes it.
  The generated reader holds every argument in a local of the parameter's own type and passes the local by name, so the call
  binds to the chosen constructor and to no other overload. A parameter passed by reference (`ref`, `in`, `out`) is refused (JSONLITE003).
- **Order.** Members are written in declaration order. A member whose JSON name an earlier `[JsonIgnore]` member also
  has is written in that member's place, as System.Text.Json writes it.
- **`init` and `required`.** Set in the object initializer. A missing `required` member is refused. Every `required` property
  or field of the type and its base types is set there, whether or not it is serialized: from what is read for it, else to
  `default`; except when the chosen constructor carries `[SetsRequiredMembers]`, which leaves them to the constructor (a settable
  one is then assigned afterwards, and only when the input has it).
- **`[JsonLiteRequired]` or `[JsonRequired]`.** A missing member that carries it is refused, as for `required`; the member is assigned the way its
  accessor allows (constructor, `init` or setter). A member nothing can assign (a get-only property, or one whose setter is not
  public, that no constructor parameter binds) cannot be required: it is refused with JSONLITE009, and so is the C# `required`
  modifier on such a member (in an `internal` type, `public required int X { get; internal set; }`; C# itself refuses it in a public type, CS9032).
- **`[JsonLiteDisallowUnmapped]` or `[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]`** on a type
  refuses a member the type does not map (a get-only property counts as mapped and is skipped). Without it an unknown member is skipped.
- **Settable properties.** Assigned only when present in the input, so initializer defaults survive.
- **Get-only properties** are written and not read; a required marker on one is JSONLITE009 unless a constructor parameter binds it
  (an override that declares only the getter of a settable virtual property is assigned through the virtual member's setter, so it is not get-only here).
- **Renaming and ignoring.** `[JsonLiteName]` or `[JsonPropertyName]`; `[JsonLiteIgnore]` or `[JsonIgnore]` (always), and
  with the condition `WhenWritingNull`, or `WhenWritingDefault` (left out when the value equals `default(T)`, compared with
  `EqualityComparer<T>.Default`; still read), or `Never`. Other attribute names can be added by build property.
  **Which declaration's ignore attribute counts.** A property of an object is one slot however many types of its base chain
  declare it. The ignore attribute of the slot is that of the most derived declaration that carries one, so a
  `[JsonIgnore]` (or a configured attribute such as `[WireIgnore]`) on an override leaves the member out, written and read, whatever
  the virtual member it overrides carries, and an explicit `Never` on an override keeps a member its base declaration ignores.
  A declaration that carries none (no ignore attribute, or one whose `Condition` cannot be read, which is JSONLITE004) defers to the next
  base declaration. A member that hides a base member (`new`) starts a slot of its own: what it hides carries nothing for it.
  The generated code reaches a member by its name on a value of the type, so a property that a more derived type hides with a
  member of the same name the generated code can reach (a field, a method, a nested type, a non-public property such as `internal`) is
  out of reach: it is neither written nor read, it reserves no JSON name, and no constructor parameter binds to it. A hiding member
  that is private or protected hides nothing.
  **The same rule holds for every other kind of attribute, each kind on its own.** The name attributes (`[JsonLiteName]`,
  `[JsonPropertyName]`, or a configured one; one whose first argument is not a string carries no name), the required markers
  (`[JsonLiteRequired]`, `[JsonRequired]`), the string-enum markers, `[JsonConverter]` and each attribute json.lite does not support
  are those of the most derived declaration of the slot that carries one of that kind; a declaration that carries none defers to
  the next base declaration. So an override with `[JsonLiteName("b")]` over a virtual member named `"a"` is written as `"b"`, and a
  `[JsonLiteRequired]` or `[JsonLiteStringEnum]` on any declaration of the chain applies to the member (a marker only ever says yes,
  so the first one met decides). `[JsonConverter]` is decided by its value: the string enum converter marks a string enum, any other
  converter is JSONLITE004, and the most derived `[JsonConverter]` of the chain is the one that counts (all of this while
  `HonorJsonConverterAttribute` is on, its default; off, a `[JsonConverter]` is read as nothing). Declaration comes before
  attribute: an override's `[JsonPropertyName]` beats a virtual member's `[JsonLiteName]`; the order of the option list breaks a tie
  only between attributes of the one declaration that wins. The kinds are independent of each other, and a member that hides the chain
  (`new`) takes nothing from it. The C# `required` modifier is the compiler's and is unchanged. A JSONLITE004 for an attribute written
  on an override is located at the declaration the slot is rooted at (the virtual member), not at the attribute.
  The JSON name of a slot is the one that rule gives, so a name on an override can make it collide with another written member (JSONLITE006), and
  an override renamed away from a name another member has no longer collides. A covariant override (`override Dog Pet` over `virtual Animal Pet`)
  reads its attributes by the same rule, while the codec still uses the virtual member's type for the member. This is json.lite's rule;
  it is not a statement about how System.Text.Json reads the attributes of an inherited member.
  A codec is planned for one type: a value handed to the codec of its base type is written as that base type's object.
  An attribute named by `JsonLiteIgnoreAttributes` is read for a `Condition` that is one of the four values above (named,
  or as its only constructor argument). A `Condition` of any other kind (an array, a type, an unresolved value, `null`) is reported
  as JSONLITE004 and the member is kept. An attribute with no `Condition` and any other constructor argument (for
  example `params int[]`) ignores the member always. A name attribute is read for a string as its first constructor
  argument and any other argument is not a name.
- **Generic and nested generic types** such as `Outer<T>.Inner` and `Dictionary<string, Foo<Bar>>` are supported in
  their closed forms, and a generic type may hold itself (`Tree<T>` with a list of `Tree<T>`), another closed form of
  itself (`Box<Box<int>>`) or a type that comes back to a type being built, however many types the cycle holds. A generic
  type that holds itself with a growing argument, `Node<T>` holding `Node<List<T>>`, is not supported: it is a new
  closed type at every level, and a codec is written per closed type. The planner has four limits, each reported as
  JSONLITE001, and a plan that reaches one generates nothing: 64 types deep, 256 parts in one closed type, 8,192
  distinct closed types in one plan, and 2,000,000 parts measured in all (see [the planner
  budget](contributing/planner-budget.md)).

## Not supported (reported, never guessed)

Interfaces, abstract types, `object`, delegates, tuples, multi-dimensional arrays, sets, dictionaries with non-string
keys, `byte[]`, framework types (namespace `System`) not listed above, which are never expanded into their properties, polymorphism, extension data, number-handling and property-order attributes, custom converters, expanding generic types (`Node<T>` holding `Node<List<T>>`) and plans beyond the limits above. Each is a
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
