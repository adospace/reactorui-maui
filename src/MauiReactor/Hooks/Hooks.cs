namespace MauiReactor;

/// <summary>
/// The hooks of the <see cref="HookComponent"/> that is rendering. Every hook a component
/// can call as a protected method is also available here, which is what makes custom hooks
/// reusable: write one as an extension method on <see cref="Hooks"/> and call it from any
/// hook component through its <see cref="HookComponent.Hooks"/> property.
/// <code>
/// public static class MyHooks
/// {
///     public static (bool Value, Action Toggle) UseToggle(this Hooks hooks, bool initial = false)
///     {
///         var (value, update) = hooks.UseReducer(initial);
///         return (value, () =&gt; update(v =&gt; !v));
///     }
/// }
///
/// // In Render():
/// var (expanded, toggle) = Hooks.UseToggle();
/// </code>
/// <para>
/// Custom hooks follow the same rules as the built-in ones: name them <c>Use*</c>, and call
/// them unconditionally from <c>Render()</c> or from another hook. The hook analyzer treats
/// any <c>Use*</c> method that takes <see cref="Hooks"/> as its first parameter as a hook.
/// </para>
/// <para>
/// A <see cref="Hooks"/> value is only valid while its component renders. Calling a hook on
/// one captured in a callback throws.
/// </para>
/// </summary>
public readonly struct Hooks
{
    private readonly HookComponent _component;

    internal Hooks(HookComponent component) => _component = component;

    private HookSlots Slots => _component.State;

    // ── State ────────────────────────────────────────────────────────────────

    /// <summary>Declares a state cell. The setter replaces the value and re-renders.</summary>
    public (T Value, Action<T> Set) UseState<T>(T initialValue)
    {
        var cell = Slots.Next(() => new ValueCell<T> { Value = initialValue });
        var component = _component;

        return (cell.Value, newValue => component.SetHookState(_ => cell.Value = newValue));
    }

    /// <summary>
    /// Like <see cref="UseState"/>, but the setter takes a transform of the previous value.
    /// Use this whenever the next value depends on the current one - a timer, an
    /// increment, anything captured in a closure that outlives the render.
    /// </summary>
    public (T Value, Action<Func<T, T>> Update) UseReducer<T>(T initialValue)
    {
        var cell = Slots.Next(() => new ValueCell<T> { Value = initialValue });
        var component = _component;

        return (cell.Value, update => component.SetHookState(_ => cell.Value = update(cell.Value)));
    }

    /// <summary>Mutable storage that survives renders and never triggers one.</summary>
    public Ref<T> UseRef<T>(T initialValue = default!)
        => Slots.Next(() => new RefCell<T> { Ref = new Ref<T>(initialValue) }).Ref;

    // ── Effects ──────────────────────────────────────────────────────────────

    /// <summary>
    /// Runs after every render. Return an action to clean up: it runs before the next
    /// render's effect and on unmount.
    /// <para>
    /// Mirrors React's <c>useEffect(fn)</c> with no dependency array. To run once on
    /// mount, pass an empty list instead: <c>UseEffect(() =&gt; ..., [])</c>.
    /// </para>
    /// </summary>
    public void UseEffect(Func<Action> effectWithCleanup)
        => UseEffect(effectWithCleanup, dependencies: null);

    /// <inheritdoc cref="UseEffect(Func{Action})"/>
    public void UseEffect(Action effect)
        => UseEffect(effect, dependencies: null);

    /// <summary>
    /// Runs after render when any dependency changed. Return an action to clean up.
    /// <para>
    /// An empty list (<c>[]</c>) runs the effect once on mount and cleans up on unmount.
    /// <see langword="null"/> runs it after every render, the same as omitting the
    /// dependencies.
    /// </para>
    /// </summary>
    public void UseEffect(Func<Action> effectWithCleanup, params object?[]? dependencies)
    {
        var cell = Slots.Next(static () => new EffectCell());

        if (DepsUnchanged(cell.Deps, dependencies))
        {
            return;
        }

        cell.Deps = dependencies;
        cell.Pending = effectWithCleanup;
    }

    /// <inheritdoc cref="UseEffect(Func{Action}, object[])"/>
    public void UseEffect(Action effect, params object?[]? dependencies)
    {
        var cell = Slots.Next(static () => new EffectCell());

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
    public void UseEffect<T1>(Func<Action> effectWithCleanup, T1 d1)
    {
        var cell = Slots.Next(static () => new EffectCell<T1>());

        if (cell.HasDeps && EqualityComparer<T1>.Default.Equals(cell.D1, d1))
        {
            return;
        }

        (cell.D1, cell.HasDeps) = (d1, true);
        cell.Pending = effectWithCleanup;
    }

    /// <inheritdoc cref="UseEffect(Func{Action}, object[])"/>
    public void UseEffect<T1, T2>(Func<Action> effectWithCleanup, T1 d1, T2 d2)
    {
        var cell = Slots.Next(static () => new EffectCell<T1, T2>());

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
    public void UseEffect<T1>(Action effect, T1 d1)
    {
        var cell = Slots.Next(static () => new EffectCell<T1>());

        if (cell.HasDeps && EqualityComparer<T1>.Default.Equals(cell.D1, d1))
        {
            return;
        }

        (cell.D1, cell.HasDeps) = (d1, true);
        cell.Pending = WithoutCleanup(effect);
    }

    /// <inheritdoc cref="UseEffect(Func{Action}, object[])"/>
    public void UseEffect<T1, T2>(Action effect, T1 d1, T2 d2)
    {
        var cell = Slots.Next(static () => new EffectCell<T1, T2>());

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
    public T UseMemo<T>(Func<T> factory, params object?[] dependencies)
    {
        var cell = Slots.Next(static () => new MemoCell<T>());

        if (!DepsUnchanged(cell.Deps, dependencies))
        {
            cell.Deps = dependencies;
            cell.Value = factory();
        }

        return cell.Value;
    }

    /// <inheritdoc cref="UseMemo{T}(Func{T}, object[])"/>
    public T UseMemo<T, T1>(Func<T> factory, T1 d1)
    {
        var cell = Slots.Next(static () => new MemoCell<T, T1>());

        if (!cell.HasDeps || !EqualityComparer<T1>.Default.Equals(cell.D1, d1))
        {
            (cell.D1, cell.HasDeps) = (d1, true);
            cell.Value = factory();
        }

        return cell.Value;
    }

    /// <inheritdoc cref="UseMemo{T}(Func{T}, object[])"/>
    public T UseMemo<T, T1, T2>(Func<T> factory, T1 d1, T2 d2)
    {
        var cell = Slots.Next(static () => new MemoCell<T, T1, T2>());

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
