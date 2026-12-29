[CmdletBinding()]
param(
    [string]$IsccPath = "ISCC.exe"
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"
$compiler = (Get-Command -Name "$IsccPath" -CommandType Application -ErrorAction Stop).Source
$root = Split-Path -Parent "$PSScriptRoot"
$project = Join-Path "$root" "App\DjiMicTools.csproj"
$publish = Join-Path "$root" ("obj\installer\" + [guid]::NewGuid().ToString("N"))
$output = Join-Path "$root" "bin\installer"

dotnet publish "$project" --configuration Release --runtime win-x64 --self-contained true --output "$publish"
if ($LASTEXITCODE -ne 0) { throw "Release publish failed." }

foreach ($file in "DjiMicTools.exe", "DjiMicTools.dll", "coreclr.dll", "Microsoft.UI.Xaml.dll",
    "DjiMicTools.pri", "App.xbf", "MainWindow.xbf", "TransmitterView.xbf") {
    $path = Join-Path "$publish" "$file"
    if (-not (Test-Path -LiteralPath "$path" -PathType Leaf) -or (Get-Item -LiteralPath "$path").Length -eq 0) {
        throw "Incomplete self-contained publish. Missing or empty $file."
    }
}

$exe = Join-Path "$publish" "DjiMicTools.exe"
$version = [Diagnostics.FileVersionInfo]::GetVersionInfo($exe).ProductVersion.Split("+")[0]
if ($version -notmatch '^\d+\.\d+\.\d+(-[a-zA-Z0-9.-]+)?$') {
    throw "Unexpected product version '$version'."
}

& "$compiler" "/Qp" "/DAppVersion=$version" "/DPublishDir=$publish" "/O$output" "$PSScriptRoot\Setup.iss"
if ($LASTEXITCODE -ne 0) { throw "Installer compilation failed." }
Get-Item -LiteralPath "$output\DJIMicTools-Setup-$version.exe"
