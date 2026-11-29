[← Documentation](README.md)

# Build properties

Set in the project file of the assembly that declares the roots. The package's `buildTransitive` props make each of them
visible to the generator. The generated code is the same whatever `PublishAot` or the configuration is.

| Property | Values | Default | Effect |
|----------|--------|---------|--------|
| `JsonLiteRootAttributes` | attribute full names (`Namespace.NameAttribute`), `;`- or `,`-separated | (none) | A type declared in the assembly carrying one of them is a root, and so is the declared type of a property, field or parameter carrying one. The attribute is matched by its full name only, so it can live in any assembly (an ORM's column attribute, a web framework's body attribute) and json.lite never references it. Every type reachable from such a root gets a codec as well. |
| `JsonLiteNaming` | `CamelCase`, `AsDeclared` | `CamelCase` | How property names are written when no name attribute is present. |
| `JsonLiteEnumStyle` | `Number`, `String` | `Number` | How enums are written unless an attribute selects the string style for one. |
| `JsonLiteNameAttributes` | attribute full names | `Neemle.JsonLite.JsonLiteNameAttribute`, `System.Text.Json.Serialization.JsonPropertyNameAttribute` | Appended to the attributes whose first argument renames a member. |
| `JsonLiteIgnoreAttributes` | attribute full names | `Neemle.JsonLite.JsonLiteIgnoreAttribute`, `System.Text.Json.Serialization.JsonIgnoreAttribute` | Appended to the attributes that remove a member. Their `Condition` (named, or the only constructor argument) is read by the name of its enum member: `Never`, `Always`, `WhenWritingNull`, `WhenWritingDefault`. |
| `JsonLiteStringEnumAttributes` | attribute full names | `Neemle.JsonLite.JsonLiteStringEnumAttribute` | Appended to the marker attributes that select the string style for an enum or a member. |
| `JsonLiteEmbedded` | `true` | (unset) | The standalone generator emits nothing, because another generator embeds the emitter for this assembly. |

On one member, the first name or ignore attribute in list order is the one used: json.lite's own, then
`System.Text.Json`'s, then the configured ones in the order given.

```xml
<PropertyGroup>
  <JsonLiteRootAttributes>MyOrm.JsonColumnAttribute;MyWeb.FromBodyAttribute</JsonLiteRootAttributes>
  <JsonLiteEnumStyle>String</JsonLiteEnumStyle>
</PropertyGroup>
```
