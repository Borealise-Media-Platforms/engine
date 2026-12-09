// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

namespace Borealise.Engine;

/// <summary>
/// Sets loose shader uniforms on a loaded material from gameplay; world.2d provides it as a scene service
/// (<see cref="Scenes.Scene.GetService{T}"/>), null in a scene without that module. The value rides the shared material
/// instance, so it changes the material for every renderer that uses it: meant for a material a single object owns,
/// such as a full-screen background, not one shared across objects. Unknown uniform names the material ignores.
/// </summary>
public interface IMaterialParameters
{
    /// <summary>Sets a float uniform on the material asset; a no-op when the material is not loaded or has no such uniform.</summary>
    void SetFloat(AssetRef material, string name, float value);
}
