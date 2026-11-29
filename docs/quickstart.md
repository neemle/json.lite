[← Documentation](README.md)

# Quickstart

1. Reference the package.

   ```bash
   dotnet add package Neemle.JsonLite --prerelease
   ```

2. Name the types you serialize at the top level. Everything reachable from them through public properties gets a
   codec too.

   ```csharp
   [assembly: Neemle.JsonLite.JsonLiteRoot(typeof(Order))]
   [assembly: Neemle.JsonLite.JsonLiteRoot(typeof(List<Order>))]
   ```

   Or put the attribute on the type itself; with an argument it names that type instead:

   ```csharp
   [Neemle.JsonLite.JsonLiteRoot]
   public sealed record Order(Guid Id, IReadOnlyList<Line> Lines);

   [Neemle.JsonLite.JsonLiteRoot(typeof(List<Order>))]
   internal static class OrderFeed { }
   ```

   Or name an attribute you already put on types or members, and every type carrying it (or the type of every member
   carrying it) becomes a root. It is matched by its full name, so it can come from any library, such as an ORM's
   column attribute:

   ```xml
   <PropertyGroup>
     <JsonLiteRootAttributes>MyApp.StoredAsJsonAttribute</JsonLiteRootAttributes>
   </PropertyGroup>
   ```

3. Serialize and deserialize.

   ```csharp
   string json = JsonCodec<Order>.Serialize(order);
   byte[] utf8 = JsonCodec<Order>.SerializeToUtf8Bytes(order);
   Order back = JsonCodec<Order>.Deserialize(json);
   Order relaxed = JsonCodec<Order>.Deserialize(utf8, JsonLiteReadOptions.Web);   // case-insensitive names, numbers in strings
   ```

   Inside your own reader or writer:

   ```csharp
   JsonCodec<Order>.Write(writer, order);                 // one JSON value
   Order next = JsonCodec<Order>.Read(ref reader);        // positioned on the value's first token, left on its last
   ```

   A non-generic facade has the shape a binding property can name: `JsonCodec.Write<T>(T) -> string` and
   `JsonCodec.Read<T>(string) -> T`.

4. Shape the JSON with json.lite's own attributes (the `System.Text.Json` ones work too; where both are on one member
   json.lite's wins), and hold JSON of any shape in a `JsonLiteValue`:

   ```csharp
   public sealed record Order(Guid Id, IReadOnlyList<Line> Lines)
   {
       [JsonLiteName("ref")] public string? Reference { get; init; }
       [JsonLiteIgnore(JsonLiteIgnoreCondition.WhenWritingNull)] public string? Note { get; init; }
       public Dictionary<string, JsonLiteValue>? Fields { get; init; }   // custom fields, written back byte for byte
   }

   [JsonLiteStringEnum] public enum Status { Open, [JsonLiteName("on-hold")] OnHold }
   ```

   See [supported shapes](supported-shapes.md#attributes) and [dynamic values](dynamic-values.md).

5. Refusals. Malformed JSON, a token of the wrong type, `null` for a value type, a missing `required` member and an
   unknown enum name all throw `JsonException` (json.lite's own refusals are `JsonLiteException`, which derives from it;
   malformed input is the reader's own `JsonException`, so catch `JsonException`). A string that is not valid UTF-8 is
   refused the same way.

What is written: property names in camelCase (or as declared, see [build properties](build-properties.md)), in
declaration order, derived members before base members, with `null` written for null members. Dictionary keys are
written as they are. Unknown members are skipped when reading, and when a key repeats the last value wins.
