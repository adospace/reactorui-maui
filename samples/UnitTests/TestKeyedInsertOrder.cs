using System;
using System.Collections.Generic;
using System.Linq;
using MauiReactor;
using Shouldly;

namespace UnitTests;

/// <summary>
/// Renders whatever list the test assigns, so each test can go from any list to any other.
/// </summary>
class ArrangedListPage : Component
{
    public Func<VisualNode[]> Items { get; set; } = () => [];

    // Assigned by the test: the page itself is re-rendered in place, never migrated.
    public Action? Refresh { get; private set; }

    public override VisualNode Render()
    {
        Refresh = Invalidate;

        return ContentPage(
            VStack(
                Items()
            )
            .AutomationId("container")
        );
    }
}

class CountedItemState
{
    public int Counter { get; set; }
}

class CountedItem : Component<CountedItemState>
{
    public string Title { get; set; } = "";

    public bool AsLabel { get; set; }

    public override VisualNode Render()
        => AsLabel ?
            Label($"{Title}:{State.Counter}")
            :
            Button($"{Title}:{State.Counter}")
                .OnClicked(() => SetState(s => s.Counter++));
}

public class TestKeyedInsertOrder
{
    private sealed class Fixture
    {
        private readonly ArrangedListPage _page;
        private readonly ITemplateHost _host;

        public Fixture(params VisualNode[] items)
        {
            _page = new ArrangedListPage { Items = () => items };
            _host = TemplateHost.Create(_page);
        }

        public MauiControls.VerticalStackLayout Container
            => _host.Find<MauiControls.VerticalStackLayout>("container");

        public void Render(params VisualNode[] items)
        {
            _page.Items = () => items;
            _page.Refresh.ShouldNotBeNull()();
        }

        public string[] Texts
            => Container.Children
                .Select(c => c switch
                {
                    MauiControls.Label label => label.Text,
                    MauiControls.Button button => button.Text,
                    _ => c.GetType().Name
                })
                .ToArray();

        public string Order => string.Concat(Texts);

        public Dictionary<string, object> Controls
            => Container.Children
                .Cast<MauiControls.Label>()
                .ToDictionary(l => l.Text, l => (object)l);
    }

    private static VisualNode[] KeyedLabels(string items)
        => items.Select(c => (VisualNode)new Label(c.ToString()).WithKey(c)).ToArray();

    private static VisualNode[] KeyedComponents(string items)
        => items.Select(c => (VisualNode)new CountedItem { Title = c.ToString() }.WithKey(c)).ToArray();

    /// <summary>Every ordered selection, of any length, of the given items.</summary>
    private static IEnumerable<string> Arrangements(string items)
    {
        yield return "";

        for (int i = 0; i < items.Length; i++)
        {
            foreach (var rest in Arrangements(items.Remove(i, 1)))
            {
                yield return items[i] + rest;
            }
        }
    }

    [TestCase("abc", "zabc", TestName = "Insert_AtTop")]
    [TestCase("abcd", "abzcd", TestName = "Insert_InTheMiddle")]
    [TestCase("abc", "abcz", TestName = "Insert_AtEnd")]
    [TestCase("abc", "yzabc", TestName = "Insert_TwoAtTop")]
    [TestCase("abc", "yabzc", TestName = "Insert_TwoApart")]
    [TestCase("abcd", "acd", TestName = "Remove_FromTheMiddle")]
    [TestCase("abcd", "zdcba", TestName = "Insert_AndReverse")]
    [TestCase("abcd", "dzba", TestName = "Insert_Remove_AndReorder")]
    public void Keyed_Change_ProducesCorrectNativeOrder(string before, string after)
    {
        var list = new Fixture(KeyedLabels(before));
        list.Order.ShouldBe(before);

        list.Render(KeyedLabels(after));

        list.Order.ShouldBe(after);
    }

    [Test]
    public void Keyed_AnyChange_KeepsOrderAndReusesControls()
    {
        // All the ways to remove, insert and reorder at once: from "abc" to every
        // arrangement of a, b, c and two new items.
        var arrangements = Arrangements("abcxy").ToArray();
        arrangements.Length.ShouldBe(326);

        foreach (var after in arrangements)
        {
            var list = new Fixture(KeyedLabels("abc"));
            var controlsBefore = list.Controls;

            list.Render(KeyedLabels(after));

            list.Order.ShouldBe(after, $"abc -> {after}");

            foreach (var (text, control) in list.Controls)
            {
                if (controlsBefore.TryGetValue(text, out var controlBefore))
                {
                    control.ShouldBeSameAs(controlBefore, $"abc -> {after}: '{text}' was recreated");
                }
            }

            // And back, so that the result is also a valid starting point.
            list.Render(KeyedLabels("abc"));

            list.Order.ShouldBe("abc", $"{after} -> abc");
        }
    }

    [Test]
    public void Keyed_Insert_KeepsStateWithItsComponent()
    {
        var list = new Fixture(KeyedComponents("abc"));

        ((MauiControls.Button)list.Container.Children[0]).SendClicked();
        ((MauiControls.Button)list.Container.Children[2]).SendClicked();
        ((MauiControls.Button)list.Container.Children[2]).SendClicked();
        list.Texts.ShouldBe(["a:1", "b:0", "c:2"]);

        list.Render(KeyedComponents("zabc"));
        list.Texts.ShouldBe(["z:0", "a:1", "b:0", "c:2"]);

        list.Render(KeyedComponents("cyaz"));
        list.Texts.ShouldBe(["c:2", "y:0", "a:1", "z:0"]);
    }

    [Test]
    public void Keyed_InsertAndRemove_DoNotMoveOtherControls()
    {
        // Taking a control out and back in makes it lose focus, so the ones that keep
        // their relative order must be left alone.
        var list = new Fixture(KeyedLabels("abcd"));
        var added = new List<string>();
        var removed = new List<string>();

        list.Container.ChildAdded += (_, e) => added.Add(((MauiControls.Label)e.Element).Text);
        list.Container.ChildRemoved += (_, e) => removed.Add(((MauiControls.Label)e.Element).Text);

        list.Render(KeyedLabels("zacyd"));

        list.Order.ShouldBe("zacyd");
        added.ShouldBe(["z", "y"]);
        removed.ShouldBe(["b"]);
    }

    [Test]
    public void PartiallyKeyed_InsertAndReorder_ProducesCorrectNativeOrder()
    {
        var list = new Fixture(new Label("header"), new Label("a").WithKey("a"), new Label("b").WithKey("b"), new Label("footer"));

        list.Render(new Label("header"), new Label("z").WithKey("z"), new Label("b").WithKey("b"), new Label("a").WithKey("a"), new Label("footer"));
        list.Texts.ShouldBe(["header", "z", "b", "a", "footer"]);

        list.Render(new Label("z").WithKey("z"), new Label("header"), new Label("a").WithKey("a"), new Label("new").WithKey("new"), new Label("footer"));
        list.Texts.ShouldBe(["z", "header", "a", "new", "footer"]);
    }

    [Test]
    public void Keyed_ReorderWithChildrenChangingControlType_ProducesCorrectNativeOrder()
    {
        // A child that keeps its key but not its type is unmounted and mounted again: during
        // the moves it takes no native position, just like an inserted one.
        var list = new Fixture(KeyedLabels("abc"));

        list.Render(new Label("c").WithKey('c'), new Button("a").WithKey('a'), new Label("b").WithKey('b'));

        list.Texts.ShouldBe(["c", "a", "b"]);
        list.Container.Children[1].ShouldBeOfType<MauiControls.Button>();
    }

    [Test]
    public void Keyed_ReorderWithComponentsChangingRootControl_ProducesCorrectNativeOrder()
    {
        // Same as above, but here the component survives and only its root is replaced.
        var list = new Fixture(KeyedComponents("abc"));

        list.Render(
            new CountedItem { Title = "c" }.WithKey('c'),
            new CountedItem { Title = "a", AsLabel = true }.WithKey('a'),
            new CountedItem { Title = "z" }.WithKey('z'),
            new CountedItem { Title = "b" }.WithKey('b'));

        list.Texts.ShouldBe(["c:0", "a:0", "z:0", "b:0"]);
        list.Container.Children[1].ShouldBeOfType<MauiControls.Label>();
    }

    [Test]
    public void Keyed_InsertAndReorder_WithTapGestureOnTheContainer_ProducesCorrectNativeOrder()
    {
        // Gesture recognizers are children of the node, but not of the native layout.
        VisualNode Page(string items)
            => new VStack { KeyedLabels(items) }.OnTapped(() => { });

        var list = new Fixture(Page("abc"));
        string InnerOrder() => string.Concat(
            ((MauiControls.VerticalStackLayout)list.Container.Children[0]).Children.Cast<MauiControls.Label>().Select(l => l.Text));

        list.Render(Page("zcab"));

        InnerOrder().ShouldBe("zcab");
    }
}
