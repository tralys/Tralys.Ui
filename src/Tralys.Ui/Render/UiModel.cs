using Tralys.Ui.Mvvm;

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
    /// for it, such as a gesture in flight or a place in a coordinator. Its data is cleared after.</summary>
    [UserCode]
    protected virtual void Reset() { }

    /// <summary>Before it goes back to the pool. Undo what <see cref="Mounted"/> did.</summary>
    [UserCode]
    protected virtual void Unmounted() { }

    internal virtual void ClearModelData() { }

    internal bool MountModel() => UserCode.RunRetried(this, static m => m.Mounted());

    internal void RecycleModel()
    {
        UserCode.Run(this, static m => m.Reset());
        Expire();
        ClearModelData();
    }

    internal void ReleaseModel()
    {
        UserCode.Run(this, static m => m.Unmounted());
        UserCode.Run(this, static m => m.Reset());
        ClearModelData();
    }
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
    public bool MountFaulted;

    public override bool SurvivesRecycle => true;

    public abstract void Mount();
}

[FramePath]
internal sealed class ModelHook<T> : ModelHook
    where T : UiModel, new()
{
    public T? Model;

    public override void Recycled() => Model?.RecycleModel();

    public override void Mount() => MountFaulted = Model is { } model && !model.MountModel();

    public override void Discard()
    {
        if (Model is { } model)
        {
            model.ReleaseModel();
            Pool<T>.Return(model);
        }
        Model = null;
        MountFaulted = false;
        Pool<ModelHook<T>>.Return(this);
    }
}

[FramePath]
internal sealed class ModelHook<TDep, T> : ModelHook
    where T : UiModel, new()
{
    public TDep? Dep;
    public HeldText Held;
    public T? Model;

    public override void Recycled() => Model?.RecycleModel();

    public override void Mount() => MountFaulted = Model is { } model && !model.MountModel();

    public void Drop()
    {
        if (Model is { } model)
        {
            model.ReleaseModel();
            Pool<T>.Return(model);
        }
        Model = null;
        Dep = default;
        MountFaulted = false;
    }

    public override void Discard()
    {
        Drop();
        Pool<ModelHook<TDep, T>>.Return(this);
    }
}
