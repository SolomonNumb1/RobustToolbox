using System;
using Robust.Shared.Prototypes;

namespace Robust.Shared.Serialization.Manager.Attributes;

/// <summary>
///     This attribute should be used on static string or string collection fields to validate that they correspond to
///     valid YAML prototype ids.
/// </summary>
[Obsolete("Use a static readonly ProtoId<T> instead")]
[AttributeUsage(AttributeTargets.Field)]
public sealed class ValidatePrototypeIdAttribute<T> : Attribute where T : IPrototype
{
}
