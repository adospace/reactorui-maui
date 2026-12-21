using System;
using System.Collections.Generic;
using MauiReactor;
using Shouldly;

namespace UnitTests;

// An effect that reads the native tree: it must see what this render produced.
class CommitProbe : HookComponent
{
    public static ITemplateHost? Host;
    public static readonly List<string?> SeenTexts = [];

    public override VisualNode Render()
    {
        var (count, setCount) = UseState(0);

        UseEffect(() => SeenTexts.Add(Host?.FindOptional<MauiControls.Button>("commit")?.Text), count);

        return ContentPage(
            Button($"count {count}")
                .AutomationId("commit")
                .OnClicked(() => setCount(count + 1))
        );
    }
}

class OrderProbeChild : HookComponent
{
    public string Name { get; set; } = "";

    public List<string>? Log { get; set; }

    public OrderProbeChild? Inner { get; set; }

    public override VisualNode Render()
    {
        var log = Log!;
        var name = Name;

        UseEffect(() => log.Add(name), []);

        return VStack(
            Label(name),
            Inner
        );
    }
}

class OrderProbeRoot : HookComponent
{
    public List<string>? Log { get; set; }

    public override VisualNode Render()
    {
        var log = Log!;

        UseEffect(() => log.Add("root"), []);

        return ContentPage(
            VStack(
                new OrderProbeChild
                {
                    Name = "a",
                    Log = log,
                    Inner = new OrderProbeChild { Name = "a.1", Log = log },
                },
                new OrderProbeChild { Name = "b", Log = log }
            )
        );
    }
}

// An effect that sets state starts another layout pass from inside the flush.
class ReentrantProbe : HookComponent
{
    public List<string>? Log { get; set; }

    public override VisualNode Render()
    {
        var (loaded, setLoaded) = UseState(false);
        var (count, setCount) = UseState(0);
        var log = Log!;

        UseEffect(() =>
        {
            log.Add($"mount loaded={loaded}");
            setLoaded(true);
        }, []);

        UseEffect(() => log.Add($"count {count} loaded={loaded}"), count, loaded);

        return ContentPage(
            Button(loaded ? $"loaded {count}" : "loading")
                .AutomationId("reentrant")
                .OnClicked(() => setCount(count + 1))
        );
    }
}

class FailingEffectChild : HookComponent
{
    public bool Fail { get; set; }

    public List<string>? Log { get; set; }

    public override VisualNode Render()
    {
        var fail = Fail;
        var log = Log!;

        UseEffect(() =>
        {
            if (fail)
            {
                throw new InvalidOperationException("child effect failed");
            }

            log.Add("healthy effect ran");
        }, []);

        return Label(fail ? "failing" : "healthy");
    }
}

public class TestHooksEffectCommit
{
    [SetUp]
    public void Reset()
    {
        CommitProbe.Host = null;
        CommitProbe.SeenTexts.Clear();
    }

    [Test]
    public void Effect_ObservesTheTreeItsRenderCommitted()
    {
        var page = new CommitProbe();
        var host = TemplateHost.Create(page);
        CommitProbe.Host = host;

        host.Find<MauiControls.Button>("commit").SendClicked();
        host.Find<MauiControls.Button>("commit").SendClicked();

        // The mount effect ran before Host was assigned; each later effect must read the
        // text its own render produced, not the previous one.
        CommitProbe.SeenTexts.ShouldBe([null, "count 1", "count 2"]);
    }

    [Test]
    public void ChildEffects_RunBeforeParentEffects()
    {
        var log = new List<string>();

        TemplateHost.Create(new OrderProbeRoot { Log = log });

        log.ShouldBe(["a.1", "a", "b", "root"]);
    }

    [Test]
    public void SettingStateFromAnEffect_RendersAgainAndKeepsFlushing()
    {
        var log = new List<string>();
        var host = TemplateHost.Create(new ReentrantProbe { Log = log });

        host.Find<MauiControls.Button>("reentrant").Text.ShouldBe("loaded 0");

        host.Find<MauiControls.Button>("reentrant").SendClicked();

        host.Find<MauiControls.Button>("reentrant").Text.ShouldBe("loaded 1");
        log.ShouldBe([
            "mount loaded=False",
            "count 0 loaded=False",
            "count 0 loaded=True",
            "count 1 loaded=True",
        ]);
    }

    [Test]
    public void AFailingEffect_DoesNotStopOtherComponentsEffects()
    {
        var log = new List<string>();
        var reported = new List<Exception>();
        var previousHandler = ReactorApplicationHost.UnhandledException;
        ReactorApplicationHost.UnhandledException = e => reported.Add((Exception)e.ExceptionObject);

        try
        {
            TemplateHost.Create(new ContentPage
            {
                new VStack
                {
                    new FailingEffectChild { Fail = true, Log = log },
                    new FailingEffectChild { Fail = false, Log = log },
                }
            });

            log.ShouldBe(["healthy effect ran"]);
            reported.ShouldHaveSingleItem().Message.ShouldBe("child effect failed");
        }
        finally
        {
            ReactorApplicationHost.UnhandledException = previousHandler;
        }
    }
}
