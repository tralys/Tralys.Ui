namespace Tralys.Ui;

/// <summary>A component's model, as <c>ui.Model</c> rents it. The framework pools it across mounts, gives it a new
/// generation each time it moves to another mount, item or row, and calls its lifecycle, so a callback, handler, slot
/// or posted tick taken of it before then does nothing.</summary>
[FramePath]
public abstract class UiModel : Pooled
{
    protected UiModel() { }

    /// <summary>After the first render that made it completes. Subscribe here, not in the constructor.</summary>
    [UserCode]
    protected virtual void Mounted() { }

    /// <summary>Before it serves another mount or item, while its data still holds this one's: let go of what it holds
    /// for it, such as a gesture in flight or a place in a coordinator. Its data is cleared after. A model whose
    /// <c>Reset</c> throws serves nothing else: the framework lets it go rather than pool it.</summary>
    [UserCode]
    protected virtual void Reset() { }

    /// <summary>Once <see cref="Mounted"/> has run, even if it threw, before the model goes back to the pool or is let
    /// go after a <see cref="Reset"/> that threw. Undo what it did.</summary>
    [UserCode]
    protected virtual void Unmounted() { }

    internal virtual void ClearModelData() { }

    // Runs outside the user-code seam, so a fault injected in Reset never skips it.
    internal virtual void LetGo() { }

    internal bool MountModel() => UserCode.RunRetried(this, static m => m.Mounted());

    internal bool RecycleModel(bool mounted)
    {
        var reset = ResetModel();
        if (!reset && mounted)
            UserCode.Run(this, static m => m.Unmounted());
        LetGo();
        Expire();
        ClearModelData();
        return reset;
    }

    internal bool ReleaseModel(bool mounted)
    {
        if (mounted)
            UserCode.Run(this, static m => m.Unmounted());
        var reset = ResetModel();
        LetGo();
        ClearModelData();
        return reset;
    }

    bool ResetModel() =>
        UserCode.Run(
            this,
            static m =>
            {
                m.Reset();
                return true;
            },
            fallback: false
        );
}

/// <summary>A <see cref="UiModel"/> whose values for one mount live in <see cref="Data"/>, which the framework sets to
/// default before the model serves another mount or item, so none outlives the mount it belongs to.</summary>
[FramePath]
public abstract class UiModel<TData> : UiModel
    where TData : struct
{
    TData _data;

    protected UiModel() { }

    /// <summary>The values that belong to one mount; default each time the model starts serving one.</summary>
    public ref TData Data => ref _data;

    internal sealed override void ClearModelData() => _data = default;
}

[FramePath]
internal abstract class ModelHook : Hook
{
    public bool Pending;

    public abstract void Recycle();
}

internal enum ModelMount : byte
{
    Fresh,

    Faulted,

    Mounted,
}

[FramePath]
internal sealed class ModelHook<TDep, T> : ModelHook
    where T : UiModel, new()
{
    public HeldValue<TDep> Dep;
    public T? Model;
    public ModelMount Mount;

    public override void Recycle()
    {
        Pending = false;
        if (Model is { } model && !model.RecycleModel(mounted: Mount != ModelMount.Fresh))
        {
            Model = null;
            Mount = ModelMount.Fresh;
        }
    }

    public override void Completed(UiView view)
    {
        Pending = false;
        if (Model is not { } model)
            return;
        Mount = ModelMount.Faulted;
        if (model.MountModel())
            Mount = ModelMount.Mounted;
    }

    public void Drop()
    {
        if (Model is { } model)
        {
            if (model.ReleaseModel(mounted: Mount != ModelMount.Fresh))
                Pool<T>.Return(model);
            else
                model.Expire();
        }
        Model = null;
        Dep.Clear();
        Mount = ModelMount.Fresh;
    }

    public override void Discard()
    {
        Drop();
        Pending = false;
        Pool<ModelHook<TDep, T>>.Return(this);
    }
}
