namespace Tralys.Ui;

/// <summary>Marks a method that returns nothing and that an app implements or overrides, such as a handler, a
/// notification or a dispose: Tralys code calls it only through the user-code seam, or while it renders. A method
/// that returns a value is a query, which Tralys trusts.</summary>
[AttributeUsage(AttributeTargets.Method, Inherited = false)]
sealed class UserCodeAttribute : Attribute;

/// <summary>Marks a member, or every member of a type, that Tralys trusts: a contract a host or backend implements,
/// such as a window host or a texture, or plumbing such as registering a listener, whose failure nothing could
/// skip. It needs no <see cref="UserCodeAttribute"/> and no seam; a throw from it goes to the caller.</summary>
[AttributeUsage(
    AttributeTargets.Interface | AttributeTargets.Class | AttributeTargets.Method,
    Inherited = false
)]
sealed class TrustedAttribute : Attribute;
