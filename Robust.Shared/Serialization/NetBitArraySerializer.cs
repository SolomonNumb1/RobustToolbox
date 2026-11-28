using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Reflection.Emit;
using JetBrains.Annotations;
using NetSerializer;

namespace Robust.Shared.Serialization
{
    internal sealed class NetBitArraySerializer : IDynamicTypeSerializer
    {
        public bool Handles(Type type)
        {
            return type == typeof(BitArray);
        }

        public IEnumerable<Type> GetSubtypes(Type type)
        {
            return new[] { typeof(int[]), typeof(int) };
        }

        public void GenerateWriterMethod(Serializer serializer, Type type, ILGenerator il)
        {
            var method = typeof(NetBitArraySerializer).GetMethod("Write", BindingFlags.Static | BindingFlags.NonPublic)!;
            il.Emit(OpCodes.Ldarg_0);
            il.Emit(OpCodes.Ldarg_1);
            il.Emit(OpCodes.Ldarg_2);
            il.EmitCall(OpCodes.Call, method, null);
            il.Emit(OpCodes.Ret);
        }

        public void GenerateReaderMethod(Serializer serializer, Type type, ILGenerator il)
        {
            var method = typeof(NetBitArraySerializer).GetMethod("Read", BindingFlags.Static | BindingFlags.NonPublic)!;
            il.Emit(OpCodes.Ldarg_0);
            il.Emit(OpCodes.Ldarg_1);
            il.Emit(OpCodes.Ldarg_2);
            il.EmitCall(OpCodes.Call, method, null);
            il.Emit(OpCodes.Ret);
        }

        [UsedImplicitly]
        private static void Write(Serializer serializer, Stream stream, BitArray value)
        {
            var intCount = (31 + value.Length) >> 5;
            var ints = new int[intCount];
            value.CopyTo(ints, 0);

            serializer.SerializeDirect(stream, 0);
            serializer.SerializeDirect(stream, ints);
            serializer.SerializeDirect(stream, value.Length);
        }

        [UsedImplicitly]
        private static void Read(Serializer serializer, Stream stream, out BitArray value)
        {
            serializer.DeserializeDirect<int>(stream, out _);
            serializer.DeserializeDirect<int[]>(stream, out var array);
            serializer.DeserializeDirect<int>(stream, out var length);

            value = new BitArray(array)
            {
                Length = length
            };
        }
    }
}
