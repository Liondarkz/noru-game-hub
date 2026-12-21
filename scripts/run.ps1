# Runs NORU. Pass -Sandbox to use a throwaway data folder instead of %LOCALAPPDATA%\NORU.
param([switch]$Sandbox)
Set-Location (Join-Path $PSScriptRoot '..')
if ($Sandbox) { $env:NORU_DATA_ROOT = Join-Path $env:TEMP 'noru-sandbox' }
dotnet run --project src/Noru.App
