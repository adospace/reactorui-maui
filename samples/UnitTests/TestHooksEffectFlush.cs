using System;
using System.Collections.Generic;
using MauiReactor;
using Shouldly;

namespace UnitTests;

class EffectFlushProbe : HookComponent
{
    public List<string>? Log { get; set; }

    public bool ThrowFromFirstBodyAfterMount { get; set; }

    public override VisualNode Render()
    {
        var (count, setCount) = UseState(0);
        var log = Log!;
        var throwFromFirstBody = ThrowFromFirstBodyAfterMount && count > 0;

        UseEffect(() =>
        {
            if (throwFromFirstBody)
            {
                throw new InvalidOperationException("simulated effect failure");
            }

            log.Add($"run A{count}");
            return () => log.Add($"cleanup A{count}");
        }, count);

        UseEffect(() =>
        {
            log.Add($"run B{count}");
            return () => log.Add($"cleanup B{count}");
        }, count);

        return VStack(
            Button($"{count}")
                .AutomationId("increment")
                .OnClicked(() => setCount(count + 1))
        );
    }
}

class EffectFlushHostState
{
    public bool ShowChild { get; set; } = true;
}

class EffectFlushHost : Component<EffectFlushHostState>
{
    public List<string>? Log { get; set; }

    public bool ThrowFromFirstBodyAfterMount { get; set; }

    public override VisualNode Render()
        => ContentPage(
            VStack(
                Button("toggle")
                    .AutomationId("toggle")
                    .OnClicked(() => SetState(s => s.ShowChild = !s.ShowChild)),

                State.ShowChild
                    ? new EffectFlushProbe { Log = Log, ThrowFromFirstBodyAfterMount = ThrowFromFirstBodyAfterMount }
                    : null
            )
        );
}

public class TestHooksEffectFlush
{
    private static void Increment(ITemplateHost host)
        => host.Find<MauiControls.Button>("increment").SendClicked();

    private static void Unmount(ITemplateHost host)
        => host.Find<MauiControls.Button>("toggle").SendClicked();

    [Test]
    public void MultipleEffects_RunAllCleanupsBeforeAnyBody()
    {
        var log = new List<string>();
        var host = TemplateHost.Create(new EffectFlushHost { Log = log });

        log.ShouldBe(["run A0", "run B0"]);

        Increment(host);

        log.ShouldBe([
            "run A0", "run B0",
            "cleanup A0", "cleanup B0", "run A1", "run B1",
        ]);
    }

    [Test]
    public void ThrowingEffectBody_DoesNotRunPreviousCleanupTwice()
    {
        var log = new List<string>();
        var host = TemplateHost.Create(new EffectFlushHost { Log = log, ThrowFromFirstBodyAfterMount = true });

        log.ShouldBe(["run A0", "run B0"]);

        // The host catches layout exceptions and reports them here rather than rethrowing.
        var reported = new List<Exception>();
        var previousHandler = ReactorApplicationHost.UnhandledException;
        ReactorApplicationHost.UnhandledException = e => reported.Add((Exception)e.ExceptionObject);

        try
        {
            Increment(host);

            reported.ShouldHaveSingleItem().Message.ShouldBe("simulated effect failure");
            log.ShouldBe(["run A0", "run B0", "cleanup A0", "cleanup B0"]);

            // Unmounting must not call the cleanups that already ran before the failure.
            Unmount(host);

            log.ShouldBe(["run A0", "run B0", "cleanup A0", "cleanup B0"]);
        }
        finally
        {
            ReactorApplicationHost.UnhandledException = previousHandler;
        }
    }
}
