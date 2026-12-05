using System;
using System.Collections.Generic;
using System.Linq;
using Neemle.CSharpComposer;
using Neemle.CSharpComposer.Model;

namespace Neemle.JsonLite.Emit;

internal sealed class CodeWriter
{
    private const string Runtime = "global::Neemle.JsonLite.";
    private const string TokenType = "global::System.Text.Json.JsonTokenType";
    private const string Writer = "global::System.Text.Json.Utf8JsonWriter";
    private const string Reader = "global::System.Text.Json.Utf8JsonReader";
    private const string Options = Runtime + "JsonLiteReadOptions";

    private readonly Dictionary<string, TypeShape> byId;

    internal CodeWriter(JsonLitePlan plan) => byId = plan.Types.ToDictionary(t => t.Id, StringComparer.Ordinal);

    internal static CsTypeDeclaration Class(JsonLitePlan plan, string className)
    {
        var writer = new CodeWriter(plan);
        var type = Cs.Document().Class(className).Internal().Static();
        var registrations = plan.Types.Where(t => t.Register)
            .Select(t => Cs.Statement(TypeRef(Runtime + "JsonCodec<" + t.Display + ">").Member("Register")
                .Call(Cs.Id("W_" + t.Id), Cs.Id("R_" + t.Id))))
            .ToArray();
        type = type.Method(Cs.Void, "Register")
            .Attribute(Cs.Attribute(Cs.RawType("global::System.Runtime.CompilerServices.ModuleInitializer")))
            .Internal().Static()
            .Body(registrations)
            .End();
        foreach (var shape in plan.Types)
        {
            if (shape.Kind is ShapeKind.Object or ShapeKind.Enum)
            {
                var names = shape.Kind == ShapeKind.Object
                    ? shape.Members.Select(m => m.JsonName)
                    : shape.EnumMembers.Select(m => m.JsonName);
                type = type.Field(Cs.RawType(Runtime + "JsonLiteNames"), "N_" + shape.Id).Private().Static().ReadOnly()
                    .Initialize(New(Runtime + "JsonLiteNames", names.Select(n => Cs.Literal(n)).ToArray()))
                    .End();
            }
            type = type.Method(Cs.Void, "W_" + shape.Id).Private().Static()
                .Parameter(Cs.RawType(Writer), "w")
                .Parameter(Cs.RawType(shape.Display), "v")
                .Body(writer.Write(shape))
                .End();
            type = type.Method(Cs.RawType(shape.Display), "R_" + shape.Id).Private().Static()
                .Parameter(Cs.RawType(Reader), "r", "ref")
                .Parameter(Cs.RawType(Options), "o")
                .Body(writer.Read(shape))
                .End();
        }
        return type.Build();
    }

    internal CsStatement[] Write(TypeShape shape) => shape.Kind switch
    {
        ShapeKind.Primitive => new[] { WritePrimitive(shape.Primitive, Cs.Id("v")) },
        ShapeKind.Nullable => new[]
        {
            Cs.If(Cs.Id("v").Member("HasValue"),
                Cs.Body(Cs.Statement(WriteCall(shape.Arguments[0], Cs.Id("v").Member("Value")))),
                Cs.Block(Cs.Statement(W("WriteNullValue")))),
        },
        ShapeKind.Enum => WriteEnum(shape),
        ShapeKind.Object => WriteObject(shape),
        ShapeKind.List or ShapeKind.Array => Prefix(shape, new[]
        {
            Cs.Statement(W("WriteStartArray")),
            Cs.ForEach("item", Cs.Id("v"), Cs.Body(Cs.Statement(WriteCall(shape.Arguments[0], Cs.Id("item"))))),
            Cs.Statement(W("WriteEndArray")),
        }),
        ShapeKind.Dictionary => Prefix(shape, new[]
        {
            Cs.Statement(W("WriteStartObject")),
            Cs.ForEach("pair", Cs.Id("v"), Cs.Body(
                Cs.Statement(W("WritePropertyName", Cs.Id("pair").Member("Key"))),
                Cs.Statement(WriteCall(shape.Arguments[0], Cs.Id("pair").Member("Value"))))),
            Cs.Statement(W("WriteEndObject")),
        }),
        ShapeKind.Adapter => new[]
        {
            Cs.Statement(Method(shape.AdapterWrite, shape.Arguments.Select(a => byId[a].Display))
                .Call(new[] { Cs.Id("w"), Cs.Id("v") }.Concat(shape.Arguments.Select(a => Cs.Id("W_" + a))).ToArray())),
        },
        _ => throw new InvalidOperationException(shape.Kind.ToString()),
    };

    internal CsStatement[] Read(TypeShape shape) => shape.Kind switch
    {
        ShapeKind.Primitive => new[] { Cs.Return(ReadPrimitive(shape)) },
        ShapeKind.Nullable => new[]
        {
            Cs.If(IsNullToken(), Cs.Body(Cs.Return(Cs.Literal(null)))),
            Cs.Return(ReadCall(shape.Arguments[0])),
        },
        ShapeKind.Enum => ReadEnum(shape),
        ShapeKind.Object => ReadObject(shape),
        ShapeKind.List or ShapeKind.Array => ReadPrefix(shape, new[]
        {
            Cs.Statement(Helper("StartArray", Ref("r"))),
            Cs.Var("list", New("global::System.Collections.Generic.List<" + byId[shape.Arguments[0]].Display + ">")),
            Cs.While(Helper("NextItem", Ref("r")), Cs.Body(
                Cs.Statement(Cs.Id("list").Member("Add").Call(ReadCall(shape.Arguments[0]))))),
            Cs.Return(shape.Kind == ShapeKind.Array ? Cs.Id("list").Member("ToArray").Call() : Cs.Id("list")),
        }),
        ShapeKind.Dictionary => ReadPrefix(shape, new[]
        {
            Cs.Statement(Helper("StartObject", Ref("r"))),
            Cs.Var("map", New("global::System.Collections.Generic.Dictionary<string, " + byId[shape.Arguments[0]].Display + ">")),
            Cs.While(Helper("NextProperty", Ref("r")), Cs.Body(
                Cs.Var("key", Helper("Key", Ref("r"))),
                Cs.Statement(Helper("Value", Ref("r"))),
                Cs.Statement(Cs.Assign(Index(Cs.Id("map"), Cs.Id("key")), ReadCall(shape.Arguments[0]))))),
            Cs.Return(Cs.Id("map")),
        }),
        ShapeKind.Adapter => new[]
        {
            Cs.Return(Method(shape.AdapterRead, shape.Arguments.Select(a => byId[a].Display))
                .Call(new[] { Ref("r"), Cs.Id("o") }.Concat(shape.Arguments.Select(a => Cs.Id("R_" + a))).ToArray())),
        },
        _ => throw new InvalidOperationException(shape.Kind.ToString()),
    };

    private CsStatement[] WriteObject(TypeShape shape)
    {
        var statements = new List<CsStatement> { Cs.Statement(W("WriteStartObject")) };
        foreach (var member in shape.Members)
        {
            var value = Cs.Id("v").Member(member.ClrName);
            var write = new[]
            {
                Cs.Statement(W("WritePropertyName", Cs.Literal(member.JsonName))),
                Cs.Statement(WriteCall(member.TypeId, value)),
            };
            if (member.WriteOnlyWhenNotNull)
                statements.Add(Cs.If(Cs.Binary(CsOperator.NotEqual, value, Cs.Literal(null)), Cs.Body(write)));
            else if (member.WriteOnlyWhenNotDefault)
                statements.Add(Cs.If(Cs.Unary(CsOperator.Not, Cs.RawExpression(
                        "global::System.Collections.Generic.EqualityComparer<" + member.TypeDisplay + ">.Default")
                    .Member("Equals").Call(value, Cs.RawExpression("default(" + member.TypeDisplay + ")"))), Cs.Body(write)));
            else statements.AddRange(write);
        }
        statements.Add(Cs.Statement(W("WriteEndObject")));
        return Prefix(shape, statements.ToArray());
    }

    private CsStatement[] ReadObject(TypeShape shape)
    {
        var statements = new List<CsStatement> { Cs.Statement(Helper("StartObject", Ref("r"))) };
        var members = shape.Members;
        var creation = shape.Creation!;
        var defaults = new Dictionary<int, string?>();
        foreach (var argument in creation.Arguments.Where(a => a.Member >= 0)) defaults[argument.Member] = argument.Literal;
        var sections = new List<CsSwitchSection>();
        for (var i = 0; i < members.Count; i++)
        {
            var member = members[i];
            if (member.Assign == Assign.None)
            {
                if (shape.DisallowUnmapped)
                    sections.Add(Cs.Section(Cs.Body(Cs.Statement(Helper("Skip", Ref("r"))), Cs.Break()), Cs.Case(Cs.Literal(i))));
                continue;
            }
            var initial = defaults.TryGetValue(i, out var d) && d is not null
                ? Cs.RawExpression(d)
                : NullForgiving(new CsExpression(ExpressionKind.Default, "", Values<CsExpression>.Empty));
            statements.Add(Cs.Local(Cs.RawType(member.TypeDisplay), "m" + i, initial));
            if (Tracked(member)) statements.Add(Cs.Local(Cs.Bool, "s" + i, Cs.Literal(false)));
            var body = new List<CsStatement>
            {
                Cs.Statement(Helper("Value", Ref("r"))),
                Cs.Statement(Cs.Assign(Cs.Id("m" + i), ReadCall(member.TypeId))),
            };
            if (Tracked(member)) body.Add(Cs.Statement(Cs.Assign(Cs.Id("s" + i), Cs.Literal(true))));
            body.Add(Cs.Break());
            sections.Add(Cs.Section(Cs.Body(body.ToArray()), Cs.Case(Cs.Literal(i))));
        }
        sections.Add(shape.DisallowUnmapped
            ? Cs.Section(Cs.Body(Cs.Throw(Helper("Unmapped", Ref("r"), Cs.Literal(shape.Display.Replace("global::", ""))))), Cs.Default())
            : Cs.Section(Cs.Body(Cs.Statement(Helper("Skip", Ref("r"))), Cs.Break()), Cs.Default()));
        statements.Add(Cs.While(Helper("NextProperty", Ref("r")), Cs.Body(
            Cs.Switch(Helper("Match", Ref("r"), Cs.Id("o"), Cs.Id("N_" + shape.Id)), sections.ToArray()))));
        for (var i = 0; i < members.Count; i++)
            if (members[i].Required)
                statements.Add(Cs.If(Cs.Unary(CsOperator.Not, Cs.Id("s" + i)), Cs.Body(Cs.Throw(
                    Helper("MissingRequired", Cs.Literal(shape.Display.Replace("global::", "")), Cs.Literal(members[i].JsonName))))));
        // Every constructor argument is a local of the parameter's own type, passed by name alone: it converts to the chosen
        // constructor's parameter by identity, so the call binds to that constructor and to no other overload.
        var arguments = new List<CsExpression>();
        for (var k = 0; k < creation.Arguments.Count; k++)
        {
            var argument = creation.Arguments[k];
            var initial = argument.Member >= 0 ? Cs.Id("m" + argument.Member)
                : argument.Literal is null ? Cs.RawExpression("default(" + argument.TypeDisplay + ")!") : Cs.RawExpression(argument.Literal);
            statements.Add(Cs.Local(Cs.RawType(argument.TypeDisplay), "a" + k, initial));
            arguments.Add(Cs.Id("a" + k));
        }
        var initializer = creation.Initializers.Select(i => Cs.Assign(Cs.Id(i.ClrName), i.Member >= 0 ? Cs.Id("m" + i.Member)
            : NullForgiving(new CsExpression(ExpressionKind.Default, "", Values<CsExpression>.Empty)))).ToArray();
        var created = New(shape.Display, arguments.ToArray());
        if (initializer.Length > 0)
            created = created with
            {
                Initializer = new CsExpression(ExpressionKind.Initializer, "", new Values<CsExpression>(initializer)),
            };
        statements.Add(Cs.Var("result", created));
        for (var i = 0; i < members.Count; i++)
            if (members[i].Assign == Assign.Setter && creation.Initializers.All(init => init.Member != i))
                statements.Add(Cs.If(Cs.Id("s" + i), Cs.Body(Cs.Statement(Cs.Assign(Cs.Id("result").Member(members[i].ClrName), Cs.Id("m" + i))))));
        statements.Add(Cs.Return(Cs.Id("result")));
        return ReadPrefix(shape, statements.ToArray());
    }

    private static bool Tracked(MemberShape member) => member.Required || member.Assign == Assign.Setter;

    private CsStatement[] WriteEnum(TypeShape shape)
    {
        var number = Cs.Statement(W("WriteNumberValue", Cast(shape.EnumUnderlying, Cs.Id("v"))));
        if (!shape.EnumAsString) return new[] { number };
        var sections = shape.EnumMembers.Select(m => Cs.Section(
            Cs.Body(Cs.Statement(W("WriteStringValue", Cs.Literal(m.JsonName))), Cs.Return()),
            Cs.Case(TypeRef(shape.Display).Member(m.ClrName)))).ToArray();
        return sections.Length == 0 ? new[] { number } : new[] { Cs.Switch(Cs.Id("v"), sections), number };
    }

    private CsStatement[] ReadEnum(TypeShape shape)
    {
        var label = Cs.Literal(shape.Display.Replace("global::", ""));
        var number = new[]
        {
            Cs.Statement(Helper("Number", Ref("r"), label)),
            Cs.Return(Cast(shape.Display, Helper(UnderlyingReader(shape.EnumUnderlying), Ref("r"), TypeRef(Options).Member("Default")))),
        };
        if (!shape.EnumAsString) return number;
        var sections = shape.EnumMembers.Select((m, i) => Cs.Section(
            Cs.Body(Cs.Return(TypeRef(shape.Display).Member(m.ClrName))), Cs.Case(Cs.Literal(i)))).ToArray();
        var matched = new List<CsStatement>();
        if (sections.Length > 0) matched.Add(Cs.Switch(Helper("MatchEnum", Ref("r"), Cs.Id("N_" + shape.Id)), sections));
        var enumText = TypeRef(Runtime + "JsonLiteRead").Member("EnumText") with
        {
            TypeArguments = new Values<CsType>(new[] { Cs.RawType(shape.EnumUnderlying) }),
        };
        matched.Add(Cs.Local(Cs.RawType(shape.EnumUnderlying), "n", new CsExpression(ExpressionKind.Default, "", Values<CsExpression>.Empty)));
        matched.Add(Cs.If(enumText.Call(Ref("r"), Out("n")), Cs.Body(Cs.Return(Cast(shape.Display, Cs.Id("n"))))));
        matched.Add(Cs.Throw(Helper("UnknownEnum", Ref("r"), label)));
        return new[] { Cs.If(Cs.Binary(CsOperator.Equal, Cs.Id("r").Member("TokenType"), TypeRef(TokenType).Member("String")),
            Cs.Body(matched.ToArray())) }.Concat(number).ToArray();
    }

    private static string UnderlyingReader(string underlying) => underlying switch
    {
        "byte" => "Byte",
        "sbyte" => "SByte",
        "short" => "Int16",
        "ushort" => "UInt16",
        "uint" => "UInt32",
        "long" => "Int64",
        "ulong" => "UInt64",
        _ => "Int32",
    };

    private static CsStatement WritePrimitive(string primitive, CsExpression value) => primitive switch
    {
        "String" => Cs.Statement(Helper("String", Cs.Id("w"), value, "JsonLiteWrite")),
        "Char" => Cs.Statement(Helper("Char", Cs.Id("w"), value, "JsonLiteWrite")),
        "Element" or "Dynamic" or "DateOnly" or "TimeOnly" or "TimeSpan" => Cs.Statement(Helper(primitive, Cs.Id("w"), value, "JsonLiteWrite")),
        "Boolean" => Cs.Statement(W("WriteBooleanValue", value)),
        "Guid" or "DateTime" or "DateTimeOffset" => Cs.Statement(W("WriteStringValue", value)),
        _ => Cs.Statement(W("WriteNumberValue", value)),
    };

    private static CsExpression ReadPrimitive(TypeShape shape)
    {
        var call = Helper(shape.Primitive, Ref("r"), Cs.Id("o"));
        return shape.Primitive == "String" ? NullForgiving(call) : call;
    }

    private static CsStatement[] Prefix(TypeShape shape, CsStatement[] body) => shape.IsReferenceType
        ? new[] { Cs.If(Cs.Binary(CsOperator.Equal, Cs.Id("v"), Cs.Literal(null)), Cs.Body(Cs.Statement(W("WriteNullValue")), Cs.Return())) }
            .Concat(body).ToArray()
        : body;

    private static CsStatement[] ReadPrefix(TypeShape shape, CsStatement[] body) => shape.IsReferenceType
        ? new[] { Cs.If(IsNullToken(), Cs.Body(Cs.Return(NullForgiving(Cs.Literal(null))))) }.Concat(body).ToArray()
        : body;

    private static CsExpression IsNullToken() =>
        Cs.Binary(CsOperator.Equal, Cs.Id("r").Member("TokenType"), TypeRef(TokenType).Member("Null"));

    private static CsExpression WriteCall(string id, CsExpression value) => Cs.Id("W_" + id).Call(Cs.Id("w"), value);

    private static CsExpression ReadCall(string id) => Cs.Id("R_" + id).Call(Ref("r"), Cs.Id("o"));

    private static CsExpression W(string method, params CsExpression[] arguments) => Cs.Id("w").Member(method).Call(arguments);

    private static CsExpression Helper(string method, params CsExpression[] arguments) =>
        TypeRef(Runtime + "JsonLiteRead").Member(method).Call(arguments);

    private static CsExpression Helper(string method, CsExpression writer, CsExpression value, string type) =>
        TypeRef(Runtime + type).Member(method).Call(writer, value);

    private static CsExpression Method(string qualified, IEnumerable<string> typeArguments)
    {
        var split = qualified.LastIndexOf('.');
        var arguments = typeArguments.Select(Cs.RawType).ToArray();
        var member = TypeRef(qualified.Substring(0, split)).Member(qualified.Substring(split + 1));
        return arguments.Length == 0 ? member : member with { TypeArguments = new Values<CsType>(arguments) };
    }

    internal static CsExpression TypeRef(string type) =>
        new(ExpressionKind.TypeReference, "", Values<CsExpression>.Empty) { Type = Cs.RawType(type) };

    private static CsExpression Ref(string name) =>
        new(ExpressionKind.Argument, "", new Values<CsExpression>(new[] { Cs.Id(name) })) { ArgumentModifier = ArgumentModifier.Ref };

    private static CsExpression Out(string name) =>
        new(ExpressionKind.Argument, "", new Values<CsExpression>(new[] { Cs.Id(name) })) { ArgumentModifier = ArgumentModifier.Out };

    private static CsExpression New(string type, params CsExpression[] arguments) =>
        new(ExpressionKind.New, "", new Values<CsExpression>(arguments)) { Type = Cs.RawType(type) };

    private static CsExpression Cast(string type, CsExpression value) =>
        new(ExpressionKind.Cast, "", new Values<CsExpression>(new[] { value })) { Type = Cs.RawType(type) };

    private static CsExpression Index(CsExpression target, CsExpression key) =>
        new(ExpressionKind.Index, "", new Values<CsExpression>(new[] { target, key }));

    private static CsExpression NullForgiving(CsExpression value) =>
        new(ExpressionKind.NullForgiving, "", new Values<CsExpression>(new[] { value }));
}
