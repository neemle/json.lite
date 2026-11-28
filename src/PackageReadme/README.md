# Neemle.JsonLite

A source generator that writes a System.Text.Json reader and writer for each of your types at build time, with the small
runtime the generated code calls. No reflection and no serializer context at run time (NativeAOT-friendly).

```csharp
[assembly: Neemle.JsonLite.JsonLiteRoot(typeof(Order))]

var json = JsonCodec<Order>.Serialize(order);
var back = JsonCodec<Order>.Deserialize(json);
```

- One package: the generator, the embeddable emitter and the runtime.
- One build-time dependency, declared with compile assets only and never copied into your output:
  `Neemle.CSharpComposer` (the generator writes C# through it).
- Pre-release (0.x): names and generated shapes may change between versions.

Source and documentation: https://github.com/neemle/json.lite
