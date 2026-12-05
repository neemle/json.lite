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
    bool WriteOnlyWhenNotDefault = false);

// One argument of the chosen constructor: the generated reader declares a local of TypeDisplay (the parameter's own type)
// for it and passes that identifier, so the argument converts to the parameter by identity. Member is the index of the
// serialized member it is read from, or -1 for an ignored one; Literal is the parameter's explicit default, as C# text,
// or null when it has none (the local then starts as default of its type).
internal sealed record ArgumentShape(string TypeDisplay, int Member, string? Literal);

// One member the object initializer sets: Member is the index of the serialized member it takes its value from, or -1 for
// a member nothing is read for (it is set to default).
internal sealed record InitShape(string ClrName, int Member);

// How an object is created: the chosen constructor's arguments, in parameter order, and the object initializer.
internal sealed record CreationShape(Seq<ArgumentShape> Arguments, Seq<InitShape> Initializers);

internal sealed record EnumMemberShape(string ClrName, string JsonName, string Value);

internal sealed record TypeShape(
    string Id,
    string Display,
    ShapeKind Kind,
    bool IsReferenceType,
    string Primitive,
    Seq<string> Arguments,
    Seq<MemberShape> Members,
    CreationShape? Creation,
    Seq<EnumMemberShape> EnumMembers,
    bool EnumAsString,
    string EnumUnderlying,
    string AdapterWrite,
    string AdapterRead,
    bool Register,
    bool DisallowUnmapped = false);
