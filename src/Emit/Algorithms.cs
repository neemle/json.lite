using System;
using System.Collections.Generic;
using System.Linq;

namespace Neemle.JsonLite.Emit;

// Reads the parent of an item (the virtual member an override overrides): false when it has none.
internal delegate bool TryParent<T>(T item, out T parent);

// The algorithms of the planner whose cost must follow the size of their input, written over the data they read: the planner passes
// the Roslyn accessors and the tests pass counting fakes over plain values, so a test asserts a number of operations (a constant
// multiple of the input) and not a duration or a number of bytes, which depend on the machine. No state is kept between calls.
internal static class Algorithms
{
    // The root of an item: the last item of its chain of parents. Each item is answered once per call of GroupByRoot: the walk up the
    // chain stops at the first item already answered (known), and every item it passed is given the root it found, so an item
    // overridden at each of N levels costs N reads of the parent and not N(N+1)/2.
    internal static T RootOf<T>(T item, TryParent<T> parent, Dictionary<T, T> known, List<T> path) where T : notnull
    {
        path.Clear();
        var current = item;
        T root;
        while (!known.TryGetValue(current, out root!))
        {
            path.Add(current);
            if (!parent(current, out var next))
            {
                root = current;
                break;
            }
            current = next;
        }
        foreach (var visited in path) known[visited] = root;
        return root;
    }

    // The items of each root (the root itself and every item that has it at the end of its chain), in the order of the input.
    internal static Dictionary<T, List<T>> GroupByRoot<T>(IReadOnlyList<T> items, TryParent<T> parent, IEqualityComparer<T> comparer)
        where T : notnull
    {
        var known = new Dictionary<T, T>(comparer);
        var path = new List<T>();
        var groups = new Dictionary<T, List<T>>(comparer);
        for (var i = 0; i < items.Count; i++)
        {
            var item = items[i];
            var root = RootOf(item, parent, known, path);
            if (!groups.TryGetValue(root, out var group)) groups.Add(root, group = new List<T>());
            group.Add(item);
        }
        return groups;
    }

    // The number of parts of a tree of items, counted without recursion and with an early exit just past the limit: the result is the
    // number of items when it is at most max, and max + 1 when there are more. The children of a part are read as far as they can
    // still matter: once the parts counted and the parts waiting are more than the limit the rest of the tree cannot change the
    // result, so the rest of a very wide list of children is neither read nor queued.
    internal static int Parts<T>(T root, Func<T, IEnumerable<T>> children, int max)
    {
        var pending = new Stack<T>();
        pending.Push(root);
        var count = 0;
        while (pending.Count > 0 && count <= max)
        {
            var part = pending.Pop();
            count++;
            foreach (var child in children(part))
            {
                if (pending.Count + count > max) break;
                pending.Push(child);
            }
        }
        return count;
    }

    // What the object initializer sets, as (name, index of the member it takes its value from or -1): a member that is always set
    // (init-only), or one that is assigned and required, in the order of the members, then each required name no member set, in
    // the order of the names. Each member is read once, and the names already set are looked up in a set, not in the list.
    internal static List<(string Name, int Member)> InitializedNames<TMember>(IReadOnlyList<TMember> members, Func<TMember, string> nameOf,
        Func<TMember, bool> alwaysSet, Func<TMember, bool> assigned, ISet<string> required, IEqualityComparer<string> comparer)
    {
        var result = new List<(string Name, int Member)>();
        var listed = new HashSet<string>(comparer);
        for (var i = 0; i < members.Count; i++)
        {
            var member = members[i];
            var name = nameOf(member);
            if (alwaysSet(member) || assigned(member) && required.Contains(name))
            {
                result.Add((name, i));
                listed.Add(name);
            }
        }
        result.AddRange(required.Where(name => !listed.Contains(name)).OrderBy(name => name, StringComparer.Ordinal)
            .Select(name => (name, -1)));
        return result;
    }
}

// The slots a constructor parameter can bind to, indexed once for a type: a parameter binds to the slot of exactly its name, else to
// the one slot whose name differs from it only in case, and a slot binds when it is serialized (a member exists for it) or excluded
// (the argument is a default). Each slot and each member is read once, when the index is built; a parameter then costs lookups only.
internal sealed class ParameterBindings<TSlot> where TSlot : class
{
    private static readonly List<TSlot> NoSlots = new();

    private readonly Dictionary<string, int> memberIndexes = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<TSlot>> bindable = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, TSlot> exact = new(StringComparer.Ordinal);
    private readonly HashSet<int> taken = new();

    internal ParameterBindings(IReadOnlyList<TSlot> slots, Func<TSlot, string> nameOf, Func<TSlot, bool> excluded,
        IReadOnlyList<string> memberNames)
    {
        for (var i = 0; i < memberNames.Count; i++) memberIndexes.TryAdd(memberNames[i], i);
        for (var i = 0; i < slots.Count; i++)
        {
            var slot = slots[i];
            var name = nameOf(slot);
            if (!excluded(slot) && !memberIndexes.ContainsKey(name)) continue;
            if (!bindable.TryGetValue(name, out var sameName)) bindable.Add(name, sameName = new List<TSlot>());
            sameName.Add(slot);
            exact.TryAdd(name, slot);
        }
    }

    // The slots a parameter of this name can bind to: those of the name up to case, in the order of the slots.
    internal IReadOnlyList<TSlot> Candidates(string parameterName) => bindable.TryGetValue(parameterName, out var sameName) ? sameName : NoSlots;

    // The slot of exactly this name that can be bound, or null.
    internal TSlot? Exact(string parameterName) => exact.GetValueOrDefault(parameterName);

    // The index of the first member of this name.
    internal int MemberIndex(string name) => memberIndexes[name];

    // Takes a member for a parameter: false when another parameter took it already.
    internal bool Take(int memberIndex) => taken.Add(memberIndex);
}
