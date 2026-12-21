# Builds the whole solution (warnings are errors).
param([ValidateSet('Debug','Release')][string]$Configuration = 'Debug')
$ErrorActionPreference = 'Stop'
Set-Location (Join-Path $PSScriptRoot '..')
dotnet build NORU.sln -c $Configuration -nologo
exit $LASTEXITCODE
