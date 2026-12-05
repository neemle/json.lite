using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;

namespace Neemle.JsonLite.Emit;

internal readonly struct Seq<T> : IEquatable<Seq<T>>, IEnumerable<T>
{
    private readonly ImmutableArray<T> items;

    public Seq(IEnumerable<T> items) => this.items = items.ToImmutableArray();

    public ImmutableArray<T> Items => items.IsDefault ? ImmutableArray<T>.Empty : items;

    public int Count => Items.Length;

    public T this[int index] => Items[index];

    public bool Equals(Seq<T> other) => Items.SequenceEqual(other.Items);

    public override bool Equals(object? obj) => obj is Seq<T> other && Equals(other);

    public override int GetHashCode()
    {
        var hash = 17;
        foreach (var item in Items) hash = unchecked(hash * 31 + (item?.GetHashCode() ?? 0));
        return hash;
    }

    public IEnumerator<T> GetEnumerator() => ((IEnumerable<T>)Items).GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}

internal enum ShapeKind
{
    Primitive,
    Nullable,
    Enum,
    Object,
    List,
    Array,
    Dictionary,
    Adapter,
}

internal enum Assign
{
    None,
    Setter,
    Init,
    Constructor,
}

internal sealed record MemberShape(
    string ClrName,
    string JsonName,
    string TypeId,
    string TypeDisplay,
    Assign Assign,
    bool Required,
    bool WriteOnlyWhenNotNull,
    bool MustInitialize,
    bool WriteOnlyWhenNotDefault = false);

internal sealed record ParameterShape(int Member, string? DefaultValue);

internal sealed record EnumMemberShape(string ClrName, string JsonName, string Value);

internal sealed record TypeShape(
    string Id,
    string Display,
    ShapeKind Kind,
    bool IsReferenceType,
    string Primitive,
    Seq<string> Arguments,
    Seq<MemberShape> Members,
    Seq<ParameterShape> Parameters,
    Seq<EnumMemberShape> EnumMembers,
    bool EnumAsString,
    string EnumUnderlying,
    string AdapterWrite,
    string AdapterRead,
    bool Register,
    bool DisallowUnmapped = false,
    Seq<string> IgnoredRequired = default);
