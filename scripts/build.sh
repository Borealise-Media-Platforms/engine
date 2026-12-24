#!/bin/sh
# Pipeline build of the engine on Linux; scripts/build.cmd says what that is.
#   scripts/build.sh [Debug|Release] [more dotnet build arguments]
set -e
export MSBUILDDISABLENODEREUSE=1
root=$(cd "$(dirname "$0")/.." && pwd)
configuration=Debug
case "$1" in Debug|Release) configuration=$1; shift ;; esac
session="$root/artifacts/version/sessions/$$-$(date +%s)"
versioning="$root/artifacts/versioning-tool/Borealise.Engine.Versioning.dll"
dotnet msbuild "$root/eng/Version.proj" -t:BuildGenerator -nologo -v:q
dotnet "$versioning" resolve --allocate --root "$root" --out "$session" --configuration "$configuration"
result=0
dotnet build "$root/Borealise.Engine.sln" -c "$configuration" "-p:BrlsVersionSession=$session" "$@" || result=$?
outcome=failed
if [ $result -eq 0 ]; then
    outcome=succeeded
    rm -rf "$root/artifacts/version/last-build"
    cp -r "$session" "$root/artifacts/version/last-build"
fi
dotnet "$versioning" complete --root "$root" --session "$session" --result $outcome
exit $result
