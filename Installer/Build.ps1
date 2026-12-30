[CmdletBinding()]
param(
    [string]$IsccPath = "ISCC.exe",
    [ValidateSet("x64", "arm64")]
    [string]$Architecture = "x64"
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"
$compiler = (Get-Command -Name "$IsccPath" -CommandType Application -ErrorAction Stop).Source
$root = Split-Path -Parent "$PSScriptRoot"
$project = Join-Path "$root" "App\DjiMicTools.csproj"
$publish = Join-Path "$root" ("obj\installer\" + [guid]::NewGuid().ToString("N"))
$output = Join-Path "$root" "bin\installer"

dotnet publish "$project" --configuration Release --runtime "win-$Architecture" --self-contained true --output "$publish"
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

& "$compiler" "/Qp" "/DAppVersion=$version" "/DArch=$Architecture" "/DPublishDir=$publish" "/O$output" "$PSScriptRoot\Setup.iss"
if ($LASTEXITCODE -ne 0) { throw "Installer compilation failed." }
Get-Item -LiteralPath "$output\DJIMicTools-Setup-$version-$Architecture.exe"

$portable = Join-Path "$output" "DJIMicTools-Portable-$version-$Architecture.zip"
$stream = [IO.File]::Create($portable)
try {
    $archive = [IO.Compression.ZipArchive]::new($stream, [IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($file in Get-ChildItem -LiteralPath "$publish" -File -Recurse -Force) {
            if ($file.Extension -eq ".pdb") { continue }
            $entry = [IO.Path]::GetRelativePath($publish, $file.FullName).Replace('\', '/')
            [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $file.FullName, $entry)
        }
    } finally {
        $archive.Dispose()
    }
} finally {
    $stream.Dispose()
}
Get-Item -LiteralPath "$portable"
