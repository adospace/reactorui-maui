using System;
using System.Collections.Generic;
using MauiReactor;
using Shouldly;

namespace UnitTests;

// Custom hooks as a library would ship them: plain extension methods on Hooks, usable from
// any hook component without a shared base class.
static class SampleHooks
{
    public static (bool Value, Action Toggle) UseToggle(this Hooks hooks, bool initial = false)
    {
        var (value, update) = hooks.UseReducer(initial);
        return (value, () => update(v => !v));
    }

    // A custom hook built on another custom hook, with an effect whose cleanup must run when
    // the component that called it unmounts.
    public static int UseToggleCount(this Hooks hooks, bool value, List<string> log, string owner)
    {
        var count = hooks.UseRef(0);
        var previous = hooks.UseRef(value);

        if (previous.Current != value)
        {
            count.Current++;
            previous.Current = value;
        }

        hooks.UseEffect(() =>
        {
            log.Add($"{owner} subscribed");
            return () => log.Add($"{owner} unsubscribed");
        }, []);

        return count.Current;
    }
}

class ToggleCard : HookComponent
{
    public string Id { get; set; } = "";

    public List<string>? Log { get; set; }

    public override VisualNode Render()
    {
        var (on, toggle) = Hooks.UseToggle();
        var toggles = Hooks.UseToggleCount(on, Log!, Id);

        // Built-in shorthand and custom hooks share one cell table.
        var (label, _) = UseState($"card {Id}");

        return Button($"{label}: {(on ? "on" : "off")} ({toggles})")
            .AutomationId(Id)
            .OnClicked(toggle);
    }
}

class ToggleCardsState
{
    public bool ShowSecond { get; set; } = true;
}

class ToggleCards : Component<ToggleCardsState>
{
    public List<string>? Log { get; set; }

    public override VisualNode Render()
        => ContentPage(
            VStack(
                Button("hide")
                    .AutomationId("hide")
                    .OnClicked(() => SetState(s => s.ShowSecond = false)),

                new ToggleCard { Id = "first", Log = Log },
                State.ShowSecond ? new ToggleCard { Id = "second", Log = Log } : null
            )
        );
}

class EscapedHooksProbe : HookComponent
{
    public static Hooks Captured;

    public override VisualNode Render()
    {
        Captured = Hooks;
        UseState(0);

        return ContentPage();
    }
}

public class TestCustomHooks
{
    private static string Text(ITemplateHost host, string id)
        => host.Find<MauiControls.Button>(id).Text;

    [Test]
    public void ExtensionHooks_KeepSeparateStatePerComponent()
    {
        var log = new List<string>();
        var host = TemplateHost.Create(new ToggleCards { Log = log });

        Text(host, "first").ShouldBe("card first: off (0)");
        Text(host, "second").ShouldBe("card second: off (0)");

        host.Find<MauiControls.Button>("first").SendClicked();
        host.Find<MauiControls.Button>("first").SendClicked();
        host.Find<MauiControls.Button>("second").SendClicked();

        Text(host, "first").ShouldBe("card first: off (2)");
        Text(host, "second").ShouldBe("card second: on (1)");
    }

    [Test]
    public void ExtensionHookEffects_CleanUpOnUnmount()
    {
        var log = new List<string>();
        var host = TemplateHost.Create(new ToggleCards { Log = log });

        log.ShouldBe(["first subscribed", "second subscribed"]);

        host.Find<MauiControls.Button>("hide").SendClicked();

        log.ShouldBe(["first subscribed", "second subscribed", "second unsubscribed"]);
    }

    [Test]
    public void HooksCalledOutsideRender_Throw()
    {
        TemplateHost.Create(new EscapedHooksProbe());

        Should.Throw<InvalidOperationException>(() => EscapedHooksProbe.Captured.UseState(1))
            .Message.ShouldContain("only be called while the component renders");
    }
}
