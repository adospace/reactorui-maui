using System;
using System.Collections.Generic;
using MauiReactor;
using Shouldly;

namespace UnitTests;

enum EffectDepsMode
{
    Omitted,
    Empty,
    Null,
    Counter,
}

class EffectProbe : HookComponent
{
    public EffectDepsMode Mode { get; set; }

    public List<string>? Log { get; set; }

    public override VisualNode Render()
    {
        var (count, setCount) = UseState(0);
        var log = Log!;

        Func<Action> effect = () =>
        {
            log.Add($"run {count}");
            return () => log.Add($"cleanup {count}");
        };

        switch (Mode)
        {
            case EffectDepsMode.Omitted:
                UseEffect(effect);
                break;
            case EffectDepsMode.Empty:
                UseEffect(effect, []);
                break;
            case EffectDepsMode.Null:
                UseEffect(effect, null);
                break;
            case EffectDepsMode.Counter:
                UseEffect(effect, count / 2);
                break;
        }

        return VStack(
            Button($"{count}")
                .AutomationId("increment")
                .OnClicked(() => setCount(count + 1))
        );
    }
}

class ActionEffectProbe : HookComponent
{
    public List<string>? Log { get; set; }

    public override VisualNode Render()
    {
        var (count, setCount) = UseState(0);
        var log = Log!;

        // Action overload with no dependencies: must also run after every render.
        UseEffect(() => log.Add($"run {count}"));

        return ContentPage(
            Button($"{count}")
                .AutomationId("increment")
                .OnClicked(() => setCount(count + 1))
        );
    }
}

class EffectProbeHostState
{
    public bool ShowChild { get; set; } = true;
}

class EffectProbeHost : Component<EffectProbeHostState>
{
    public EffectDepsMode Mode { get; set; }

    public List<string>? Log { get; set; }

    public override VisualNode Render()
        => ContentPage(
            VStack(
                Button("toggle")
                    .AutomationId("toggle")
                    .OnClicked(() => SetState(s => s.ShowChild = !s.ShowChild)),

                State.ShowChild ? new EffectProbe { Mode = Mode, Log = Log } : null
            )
        );
}

public class TestHooksEffects
{
    private static (ITemplateHost Host, List<string> Log) Mount(EffectDepsMode mode)
    {
        var log = new List<string>();
        var host = TemplateHost.Create(new EffectProbeHost { Mode = mode, Log = log });
        return (host, log);
    }

    private static void Increment(ITemplateHost host)
        => host.Find<MauiControls.Button>("increment").SendClicked();

    private static void Unmount(ITemplateHost host)
        => host.Find<MauiControls.Button>("toggle").SendClicked();

    [Test]
    public void OmittedDependencies_RunAfterEveryRender()
    {
        var (host, log) = Mount(EffectDepsMode.Omitted);

        Increment(host);
        Increment(host);
        Unmount(host);

        // Each render cleans up the previous run before the next one, like React's
        // useEffect(fn) with no dependency array.
        log.ShouldBe([
            "run 0",
            "cleanup 0", "run 1",
            "cleanup 1", "run 2",
            "cleanup 2",
        ]);
    }

    [Test]
    public void EmptyDependencies_RunOnceOnMount()
    {
        var (host, log) = Mount(EffectDepsMode.Empty);

        Increment(host);
        Increment(host);

        log.ShouldBe(["run 0"]);

        Unmount(host);

        log.ShouldBe(["run 0", "cleanup 0"]);
    }

    [Test]
    public void NullDependencies_RunAfterEveryRender()
    {
        var (host, log) = Mount(EffectDepsMode.Null);

        Increment(host);
        Increment(host);
        Unmount(host);

        log.ShouldBe([
            "run 0",
            "cleanup 0", "run 1",
            "cleanup 1", "run 2",
            "cleanup 2",
        ]);
    }

    [Test]
    public void Dependencies_RunOnlyWhenTheyChange()
    {
        var (host, log) = Mount(EffectDepsMode.Counter);

        // The dependency is count / 2: 0, 0, 1, 1, 2.
        Increment(host);
        Increment(host);
        Increment(host);
        Increment(host);

        log.ShouldBe([
            "run 0",
            "cleanup 0", "run 2",
            "cleanup 2", "run 4",
        ]);
    }

    [Test]
    public void OmittedDependencies_ActionOverload_RunsAfterEveryRender()
    {
        var log = new List<string>();
        var host = TemplateHost.Create(new ActionEffectProbe { Log = log });

        Increment(host);
        Increment(host);

        log.ShouldBe(["run 0", "run 1", "run 2"]);
    }
}
