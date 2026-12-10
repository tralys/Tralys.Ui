namespace Tralys.Ui;

/// <summary>Marks a method, accessor or operator that an app implements or overrides, such as a handler, a dispose, a
/// setter or a query with an answer to fall back on, or a property or event, for its accessors: Tralys code calls it
/// only through the user-code seam, or while it renders.</summary>
[AttributeUsage(
    AttributeTargets.Method | AttributeTargets.Property | AttributeTargets.Event,
    Inherited = false
)]
sealed class UserCodeAttribute : Attribute;

/// <summary>Marks a member, or every member of a type, that Tralys trusts: a contract a host or backend implements,
/// such as a window host or a texture, plumbing such as registering a listener, whose failure nothing could skip, or a
/// query with no answer to fall back on, such as a key, an order or a count, or a sink faults go to, such as
/// <c>OnFault</c>; on an assembly, every delegate its callers hand it, as tests hand a test library theirs. It needs no
/// <see cref="UserCodeAttribute"/> and no seam; a throw from it goes to the caller.</summary>
[AttributeUsage(
    AttributeTargets.Assembly
        | AttributeTargets.Interface
        | AttributeTargets.Class
        | AttributeTargets.Constructor
        | AttributeTargets.Method
        | AttributeTargets.Property
        | AttributeTargets.Event,
    Inherited = false
)]
sealed class TrustedAttribute : Attribute;

// Every call such a type makes to a delegate it keeps runs through the user-code seam or in render.
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, Inherited = false)]
sealed class SeamAttribute : Attribute;
