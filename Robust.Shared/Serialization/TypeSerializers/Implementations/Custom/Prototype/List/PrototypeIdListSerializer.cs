using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using Robust.Shared.IoC;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Manager;
using Robust.Shared.Serialization.Markdown.Sequence;
using Robust.Shared.Serialization.Markdown.Validation;
using Robust.Shared.Serialization.Markdown.Value;
using Robust.Shared.Serialization.TypeSerializers.Interfaces;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Generic;

namespace Robust.Shared.Serialization.TypeSerializers.Implementations.Custom.Prototype.List
{
    [Obsolete("Use ProtoId instead")]
    public sealed class PrototypeIdListSerializer<T> :
        ITypeValidator<List<string>, SequenceDataNode>,
        ITypeValidator<IReadOnlyList<string>, SequenceDataNode>,
        ITypeValidator<IReadOnlyCollection<string>, SequenceDataNode>,
        ITypeValidator<ImmutableList<string>, SequenceDataNode>
        where T : class, IPrototype
    {
        public ValidationNode Validate(
            ISerializationManager serializationManager,
            SequenceDataNode node,
            IDependencyCollection dependencies,
            ISerializationContext? context = null)
        {
            var list = new List<ValidationNode>();

            foreach (var dataNode in node.Sequence)
            {
                if (dataNode is not ValueDataNode value)
                {
                    list.Add(new ErrorNode(dataNode, $"Cannot cast node {dataNode} to ValueDataNode."));
                    continue;
                }

                list.Add(ProtoIdSerializer<T>.Validate(dependencies, value));
            }

            return new ValidatedSequenceNode(list);
        }

        ValidationNode ITypeValidator<List<string>, SequenceDataNode>.Validate(
            ISerializationManager serializationManager, SequenceDataNode node,
            IDependencyCollection dependencies, ISerializationContext? context)
            => Validate(serializationManager, node, dependencies, context);

        ValidationNode ITypeValidator<IReadOnlyList<string>, SequenceDataNode>.Validate(
            ISerializationManager serializationManager, SequenceDataNode node,
            IDependencyCollection dependencies, ISerializationContext? context)
            => Validate(serializationManager, node, dependencies, context);

        ValidationNode ITypeValidator<IReadOnlyCollection<string>, SequenceDataNode>.Validate(
            ISerializationManager serializationManager, SequenceDataNode node,
            IDependencyCollection dependencies, ISerializationContext? context)
            => Validate(serializationManager, node, dependencies, context);

        ValidationNode ITypeValidator<ImmutableList<string>, SequenceDataNode>.Validate(
            ISerializationManager serializationManager, SequenceDataNode node,
            IDependencyCollection dependencies, ISerializationContext? context)
            => Validate(serializationManager, node, dependencies, context);
    }
}
