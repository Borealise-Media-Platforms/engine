#!/bin/sh
# Adds the editor to this user's desktop menu and brls to ~/.local/bin; --remove takes them away again.
# SPDX-License-Identifier: MIT
set -e
folder=$(cd "$(dirname "$0")" && pwd)
entry="${XDG_DATA_HOME:-$HOME/.local/share}/applications/borealise-engine.desktop"
command="$HOME/.local/bin/brls"
# Ours: a link into an engine's folder (older releases) or the small script below.
ours() { [ -L "$command" ] || grep -q "^# Borealise.Engine's brls" "$command" 2>/dev/null; }
if [ "$1" = "--remove" ]; then
    rm -f "$entry"
    if ours; then rm "$command"; fi
    echo "Removed from the menu. Delete $folder to remove the engine itself."
    exit 0
fi

# Programs look for .NET where the system has it registered, not in ~/.dotnet, where Microsoft's install script puts it.
# The programs run on .NET 10 itself, building games needs its SDK or a later one.
fits() { "$1" --list-runtimes 2>/dev/null | grep -q '^Microsoft.NETCore.App 10\.' && "$1" --list-sdks 2>/dev/null | grep -q '^1[0-9]\.'; }
root=
if [ -x "$HOME/.dotnet/dotnet" ] && fits "$HOME/.dotnet/dotnet"; then
    system=$(cat /etc/dotnet/install_location_x64 /etc/dotnet/install_location 2>/dev/null | head -n 1)
    fits "${system:-/usr/share/dotnet}/dotnet" || root="$HOME/.dotnet"
fi

mkdir -p "$(dirname "$entry")" "$(dirname "$command")"
sed "s|@FOLDER@|$(printf %s "$folder" | sed 's/[&|\\]/\\&/g')|g" "$folder/borealise-engine.desktop" > "$entry"
if [ -n "$root" ]; then
    sed -i "s|^Exec=|Exec=env \"DOTNET_ROOT=$(printf %s "$root" | sed 's/[&|\\]/\\&/g')\" |" "$entry"
fi
if [ -e "$command" ] && ! ours; then echo "$command is something else, left alone."; exit 1; fi
rm -f "$command"
{
    echo "#!/bin/sh"
    echo "# Borealise.Engine's brls, made by $folder/install.sh"
    if [ -n "$root" ]; then echo "export DOTNET_ROOT=\"\${DOTNET_ROOT:-$root}\""; fi
    echo "exec \"$folder/CLI/brls\" \"\$@\""
} > "$command"
chmod +x "$command"
if [ -z "$root" ] && ! command -v dotnet >/dev/null; then echo "The editor needs the .NET 10 SDK: https://dotnet.microsoft.com/download (then run this again)"; fi
case ":$PATH:" in *":$HOME/.local/bin:"*) ;; *) echo "brls is in ~/.local/bin, which is not in your PATH yet." ;; esac
echo "Borealise.Engine is in your menu."
