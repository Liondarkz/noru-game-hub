# Builds and runs unit, integration and UI tests (UI tests launch the real app with a temporary data folder).
$ErrorActionPreference = 'Stop'
Set-Location (Join-Path $PSScriptRoot '..')
dotnet build NORU.sln -nologo -v q
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
dotnet test --solution NORU.sln --no-build
exit $LASTEXITCODE
