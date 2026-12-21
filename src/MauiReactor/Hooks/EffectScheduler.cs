using System.Runtime.ExceptionServices;

namespace MauiReactor;

/// <summary>
/// Runs hook effects once the layout pass that rendered them has committed.
/// <para>
/// A component renders lazily, when its children are first read during a layout pass, and
/// its subtree is mounted and updated later in that same pass. Effects must see that
/// committed tree, so <see cref="HookComponent"/> schedules its table here instead of
/// flushing after <c>Render()</c> returns. <see cref="VisualNode.Layout"/> brackets every
/// pass with <see cref="EnterLayout"/> / <see cref="ExitLayout"/>, and the outermost exit
/// flushes everything the pass scheduled. Every entry point - page, application, template
/// and component hosts, item templates, Shell - goes through <c>Layout</c>, so none of them
/// needs to know about effects.
/// </para>
/// <para>
/// State is per thread: a layout pass runs on the UI thread of its window.
/// </para>
/// </summary>
internal static class EffectScheduler
{
    [ThreadStatic]
    private static int _layoutDepth;

    [ThreadStatic]
    private static List<ScheduledEffects>? _queue;

    [ThreadStatic]
    private static Stack<ScheduledEffects>? _flushStack;

    [ThreadStatic]
    private static bool _flushing;

    [ThreadStatic]
    private static List<Action>? _afterFlush;

    private readonly record struct ScheduledEffects(HookSlots Slots, int TreeDepth);

    internal static void EnterLayout() => _layoutDepth++;

    /// <param name="completed">
    /// False when the pass is unwinding with an exception. Its effects are not run - the tree
    /// they would observe never committed - but they stay pending in their tables, so the
    /// next render of each component schedules them again.
    /// </param>
    internal static void ExitLayout(bool completed)
    {
        if (--_layoutDepth > 0)
        {
            return;
        }

        var queue = _queue;

        if (queue == null || queue.Count == 0)
        {
            return;
        }

        // An effect that sets state can start a new layout pass synchronously (the template
        // host does when there is no dispatcher). Detach the queue first so that pass collects
        // and flushes its own effects instead of appending to the list being walked.
        _queue = null;

        try
        {
            if (completed)
            {
                _flushing = true;

                try
                {
                    Flush(queue);
                }
                finally
                {
                    _flushing = false;
                }
            }
        }
        finally
        {
            queue.Clear();
            _queue ??= queue;

            RunDeferred();
        }
    }

    /// <summary>
    /// Defers <paramref name="action"/> until the effect flush in progress, if any, finishes.
    /// A host that lays out synchronously uses this so that state set inside an effect
    /// re-renders after every effect of the current pass has run, rather than in the middle
    /// of the flush - which would replace effects that have not run yet. Returns false when
    /// no flush is in progress.
    /// </summary>
    internal static bool TryDeferUntilFlushed(Action action)
    {
        if (!_flushing)
        {
            return false;
        }

        (_afterFlush ??= []).Add(action);
        return true;
    }

    private static void RunDeferred()
    {
        var actions = _afterFlush;

        if (actions == null)
        {
            return;
        }

        _afterFlush = null;

        foreach (var action in actions)
        {
            action();
        }
    }

    /// <summary>
    /// Queues a table whose render left effects pending. <paramref name="treeDepth"/> is the
    /// component's distance from the root, used to run child effects before their parents'.
    /// </summary>
    internal static void Schedule(HookSlots slots, int treeDepth)
    {
        if (_layoutDepth > 0)
        {
            (_queue ??= []).Add(new ScheduledEffects(slots, treeDepth));
            return;
        }

        // Rendered outside any layout pass, so there is no commit to wait for. Fall back to
        // running after the current dispatcher work item, or right away without one.
        var dispatcher = Microsoft.Maui.Controls.Application.Current?.Dispatcher;

        if (dispatcher == null)
        {
            slots.FlushEffects();
        }
        else
        {
            dispatcher.Dispatch(slots.FlushEffects);
        }
    }

    // Tables are queued in render order, and a component always renders before its
    // descendants, so the queue is a pre-order walk of the components that have effects.
    // Popping a stack whenever the depth stops increasing turns that into a post-order walk:
    // every component's effects run after its descendants', as in React.
    private static void Flush(List<ScheduledEffects> queue)
    {
        var stack = _flushStack ??= new Stack<ScheduledEffects>();
        stack.Clear();

        ExceptionDispatchInfo? firstFailure = null;

        foreach (var item in queue)
        {
            while (stack.Count > 0 && stack.Peek().TreeDepth >= item.TreeDepth)
            {
                FlushOne(stack.Pop().Slots, ref firstFailure);
            }

            stack.Push(item);
        }

        while (stack.Count > 0)
        {
            FlushOne(stack.Pop().Slots, ref firstFailure);
        }

        // One component's failing effect must not stop the others, which is what running
        // each component's flush separately used to guarantee. The first failure propagates
        // to the host, which reports it; any further ones are reported here.
        firstFailure?.Throw();
    }

    private static void FlushOne(HookSlots slots, ref ExceptionDispatchInfo? firstFailure)
    {
        try
        {
            slots.FlushEffects();
        }
        catch (Exception ex)
        {
            if (firstFailure == null)
            {
                firstFailure = ExceptionDispatchInfo.Capture(ex);
            }
            else
            {
                ReactorApplicationHost.FireUnhandledExceptionEvent(ex);
            }
        }
    }
}
