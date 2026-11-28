# Quickstart

1. Reference the package.

   ```xml
   <PackageReference Include="Neemle.JsonLite" Version="0.1.0-pre.2" />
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
   carrying it) becomes a root:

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

4. Refusals. Malformed JSON, a token of the wrong type, `null` for a value type, a missing `required` member and an
   unknown enum name all throw `JsonException` (json.lite's own refusals are `JsonLiteException`, which derives from it).

What is written: property names in camelCase (or as declared, see [build properties](build-properties.md)), in
declaration order, derived members before base members, with `null` written for null members. Dictionary keys are
written as they are. Unknown members are skipped when reading, and when a key repeats the last value wins.
