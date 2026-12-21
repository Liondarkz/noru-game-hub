# Builds the files for a release: portable zip, and the installer when Inno Setup's compiler (ISCC.exe) is given.
# -Version/-Out/-BuildArgs exist to test an update between two builds without touching the real release files.
param([string]$Iscc, [string]$Version, [string]$Out, [string[]]$BuildArgs = @(), [string[]]$IsccArgs = @())
$ErrorActionPreference = 'Stop'
Set-Location (Join-Path $PSScriptRoot '..')
if (-not $Version) { $Version = ([xml](Get-Content Directory.Build.props)).Project.PropertyGroup.Version | Where-Object { $_ } }
if (-not $Out) { $Out = Join-Path $PWD 'artifacts/release' }
$app = Join-Path $out 'app'
if (Test-Path $out) { Remove-Item $out -Recurse -Force }
# One self-contained file: users do not need to install .NET. PathMap keeps the build machine's folders out of the binaries.
dotnet publish src/Noru.App -c Release -r win-x64 --self-contained -o $app -nologo -v q `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true `
    -p:DebugType=none "-p:PathMap=$PWD=/noru" -p:SatelliteResourceLanguages=pt-BR "-p:Version=$Version" @BuildArgs
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

$portable = Join-Path $out 'NORU-Portatil'
New-Item -ItemType Directory $portable | Out-Null
Copy-Item (Join-Path $app 'NoruGameHub.exe') $portable
Set-Content (Join-Path $portable 'portable.flag') 'Este arquivo faz o NORU guardar os dados na pasta Data, ao lado do programa.' -Encoding utf8
Compress-Archive $portable (Join-Path $out "NORU-GAME-HUB-$version-portatil.zip")

if ($Iscc) {
    & $Iscc /Q "/DAppVersion=$Version" "/DAppDir=$app" "/O$Out" @IsccArgs installer/noru.iss
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}
Get-ChildItem $out -File | Get-FileHash -Algorithm SHA256 | ForEach-Object { "$($_.Hash.ToLower())  $(Split-Path $_.Path -Leaf)" } | Tee-Object (Join-Path $out 'SHA256SUMS.txt')
