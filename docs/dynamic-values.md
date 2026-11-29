[← Documentation](README.md)

# Dynamic values

`JsonLiteValue` holds JSON of any shape: user-defined fields, filter terms, settings blobs, anything whose shape is
decided by data rather than by a C# type. It is immutable, needs no `System.Text.Json` type in your code, and is written
back byte for byte.

```csharp
public sealed record Ticket(string Title)
{
    public Dictionary<string, JsonLiteValue>? Fields { get; init; }   // any JSON per key
    public JsonLiteValue? Filter { get; init; }                        // absent, null, or a value
}

var ticket = JsonCodec<Ticket>.Deserialize("""{"title":"t","fields":{"estimate":2.50,"labels":["ui"]}}""");
decimal estimate = ticket.Fields!["estimate"].GetDecimal();           // 2.5
string text = ticket.Fields["estimate"].GetNumberText();              // "2.50", as sent
string json = JsonCodec<Ticket>.Serialize(ticket);                    // ..."estimate":2.50...
```

## Kinds and accessors

| Kind (`JsonLiteKind`) | Built with | Read with |
|------|-----------|-----------|
| `Null` | `JsonLiteValue.Null`, `String(null)`, a `null` item | `IsNull` |
| `Bool` | `Bool(b)`, `True`, `False`, `(JsonLiteValue)true` | `TryGetBool`, `GetBool` |
| `Number` | `Number(int / long / ulong / decimal / double)`, `NumberFromText("1.50")`, an implicit conversion | `TryGetInt32`, `TryGetInt64`, `TryGetDouble`, `TryGetDecimal`, `TryGetNumberText` and the `Get…` forms |
| `String` | `String(s)`, `(JsonLiteValue)"text"` | `TryGetString`, `GetString` |
| `Array` | `Array(params JsonLiteValue?[])`, `Array(IEnumerable<JsonLiteValue?>)` | `this[int]`, `Count`, `Items`, `TryGetArray` |
| `Object` | `Object(("name", value), …)`, `Object(IEnumerable<KeyValuePair<string, JsonLiteValue?>>)` | `this[string]`, `TryGetProperty`, `Count`, `Properties`, `TryGetObject` |

- A `Try…` accessor returns false for another kind; a `Get…` accessor throws `InvalidOperationException` for another
  kind and `FormatException` for a number the target type cannot hold (`GetInt32` of `1.5` or `3000000000`), as
  `JsonElement` does. The number accessors read the text exactly as `Utf8JsonReader` reads it.
- `value["name"]` returns `null` when the object has no member of that name. An object keeps its members in order and
  keeps a repeated name; a lookup finds the last member with that name, as `JsonElement.GetProperty` does.
- A C# `null` passed where a value is expected becomes `JsonLiteValue.Null`.
- `NumberFromText` takes exactly one JSON number token (`1.50`, `-0`, `1e2`) and nothing around it; anything else is a
  `FormatException`. `Number(double)` refuses NaN and the infinities. `String` and object member names refuse a lone
  surrogate (`ArgumentException`), so every value can be written.

## Reading and writing

```csharp
JsonLiteValue a = JsonLiteValue.Parse("""{"a":[1,2.50]}""");       // or Parse(utf8Bytes)
JsonLiteValue b = JsonCodec<JsonLiteValue>.Deserialize(json);       // the same; the codec is built into the runtime
string text = a.ToJsonString();                                     // also ToString()
a.WriteTo(utf8JsonWriter);                                          // one value, honours the writer's options
JsonLiteValue next = JsonLiteValue.Read(ref utf8JsonReader);        // left on the value's last token
```

- **Written** as `System.Text.Json` writes the `JsonElement` read from the same input: numbers as their original text,
  strings and names re-escaped by the writer's encoder, members in their original order (repeats included), compact or
  indented as the writer says.
- **Read strictly.** Malformed JSON, trailing content, nesting beyond the reader's depth limit (64 by default) are refused
  with a `JsonException`, as for a `JsonElement`. A string or name holding invalid UTF-8 or a lone surrogate escape is
  refused with a `JsonLiteException`: `JsonElement` accepts both and then writes U+FFFD in place of invalid bytes or
  fails when it is written.
- As a **member, list item or dictionary value** of any root, a JSON `null` is read as `JsonLiteValue.Null`, and an absent
  member stays C# `null`, so `JsonLiteValue?` tells absent, `null` and a value apart. `[JsonLiteIgnore(WhenWritingNull)]`
  leaves out only the C# `null`; `JsonLiteValue.Null` is written as `null`.

## Equality

`Equals`, `==` and `GetHashCode` follow `JsonElement.DeepEquals`: numbers compare by value (`1`, `1.0`, `10e-1` and
`0.1e1` are equal; so are `0` and `-0`), strings ordinally, arrays item by item in order, and objects by their members
whatever their order (members that share a name compare in the order they appear, so `{"a":1,"a":2}` is not
`{"a":2,"a":1}`). Equal values have equal hash codes. Equality
says nothing about the bytes: `1.0` and `1` are equal and are still written as they were read.
