// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-06.

using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;

namespace Borealise.Engine.Scripting.Cil.Tests;

/// <summary>Edits compiled metadata in place, to build assemblies no compiler would emit.</summary>
internal static class Patch
{
    /// <summary>Where a TypeDef row's Extends column sits in the file, and whether it is four bytes wide.</summary>
    public static (int Offset, bool Wide) TypeDefRow(PEReader pe, MetadataReader md, TypeDefinitionHandle type)
    {
        var strings = md.GetHeapSize(HeapIndex.String) > ushort.MaxValue ? 4 : 2;
        var row = MetadataTokens.GetRowNumber(type) - 1;
        var offset = pe.PEHeaders.MetadataStartOffset + md.GetTableMetadataOffset(TableIndex.TypeDef)
            + (row * md.GetTableRowSize(TableIndex.TypeDef)) + 4 + (2 * strings);
        var wide = Math.Max(md.GetTableRowCount(TableIndex.TypeDef), Math.Max(md.GetTableRowCount(TableIndex.TypeRef), md.GetTableRowCount(TableIndex.TypeSpec))) >= 1 << 14;
        return (offset, wide);
    }

    /// <summary>A TypeDefOrRef coded index naming a type definition.</summary>
    public static int TypeDefOrRef(TypeDefinitionHandle type) => MetadataTokens.GetRowNumber(type) << 2;
}
