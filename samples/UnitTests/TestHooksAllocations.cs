using System;
using MauiReactor;
using Shouldly;

namespace UnitTests;

class HookAllocationProbe : HookComponent
{
    private static readonly Func<Action> EffectWithCleanup = static () => static () => { };
    private static readonly Action Effect = static () => { };
    private static readonly Func<int> Factory = static () => 42;

    public int EffectRuns;

    public override VisualNode Render() => ContentPage();

    // Drives one render's worth of hook calls straight against the cell table, without the
    // reconciler, so the measurement covers the hooks and nothing else.
    public void RenderHooks(int a, string b)
    {
        State.BeginRender(HotReloadGeneration.Current);

        UseEffect(EffectWithCleanup, a);
        UseEffect(EffectWithCleanup, a, b);
        UseEffect(Effect, a);
        UseEffect(Effect, a, b);
        UseMemo(Factory, a);
        UseMemo(Factory, a, b);

        State.EndRender();

        if (State.HasPendingEffects())
        {
            EffectRuns++;
            State.FlushEffects();
        }
    }
}

public class TestHooksAllocations
{
    [Test]
    public void TypedDependencies_UnchangedRender_AllocatesNothing()
    {
        var probe = new HookAllocationProbe();
        const string b = "same";

        // First render creates the cells and runs the effects.
        probe.RenderHooks(1, b);
        probe.EffectRuns.ShouldBe(1);

        // Warm up: JIT, EqualityComparer<T>.Default, static delegate caches.
        for (var i = 0; i < 10; i++)
        {
            probe.RenderHooks(1, b);
        }

        var before = GC.GetAllocatedBytesForCurrentThread();

        for (var i = 0; i < 1_000; i++)
        {
            probe.RenderHooks(1, b);
        }

        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        // Before typed cells, each UseEffect/UseMemo call built an object[] and boxed the
        // int: 520 KB over these 1,000 renders (about 87 bytes per hook call).
        allocated.ShouldBe(0);
        probe.EffectRuns.ShouldBe(1);
    }

    [Test]
    public void TypedDependencies_StillDetectChanges()
    {
        var probe = new HookAllocationProbe();

        probe.RenderHooks(1, "x");
        probe.RenderHooks(1, "x");
        probe.EffectRuns.ShouldBe(1);

        probe.RenderHooks(2, "x");
        probe.EffectRuns.ShouldBe(2);

        // Second dependency only: the two-dependency hooks must notice.
        probe.RenderHooks(2, "y");
        probe.EffectRuns.ShouldBe(3);

        probe.RenderHooks(2, "y");
        probe.EffectRuns.ShouldBe(3);
    }
}
