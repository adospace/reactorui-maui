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

        // Effects must observe the committed tree: run them when the layout pass that is
        // rendering this component returns, children before parents.
        EffectScheduler.Schedule(State, TreeDepth());
    }

    private int TreeDepth()
    {
        var depth = 0;

        for (var node = Parent; node != null; node = node.Parent)
        {
            depth++;
        }

        return depth;
    }

    protected override void OnWillUnmount()
    {
        State.RunCleanups();

        base.OnWillUnmount();
    }

    /// <summary>
    /// The hooks of this render, for calling custom hooks written as extension methods on
    /// <see cref="MauiReactor.Hooks"/>: <c>Hooks.UseToggle()</c>. The protected <c>Use*</c>
    /// methods below are shorthands for the built-in ones.
    /// </summary>
    protected Hooks Hooks => new(this);

    // Lets Hooks re-render through SetState, which is protected and virtual: an override on
    // a user's component still runs.
    internal void SetHookState(Action<HookSlots> action) => SetState(action);

    // ── Built-in hooks ───────────────────────────────────────────────────────
    // Shorthands for the same methods on Hooks, which holds the implementation.

    /// <inheritdoc cref="Hooks.UseState{T}(T)"/>
    protected (T Value, Action<T> Set) UseState<T>(T initialValue)
        => Hooks.UseState(initialValue);

    /// <inheritdoc cref="Hooks.UseReducer{T}(T)"/>
    protected (T Value, Action<Func<T, T>> Update) UseReducer<T>(T initialValue)
        => Hooks.UseReducer(initialValue);

    /// <inheritdoc cref="Hooks.UseRef{T}(T)"/>
    protected Ref<T> UseRef<T>(T initialValue = default!)
        => Hooks.UseRef(initialValue);

    /// <inheritdoc cref="Hooks.UseEffect(Func{Action})"/>
    protected void UseEffect(Func<Action> effectWithCleanup)
        => Hooks.UseEffect(effectWithCleanup);

    /// <inheritdoc cref="Hooks.UseEffect(Func{Action})"/>
    protected void UseEffect(Action effect)
        => Hooks.UseEffect(effect);

    /// <inheritdoc cref="Hooks.UseEffect(Func{Action}, object[])"/>
    protected void UseEffect(Func<Action> effectWithCleanup, params object?[]? dependencies)
        => Hooks.UseEffect(effectWithCleanup, dependencies);

    /// <inheritdoc cref="Hooks.UseEffect(Func{Action}, object[])"/>
    protected void UseEffect(Action effect, params object?[]? dependencies)
        => Hooks.UseEffect(effect, dependencies);

    /// <inheritdoc cref="Hooks.UseEffect(Func{Action}, object[])"/>
    protected void UseEffect<T1>(Func<Action> effectWithCleanup, T1 d1)
        => Hooks.UseEffect(effectWithCleanup, d1);

    /// <inheritdoc cref="Hooks.UseEffect(Func{Action}, object[])"/>
    protected void UseEffect<T1, T2>(Func<Action> effectWithCleanup, T1 d1, T2 d2)
        => Hooks.UseEffect(effectWithCleanup, d1, d2);

    /// <inheritdoc cref="Hooks.UseEffect(Func{Action}, object[])"/>
    protected void UseEffect<T1>(Action effect, T1 d1)
        => Hooks.UseEffect(effect, d1);

    /// <inheritdoc cref="Hooks.UseEffect(Func{Action}, object[])"/>
    protected void UseEffect<T1, T2>(Action effect, T1 d1, T2 d2)
        => Hooks.UseEffect(effect, d1, d2);

    /// <inheritdoc cref="Hooks.UseMemo{T}(Func{T}, object[])"/>
    protected T UseMemo<T>(Func<T> factory, params object?[] dependencies)
        => Hooks.UseMemo(factory, dependencies);

    /// <inheritdoc cref="Hooks.UseMemo{T}(Func{T}, object[])"/>
    protected T UseMemo<T, T1>(Func<T> factory, T1 d1)
        => Hooks.UseMemo(factory, d1);

    /// <inheritdoc cref="Hooks.UseMemo{T}(Func{T}, object[])"/>
    protected T UseMemo<T, T1, T2>(Func<T> factory, T1 d1, T2 d2)
        => Hooks.UseMemo(factory, d1, d2);
}
