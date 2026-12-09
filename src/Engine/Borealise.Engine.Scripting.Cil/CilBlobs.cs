// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;

namespace Borealise.Engine.Scripting.Cil;

/// <summary>
/// Checks signature blobs before System.Reflection.Metadata decodes them. The decoder sizes its buffers by the counts a
/// blob declares, so a corrupt count (a method of 200 million parameters) would allocate gigabytes before failing.
/// Every count must fit in what is left of its blob, and types nest only so deep.
/// </summary>
internal static class CilBlobs
{
    private const int MaxDepth = 32;

    /// <summary>Throws <see cref="BadImageFormatException"/> when any signature in the assembly is implausible.</summary>
    public static void Check(MetadataReader md)
    {
        foreach (var handle in md.MethodDefinitions)
        {
            Method(md.GetBlobReader(md.GetMethodDefinition(handle).Signature));
        }

        foreach (var handle in md.FieldDefinitions)
        {
            var reader = md.GetBlobReader(md.GetFieldDefinition(handle).Signature);
            Header(ref reader);
            Type(ref reader, 0);
        }

        for (var row = 1; row <= md.GetTableRowCount(TableIndex.MemberRef); row++)
        {
            var blob = md.GetMemberReference(MetadataTokens.MemberReferenceHandle(row)).Signature;
            var reader = md.GetBlobReader(blob);
            if (Header(ref reader).Kind == SignatureKind.Field)
            {
                Type(ref reader, 0);
            }
            else
            {
                Method(md.GetBlobReader(blob));
            }
        }

        for (var row = 1; row <= md.GetTableRowCount(TableIndex.StandAloneSig); row++)
        {
            var reader = md.GetBlobReader(md.GetStandaloneSignature(MetadataTokens.StandaloneSignatureHandle(row)).Signature);
            if (Header(ref reader).Kind == SignatureKind.LocalVariables)
            {
                Sequence(ref reader, 0);
            }
        }

        for (var row = 1; row <= md.GetTableRowCount(TableIndex.MethodSpec); row++)
        {
            var reader = md.GetBlobReader(md.GetMethodSpecification(MetadataTokens.MethodSpecificationHandle(row)).Signature);
            Header(ref reader);
            Sequence(ref reader, 0);
        }

        for (var row = 1; row <= md.GetTableRowCount(TableIndex.TypeSpec); row++)
        {
            var reader = md.GetBlobReader(md.GetTypeSpecification(MetadataTokens.TypeSpecificationHandle(row)).Signature);
            Type(ref reader, 0);
        }
    }

    private static SignatureHeader Header(ref BlobReader reader) => reader.Length > 0 ? reader.ReadSignatureHeader() : throw Bad();

    private static void Method(BlobReader reader)
    {
        var header = Header(ref reader);
        if (header.IsGeneric)
        {
            Count(ref reader);
        }

        var parameters = Count(ref reader);
        Type(ref reader, 0); // the return type
        for (var i = 0; i < parameters; i++)
        {
            Type(ref reader, 0);
        }
    }

    private static void Sequence(ref BlobReader reader, int depth)
    {
        var count = Count(ref reader);
        for (var i = 0; i < count; i++)
        {
            Type(ref reader, depth + 1);
        }
    }

    /// <summary>A count that the rest of the blob can hold (each item takes a byte at least).</summary>
    private static int Count(ref BlobReader reader)
    {
        var count = reader.ReadCompressedInteger();
        return count <= reader.RemainingBytes ? count : throw Bad();
    }

    private static void Type(ref BlobReader reader, int depth)
    {
        if (depth > MaxDepth)
        {
            throw Bad();
        }

        var code = reader.ReadSignatureTypeCode(); // CLASS and VALUETYPE read as TypeHandle
        switch (code)
        {
            case SignatureTypeCode.RequiredModifier or SignatureTypeCode.OptionalModifier:
                reader.ReadTypeHandle();
                Type(ref reader, depth + 1);
                return;
            case SignatureTypeCode.Pinned or SignatureTypeCode.ByReference or SignatureTypeCode.Pointer or SignatureTypeCode.SZArray or SignatureTypeCode.Sentinel:
                Type(ref reader, depth + 1);
                return;
            case SignatureTypeCode.TypeHandle:
                reader.ReadTypeHandle();
                return;
            case SignatureTypeCode.GenericTypeParameter or SignatureTypeCode.GenericMethodParameter:
                reader.ReadCompressedInteger();
                return;
            case SignatureTypeCode.GenericTypeInstance:
                if (reader.ReadSignatureTypeCode() != SignatureTypeCode.TypeHandle)
                {
                    throw Bad();
                }

                reader.ReadTypeHandle();
                Sequence(ref reader, depth);
                return;
            case SignatureTypeCode.Array:
                Type(ref reader, depth + 1);
                reader.ReadCompressedInteger(); // rank
                for (var sizes = Count(ref reader); sizes > 0; sizes--)
                {
                    reader.ReadCompressedInteger();
                }

                for (var bounds = Count(ref reader); bounds > 0; bounds--)
                {
                    reader.ReadCompressedSignedInteger();
                }

                return;
            case SignatureTypeCode.FunctionPointer:
                var header = Header(ref reader);
                if (header.IsGeneric)
                {
                    Count(ref reader);
                }

                var parameters = Count(ref reader);
                for (var i = 0; i <= parameters; i++)
                {
                    Type(ref reader, depth + 1);
                }

                return;
            case >= SignatureTypeCode.Void and <= SignatureTypeCode.String or SignatureTypeCode.TypedReference
                or SignatureTypeCode.IntPtr or SignatureTypeCode.UIntPtr or SignatureTypeCode.Object:
                return;
            default:
                throw Bad();
        }
    }

    private static BadImageFormatException Bad() => new("A signature is malformed.");
}
