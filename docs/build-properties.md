# Build properties

Set in the project file of the assembly that declares the roots. The generated code is the same whatever `PublishAot`
or the configuration is.

| Property | Values | Default | Effect |
|----------|--------|---------|--------|
| `JsonLiteRootAttributes` | attribute metadata names, `;`-separated | (none) | A type carrying one of them, and the declared type of a property, field or parameter carrying one, is a root. |
| `JsonLiteNaming` | `CamelCase`, `AsDeclared` | `CamelCase` | How property names are written when no name attribute is present. |
| `JsonLiteEnumStyle` | `Number`, `String` | `Number` | How enums are written unless an attribute selects the string style for one. |
| `JsonLiteNameAttributes` | attribute metadata names | `System.Text.Json.Serialization.JsonPropertyNameAttribute` | Added to the attributes whose first argument renames a member. |
| `JsonLiteIgnoreAttributes` | attribute metadata names | `System.Text.Json.Serialization.JsonIgnoreAttribute` | Added to the attributes that remove a member (`Condition` is honoured). |
| `JsonLiteStringEnumAttributes` | attribute metadata names | (none) | Marker attributes that select the string style for an enum or a member. |
| `JsonLiteEmbedded` | `true` | (unset) | The standalone generator emits nothing, because another generator embeds the emitter for this assembly. |
