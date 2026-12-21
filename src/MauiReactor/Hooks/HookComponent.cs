namespace MauiReactor;

/// <summary>
/// Base class for components that declare state with hooks instead of a state class.
/// <para>
/// Additive: <c>Component</c> and <c>Component&lt;S&gt;</c> are untouched and both models
/// coexist freely as parent and child at any depth.
/// </para>
/// <para>
/// Signatures deliberately mirror Microsoft.UI.Reactor so the same mental model - and the
/// same samples and docs - work on WinUI and on MAUI. The implementation underneath differs:
/// their components are long-lived and the reconciler owns the RenderContext, while
/// MauiReactor recreates components every render, so the cell table rides the
/// <c>Component&lt;S&gt;</c> state-transfer channel instead.
/// </para>
/// </summary>
public abstract class HookComponent : Component<HookSlots>
{
    internal override void OnBeforeRender()
    {
        State.BeginRender(HotReloadGeneration.Current);
    }

    internal override void OnAfterRender()
    {
        State.EndRender();

        if (!State.HasPendingEffects())
        {
            return;
        }

        // Effects must observe a committed tree, so flush after the current layout
        // cycle rather than inline. See SPIKE.md - the real fix is a post-Layout hook.
        var slots = State;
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

    protected override void OnWillUnmount()
    {
        State.RunCleanups();

        base.OnWillUnmount();
    }

    // ── State ────────────────────────────────────────────────────────────────

    /// <summary>Declares a state cell. The setter replaces the value and re-renders.</summary>
    protected (T Value, Action<T> Set) UseState<T>(T initialValue)
    {
        var cell = State.Next(() => new ValueCell<T> { Value = initialValue });

        return (cell.Value, newValue => SetState(_ => cell.Value = newValue));
    }

    /// <summary>
    /// Like <see cref="UseState"/>, but the setter takes a transform of the previous value.
    /// Use this whenever the next value depends on the current one - a timer, an
    /// increment, anything captured in a closure that outlives the render.
    /// </summary>
    protected (T Value, Action<Func<T, T>> Update) UseReducer<T>(T initialValue)
    {
        var cell = State.Next(() => new ValueCell<T> { Value = initialValue });

        return (cell.Value, update => SetState(_ => cell.Value = update(cell.Value)));
    }

    /// <summary>Mutable storage that survives renders and never triggers one.</summary>
    protected Ref<T> UseRef<T>(T initialValue = default!)
        => State.Next(() => new RefCell<T> { Ref = new Ref<T>(initialValue) }).Ref;

    // ── Effects ──────────────────────────────────────────────────────────────

    /// <summary>
    /// Runs after every render. Return an action to clean up: it runs before the next
    /// render's effect and on unmount.
    /// <para>
    /// Mirrors React's <c>useEffect(fn)</c> with no dependency array. To run once on
    /// mount, pass an empty list instead: <c>UseEffect(() =&gt; ..., [])</c>.
    /// </para>
    /// </summary>
    protected void UseEffect(Func<Action> effectWithCleanup)
        => UseEffect(effectWithCleanup, dependencies: null);

    /// <inheritdoc cref="UseEffect(Func{Action})"/>
    protected void UseEffect(Action effect)
        => UseEffect(effect, dependencies: null);

    /// <summary>
    /// Runs after render when any dependency changed. Return an action to clean up.
    /// <para>
    /// An empty list (<c>[]</c>) runs the effect once on mount and cleans up on unmount.
    /// <see langword="null"/> runs it after every render, the same as omitting the
    /// dependencies.
    /// </para>
    /// </summary>
    protected void UseEffect(Func<Action> effectWithCleanup, params object?[]? dependencies)
    {
        var cell = State.Next(static () => new EffectCell());

        if (DepsUnchanged(cell.Deps, dependencies))
        {
            return;
        }

        cell.Deps = dependencies;
        cell.Pending = effectWithCleanup;
    }

    /// <inheritdoc cref="UseEffect(Func{Action}, object[])"/>
    protected void UseEffect(Action effect, params object?[]? dependencies)
    {
        var cell = State.Next(static () => new EffectCell());

        if (DepsUnchanged(cell.Deps, dependencies))
        {
            return;
        }

        cell.Deps = dependencies;
        cell.Pending = WithoutCleanup(effect);
    }

    // Typed arities: the dependencies live in fields of a typed cell and are compared with
    // EqualityComparer<T>.Default, so a render whose dependencies are unchanged allocates
    // nothing - no array, no boxing, no wrapper delegate.

    /// <inheritdoc cref="UseEffect(Func{Action}, object[])"/>
    protected void UseEffect<T1>(Func<Action> effectWithCleanup, T1 d1)
    {
        var cell = State.Next(static () => new EffectCell<T1>());

        if (cell.HasDeps && EqualityComparer<T1>.Default.Equals(cell.D1, d1))
        {
            return;
        }

        (cell.D1, cell.HasDeps) = (d1, true);
        cell.Pending = effectWithCleanup;
    }

    /// <inheritdoc cref="UseEffect(Func{Action}, object[])"/>
    protected void UseEffect<T1, T2>(Func<Action> effectWithCleanup, T1 d1, T2 d2)
    {
        var cell = State.Next(static () => new EffectCell<T1, T2>());

        if (cell.HasDeps
            && EqualityComparer<T1>.Default.Equals(cell.D1, d1)
            && EqualityComparer<T2>.Default.Equals(cell.D2, d2))
        {
            return;
        }

        (cell.D1, cell.D2, cell.HasDeps) = (d1, d2, true);
        cell.Pending = effectWithCleanup;
    }

    /// <inheritdoc cref="UseEffect(Func{Action}, object[])"/>
    protected void UseEffect<T1>(Action effect, T1 d1)
    {
        var cell = State.Next(static () => new EffectCell<T1>());

        if (cell.HasDeps && EqualityComparer<T1>.Default.Equals(cell.D1, d1))
        {
            return;
        }

        (cell.D1, cell.HasDeps) = (d1, true);
        cell.Pending = WithoutCleanup(effect);
    }

    /// <inheritdoc cref="UseEffect(Func{Action}, object[])"/>
    protected void UseEffect<T1, T2>(Action effect, T1 d1, T2 d2)
    {
        var cell = State.Next(static () => new EffectCell<T1, T2>());

        if (cell.HasDeps
            && EqualityComparer<T1>.Default.Equals(cell.D1, d1)
            && EqualityComparer<T2>.Default.Equals(cell.D2, d2))
        {
            return;
        }

        (cell.D1, cell.D2, cell.HasDeps) = (d1, d2, true);
        cell.Pending = WithoutCleanup(effect);
    }

    // Only called once an effect is due to run, so the closure is never allocated on a
    // render that skips the effect.
    private static Func<Action> WithoutCleanup(Action effect)
        => () => { effect(); return NoCleanup; };

    private static readonly Action NoCleanup = static () => { };

    // ── Memo ─────────────────────────────────────────────────────────────────

    /// <summary>Caches a computed value until a dependency changes.</summary>
    protected T UseMemo<T>(Func<T> factory, params object?[] dependencies)
    {
        var cell = State.Next(static () => new MemoCell<T>());

        if (!DepsUnchanged(cell.Deps, dependencies))
        {
            cell.Deps = dependencies;
            cell.Value = factory();
        }

        return cell.Value;
    }

    /// <inheritdoc cref="UseMemo{T}(Func{T}, object[])"/>
    protected T UseMemo<T, T1>(Func<T> factory, T1 d1)
    {
        var cell = State.Next(static () => new MemoCell<T, T1>());

        if (!cell.HasDeps || !EqualityComparer<T1>.Default.Equals(cell.D1, d1))
        {
            (cell.D1, cell.HasDeps) = (d1, true);
            cell.Value = factory();
        }

        return cell.Value;
    }

    /// <inheritdoc cref="UseMemo{T}(Func{T}, object[])"/>
    protected T UseMemo<T, T1, T2>(Func<T> factory, T1 d1, T2 d2)
    {
        var cell = State.Next(static () => new MemoCell<T, T1, T2>());

        if (!cell.HasDeps
            || !EqualityComparer<T1>.Default.Equals(cell.D1, d1)
            || !EqualityComparer<T2>.Default.Equals(cell.D2, d2))
        {
            (cell.D1, cell.D2, cell.HasDeps) = (d1, d2, true);
            cell.Value = factory();
        }

        return cell.Value;
    }

    // Null on either side means "always changed": null previous is the first render or a
    // hot reload, null next is an effect that runs after every render.
    private static bool DepsUnchanged(object?[]? previous, object?[]? next)
    {
        if (previous == null || next == null || previous.Length != next.Length)
        {
            return false;
        }

        for (var i = 0; i < next.Length; i++)
        {
            if (!Equals(previous[i], next[i]))
            {
                return false;
            }
        }

        return true;
    }
}
