# Builds dist\UserSpiceWrapper.exe (.NET bundled in, one file) and dist\api.dat.
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
if (Test-Path dist) { Remove-Item -Recurse -Force dist }
dotnet publish src\UserSpiceWrapper -c Release -o dist
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
Get-ChildItem dist | Format-Table Name, Length
