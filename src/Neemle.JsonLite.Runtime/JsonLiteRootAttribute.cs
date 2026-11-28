using System;

namespace Neemle.JsonLite;

[AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true)]
public sealed class JsonLiteRootAttribute : Attribute
{
    public JsonLiteRootAttribute(Type type) => Type = type;

    public Type Type { get; }
}
