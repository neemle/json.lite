using System;

namespace Neemle.JsonLite;

// Names a root: a type whose codec is emitted. On the assembly it names the type given; on a class, struct or enum
// without an argument it names that type, and with an argument it names the type given.
[AttributeUsage(AttributeTargets.Assembly | AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Enum,
    AllowMultiple = true)]
public sealed class JsonLiteRootAttribute : Attribute
{
    public JsonLiteRootAttribute()
    {
    }

    public JsonLiteRootAttribute(Type type) => Type = type;

    public Type? Type { get; }
}
