#!/bin/sh
# Adds the editor to this user's desktop menu and brls to ~/.local/bin; --remove takes them away again.
# SPDX-License-Identifier: MIT
set -e
folder=$(cd "$(dirname "$0")" && pwd)
entry="${XDG_DATA_HOME:-$HOME/.local/share}/applications/borealise-engine.desktop"
link="$HOME/.local/bin/brls"
if [ "$1" = "--remove" ]; then
    rm -f "$entry"
    [ -L "$link" ] && rm "$link"
    echo "Removed from the menu. Delete $folder to remove the engine itself."
    exit 0
fi
mkdir -p "$(dirname "$entry")" "$(dirname "$link")"
sed "s|@FOLDER@|$(printf %s "$folder" | sed 's/[&|\\]/\\&/g')|g" "$folder/borealise-engine.desktop" > "$entry"
[ -e "$link" ] && [ ! -L "$link" ] && { echo "$link is something else, left alone."; exit 1; }
ln -sf "$folder/CLI/brls" "$link"
command -v dotnet >/dev/null || echo "Playing and exporting games need the .NET 10 SDK: https://dotnet.microsoft.com/download"
case ":$PATH:" in *":$HOME/.local/bin:"*) ;; *) echo "brls is in ~/.local/bin, which is not in your PATH yet." ;; esac
echo "Borealise.Engine is in your menu. Start it now with: $folder/Editor/Borealise.Engine.Editor"
