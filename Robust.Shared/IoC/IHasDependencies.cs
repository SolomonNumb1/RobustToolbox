using System;
using System.ComponentModel;

namespace Robust.Shared.IoC;

/// <summary>
/// Declares that a type has dependencies that can be injected via <see cref="IDependencyCollection"/>.
/// </summary>
/// <remarks>
/// <para>
/// This type should only be used by engine.
/// The API may change in the future so content should not implement or use it itself.
/// Automatic implementation via the source generator is the only supported method, this is not ABI stable.
/// </para>
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Never)]
[RequiresExplicitImplementation]
[NotContentImplementable(false)]
public interface IHasDependencies
{
    /// <summary>
    /// Backwards compatibility for content compiled against older Robust versions.
    /// </summary>
    Type[] GetDependencyTypes() => Array.Empty<Type>();

    /// <summary>
    /// Backwards compatibility for content compiled against older Robust versions.
    /// </summary>
    void Inject(ReadOnlySpan<object> instances) {}

    /// <summary>
    /// Inject services into this type.
    /// </summary>
    /// <param name="dependencies">
    /// The dependency collection to inject from.
    /// </param>
    void Inject(IDependencyCollection dependencies)
    {
        var types = GetDependencyTypes();
        if (types.Length > 0)
        {
            var objs = new object[types.Length];
            for (var i = 0; i < types.Length; i++)
            {
                objs[i] = dependencies.ResolveType(types[i]);
            }
            Inject((ReadOnlySpan<object>)objs);
        }
    }
}

/// <summary>
/// Has the dependencies source generator ran on this type?
/// </summary>
/// <remarks>
/// <para>
/// If this attribute is lacking on a type that has <c>[Dependency]</c> fields,
/// it indicates that the type in question needs its code fixed to support the source generator.
/// </para>
/// <para>
/// This type is a TEMPORARY implementation detail for backwards compatibility.
/// It will be removed in the future along with support for non-source-generated dependencies.
/// </para>
/// </remarks>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class HasDependenciesGeneratedAttribute : Attribute;
