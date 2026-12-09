// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

using Borealise.Engine.Bundles;
using Borealise.Engine.IO;

namespace Borealise.Engine.Assets;

/// <summary>A content bundle mounted into an <see cref="AssetDatabase"/>: its assets sit under <see cref="Folder"/> (relative to <c>Assets/</c>).</summary>
public sealed record BundleMount(string Name, string Folder, ContentBundleManifest Manifest, IReadOnlyList<Guid> Assets, MountHandle Handle);
