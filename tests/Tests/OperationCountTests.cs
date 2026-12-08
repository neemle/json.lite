using System.Collections;
using Neemle.JsonLite.Emit;
using Xunit;

namespace Neemle.JsonLite.Tests;

// JSON-7 and JSON-10: how the planner's cost follows the size of its input is asserted as a NUMBER OF OPERATIONS on the data the
// algorithms read (Algorithms.cs, written over accessors the planner fills with Roslyn's and these tests with counting fakes over plain
// ints and strings), as a constant multiple of the input. A duration or a number of bytes depends on the machine and its load; a count
// does not. The quadratic versions these replaced (the walk up the chain from every item, a scan of the declarations per root, a scan of
// the slots per parameter, a scan of the initialized names per required name, a queue of every type argument) each make a count below
// grow with the square of the input, which is how they were shown to fail these tests. The counts see the data the algorithms read
// through their accessors and comparers; a scan of a collection the helper builds for itself is not counted, and is kept out by
// reading the helper (Algorithms.cs is short), as the review of this item noted.
public sealed class OperationCountTests
{
    private sealed class CountingComparer<T> : IEqualityComparer<T> where T : notnull
    {
        public int Operations { get; private set; }

        public bool Equals(T? x, T? y)
        {
            Operations++;
            return EqualityComparer<T>.Default.Equals(x, y);
        }

        public int GetHashCode(T item)
        {
            Operations++;
            return item.GetHashCode();
        }
    }

    private sealed class CountingList<T>(IReadOnlyList<T> items) : IReadOnlyList<T>
    {
        public int Reads { get; private set; }

        public int Count => items.Count;

        public T this[int index]
        {
            get
            {
                Reads++;
                return items[index];
            }
        }

        public IEnumerator<T> GetEnumerator()
        {
            foreach (var item in items)
            {
                Reads++;
                yield return item;
            }
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    private sealed class CountingParent(Func<int, int?> parentOf)
    {
        public int Calls { get; private set; }

        public bool TryParent(int item, out int parent)
        {
            Calls++;
            var found = parentOf(item);
            parent = found.GetValueOrDefault();
            return found.HasValue;
        }
    }

    // The root by the plain walk up the chain, the oracle.
    private static int WalkRoot(int item, Func<int, int?> parentOf)
    {
        while (parentOf(item) is { } parent) item = parent;
        return item;
    }

    [Theory]
    [InlineData(1_000, true)]
    [InlineData(1_000, false)]
    [InlineData(8_000, true)]
    [InlineData(8_000, false)]
    public void The_root_of_every_item_of_a_chain_costs_a_constant_number_of_operations_each(int levels, bool derivedFirst)
    {
        // Item k overrides item k - 1 (item 0 is the root); the planner meets the most derived declaration first.
        var items = Enumerable.Range(0, levels).ToList();
        if (derivedFirst) items.Reverse();
        var parent = new CountingParent(i => i == 0 ? null : i - 1);
        var comparer = new CountingComparer<int>();

        var groups = Algorithms.GroupByRoot(items, parent.TryParent, comparer);

        var only = Assert.Single(groups);
        Assert.Equal(0, only.Key);
        Assert.Equal(items, only.Value);
        // A walk up the chain from every item reads N(N+1)/2 parents; one answer per item reads at most 2N.
        Assert.True(parent.Calls <= 2 * levels, $"{parent.Calls} reads of the parent for a chain of {levels}");
        Assert.True(comparer.Operations <= 8 * levels, $"{comparer.Operations} comparisons for a chain of {levels}");
    }

    [Theory]
    [InlineData(1_000)]
    [InlineData(20_000)]
    public void Grouping_n_declarations_that_override_nothing_looks_up_each_once_or_twice(int declarations)
    {
        var items = Enumerable.Range(0, declarations).ToList();
        var parent = new CountingParent(_ => null);
        var comparer = new CountingComparer<int>();

        var groups = Algorithms.GroupByRoot(items, parent.TryParent, comparer);

        Assert.Equal(declarations, groups.Count);
        Assert.Equal(declarations, parent.Calls);
        // Per declaration: the answered-roots lookup, its write, the group lookup and the group insertion (each is one hash, the
        // distinct keys make no equality test); a scan of the groups per declaration would be N squared.
        Assert.True(comparer.Operations <= 6 * declarations, $"{comparer.Operations} comparisons for {declarations} declarations");
    }

    public static IEnumerable<object[]> Forests()
    {
        // item -> parent, as arrays (-1: none); the order of the items is the order they are grouped in.
        yield return new object[] { "one chain", new[] { -1, 0, 1, 2, 3, 4 } };
        yield return new object[] { "none overrides", new[] { -1, -1, -1, -1 } };
        yield return new object[] { "two chains interleaved", new[] { -1, -1, 0, 1, 2, 3, 4, 5 } };
        yield return new object[] { "a star", new[] { -1, 0, 0, 0, 0, 0 } };
        yield return new object[] { "a tree", new[] { -1, 0, 0, 1, 1, 2, 2, 3, 3 } };
        yield return new object[] { "a root in the middle of the order", new[] { 2, 2, -1, 2, 5, -1, 5 } };
        var random = new Random(7);
        var parents = new int[400];
        for (var i = 0; i < parents.Length; i++) parents[i] = i == 0 || random.Next(5) == 0 ? -1 : random.Next(i);
        yield return new object[] { "a random forest", parents };
    }

    [Theory]
    [MemberData(nameof(Forests))]
    public void The_groups_are_the_ones_the_walk_up_the_chain_makes(string label, int[] parents)
    {
        int? ParentOf(int item) => parents[item] < 0 ? null : parents[item];
        var items = Enumerable.Range(0, parents.Length).ToList();
        var parent = new CountingParent(ParentOf);

        var groups = Algorithms.GroupByRoot(items, parent.TryParent, EqualityComparer<int>.Default);

        var expected = items.GroupBy(item => WalkRoot(item, ParentOf)).ToDictionary(group => group.Key, group => group.ToList());
        Assert.True(expected.Count == groups.Count && expected.All(pair => groups.TryGetValue(pair.Key, out var group) && group.SequenceEqual(pair.Value)),
            label + ": " + string.Join(";", groups.Select(pair => pair.Key + "=" + string.Join(",", pair.Value))));
        // The keys come in the order their first item comes, as the planner's slots do.
        Assert.Equal(expected.Keys, groups.Keys);
    }

    private sealed record Slot(string Name, bool Excluded);

    [Theory]
    [InlineData(1_000)]
    [InlineData(20_000)]
    public void Binding_n_parameters_reads_each_slot_and_member_once_in_all(int count)
    {
        var slots = new CountingList<Slot>(Enumerable.Range(0, count).Select(i => new Slot("P" + i, false)).ToList());
        var memberNames = new CountingList<string>(Enumerable.Range(0, count).Select(i => "P" + i).ToList());
        var nameReads = 0;

        var bindings = new ParameterBindings<Slot>(slots, slot =>
        {
            nameReads++;
            return slot.Name;
        }, slot => slot.Excluded, memberNames);
        var readsOfTheIndex = (slots.Reads, memberNames.Reads, nameReads);

        // One parameter for each slot, named as the slot but in lower case, so the slot is the one that differs only in case.
        for (var i = 0; i < count; i++)
        {
            var parameter = "p" + i;
            var candidates = bindings.Candidates(parameter);
            var bound = bindings.Exact(parameter) ?? Assert.Single(candidates);
            Assert.Equal("P" + i, bound.Name);
            Assert.True(bindings.Take(bindings.MemberIndex(bound.Name)));
        }

        // The index reads the slots and the members a constant number of times (once, today); the parameters read none of them (a
        // scan of the slots per parameter reads count * count).
        Assert.InRange(slots.Reads, count, 2 * count);
        Assert.InRange(memberNames.Reads, count, 2 * count);
        Assert.InRange(nameReads, count, 2 * count);
        Assert.Equal(readsOfTheIndex, (slots.Reads, memberNames.Reads, nameReads));
    }

    [Fact]
    public void A_parameter_binds_to_the_exact_name_then_to_the_one_name_that_differs_in_case_and_a_member_is_taken_once()
    {
        var slots = new List<Slot> { new("Value", false), new("value", false), new("Other", true), new("Unserialized", false) };
        var bindings = new ParameterBindings<Slot>(slots, slot => slot.Name, slot => slot.Excluded, new[] { "Value", "value", "Value", "Z" });

        Assert.Equal(new[] { "Value", "value" }, bindings.Candidates("VALUE").Select(slot => slot.Name));
        Assert.Equal("value", bindings.Exact("value")!.Name);
        Assert.Null(bindings.Exact("VALUE"));
        Assert.Equal(new[] { "Other" }, bindings.Candidates("other").Select(slot => slot.Name));
        Assert.Empty(bindings.Candidates("Unserialized"));
        Assert.Empty(bindings.Candidates("Missing"));
        Assert.Equal(0, bindings.MemberIndex("Value"));
        Assert.Equal(1, bindings.MemberIndex("value"));
        Assert.True(bindings.Take(0));
        Assert.False(bindings.Take(0));
    }

    [Theory]
    [InlineData(1_000)]
    [InlineData(20_000)]
    public void Finding_what_the_initializer_sets_reads_each_member_once_and_compares_a_constant_number_of_names_each(int count)
    {
        // All the members are required, and as many required names again belong to no member.
        var names = Enumerable.Range(0, count).Select(i => "M" + i).ToList();
        var members = new CountingList<string>(names);
        var required = new HashSet<string>(names.Concat(Enumerable.Range(0, count).Select(i => "Z" + i)), StringComparer.Ordinal);
        var comparer = new CountingComparer<string>();
        var nameReads = 0;

        var set = Algorithms.InitializedNames(members, member =>
        {
            nameReads++;
            return member;
        }, _ => false, _ => true, required, comparer);

        Assert.Equal(count, members.Reads);
        Assert.Equal(count, nameReads);
        Assert.Equal(2 * count, set.Count);
        Assert.Equal(names.Select((name, index) => (name, index)), set.Take(count));
        Assert.Equal(Enumerable.Range(0, count).Select(i => "Z" + i).OrderBy(name => name, StringComparer.Ordinal).Select(name => (name, -1)), set.Skip(count));
        // A scan of the names already set per required name compares count * count times.
        Assert.True(comparer.Operations <= 8 * count, $"{comparer.Operations} comparisons for {count} members and {2 * count} required names");
    }

    [Fact]
    public void Always_set_members_are_set_and_assigned_ones_only_when_required()
    {
        var members = new[] { "a", "b", "c", "d" };
        var set = Algorithms.InitializedNames(members, member => member, member => member == "a", member => member != "d",
            new HashSet<string> { "b", "d", "e", "A" }, StringComparer.Ordinal);
        Assert.Equal(new[] { ("a", 0), ("b", 1), ("A", -1), ("d", -1), ("e", -1) }, set);
    }

    private sealed class WideChildren(int width)
    {
        public int Enumerated { get; private set; }

        public IEnumerable<int> Of(int part)
        {
            if (part != 0) yield break;
            for (var i = 1; i <= width; i++)
            {
                Enumerated++;
                yield return i;
            }
        }
    }

    [Theory]
    [InlineData(300)]
    [InlineData(8_192)]
    [InlineData(1_000_000)]
    public void Counting_the_parts_of_a_very_wide_type_reads_just_past_the_limit_of_its_arguments(int width)
    {
        const int max = 256;
        var children = new WideChildren(width);

        var parts = Algorithms.Parts(0, children.Of, max);

        Assert.Equal(max + 1, parts);
        // The walk stops: the arguments read are those that fit the limit and the one that crossed it, whatever the width (a queue of
        // every argument reads all of them).
        Assert.True(children.Enumerated <= max + 1, $"{children.Enumerated} of {width} arguments read");
    }

    [Fact]
    public void A_type_of_up_to_the_limit_is_counted_whole_and_one_past_it_is_cut()
    {
        // A chain of parts, each holding the next one: n parts are n.
        IEnumerable<int> Next(int part) => part < 255 ? new[] { part + 1 } : Array.Empty<int>();
        Assert.Equal(256, Algorithms.Parts(0, Next, 256));
        Assert.Equal(257, Algorithms.Parts(0, part => part < 256 ? new[] { part + 1 } : Array.Empty<int>(), 256));
        Assert.Equal(257, Algorithms.Parts(0, part => part < 1_000 ? new[] { part + 1 } : Array.Empty<int>(), 256));
        Assert.Equal(1, Algorithms.Parts(0, _ => Array.Empty<int>(), 256));
    }
}
