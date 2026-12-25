# Windows libraries of exported games

The official builds of the versions the NuGet packages have, but linked so that they need nothing Windows 10 does not come
with. The packages' own import Microsoft's C++ runtime (`vcruntime140.dll`, `msvcp140.dll`), which a fresh Windows lacks and
which only licensed Visual Studio users may hand out (docs/build-system/building.md, "Platform requirements"). `brls build`
puts these in a Windows game in place of the packages' (`GamePackager.UseOwnWindowsLibraries`).

| File | From | Licence |
|---|---|---|
| `glfw3.dll` | GLFW 3.4, [glfw-3.4.bin.WIN64.zip](https://github.com/glfw/glfw/releases/tag/3.4), `lib-static-ucrt` | zlib (`glfw3-LICENSE.md`) |
| `soft_oal.dll` | OpenAL Soft 1.23.1, [openal-soft-1.23.1-bin.zip](https://github.com/kcat/openal-soft/releases/tag/1.23.1), `bin/Win64` | LGPL 2 or later (`soft_oal-COPYING.txt`); loaded dynamically, so it can be replaced |

SHA-256 of the files:

    3dcbeae25f5a38935f00056e14b4a64815a81dd2f14e5a10701be13ca6a56bc3  glfw3.dll
    4e2d830d2a3aa85bf17033aa50745e7c1a8bb11ae350fe14fedd2a1292a6e0e8  soft_oal.dll

When a package's version changes in `Directory.Packages.props`, take the matching build here too: a test compares the versions.
