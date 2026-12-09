@echo off
setlocal
rem MSBuild worker nodes exit with the build instead of idling in the background.
set MSBUILDDISABLENODEREUSE=1
rem brls from the engine sources: builds the CLI when needed, then runs it. Add this folder to PATH to use `brls` anywhere.
dotnet run --project "%~dp0..\src\Tooling\Borealise.Engine.CLI" -v:q -- %*
