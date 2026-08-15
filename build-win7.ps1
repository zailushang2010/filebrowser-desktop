# Build a Windows 7 compatible filebrowser.exe (Go 1.20.14) with embedded icon.
# Do NOT use: go build main.go  — that skips *.syso and the exe will have no icon.
# Do NOT inject icons with UpdateResource / IconInjector — it corrupts Go PE files.

$ErrorActionPreference = "Stop"
$Root = Split-Path -Parent $MyInvocation.MyCommand.Path
$Src = Join-Path $Root "src_v2.26.0\filebrowser-2.26.0"
$Go120 = Join-Path $Root "tools\go1.20.14\go"
$GoZip = Join-Path $Root "go1.20.14.zip"
$Windres = "C:\Strawberry\c\bin\windres.exe"
$Out = Join-Path $Root "filebrowser.exe"

if (-not (Test-Path "$Go120\bin\go.exe")) {
    if (-not (Test-Path $GoZip)) {
        throw "Missing $GoZip. Download Go 1.20.14 windows-amd64 zip first."
    }
    New-Item -ItemType Directory -Force -Path (Split-Path $Go120) | Out-Null
    Write-Host "Extracting Go 1.20.14..."
    Expand-Archive -Path $GoZip -DestinationPath (Split-Path $Go120) -Force
}

if (-not (Test-Path (Join-Path $Root "resource.syso")) -or -not (Test-Path (Join-Path $Src "resource.syso"))) {
    if (-not (Test-Path $Windres)) {
        throw "windres.exe not found at $Windres (needed to embed app.ico)"
    }
    Push-Location $Root
    try {
        & $Windres -i scratch\resource.rc -o resource.syso -O coff -F pe-x86-64
        if ($LASTEXITCODE -ne 0) {
            & $Windres -i scratch\resource.rc -o resource.syso -O coff
        }
    } finally {
        Pop-Location
    }
}

Get-ChildItem $Src -Filter "*.syso" | Remove-Item -Force
Copy-Item (Join-Path $Root "resource.syso") (Join-Path $Src "resource.syso") -Force

$env:GOROOT = $Go120
$env:PATH = "$Go120\bin;" + $env:PATH
$env:GOTOOLCHAIN = "local"
$env:CGO_ENABLED = "0"
$env:GOOS = "windows"
$env:GOARCH = "amd64"
if (-not $env:GOPROXY) { $env:GOPROXY = "https://goproxy.cn,direct" }

$ld = "-s -w -X github.com/filebrowser/filebrowser/v2/version.Version=2.26.0-win7 -X github.com/filebrowser/filebrowser/v2/version.CommitSHA=go1.20.14"

Write-Host "Building with $(& "$Go120\bin\go.exe" version)"
Set-Location $Src
& "$Go120\bin\go.exe" build -trimpath -ldflags $ld -o $Out .
if ($LASTEXITCODE -ne 0) { throw "go build failed" }

Set-Location $Root
Write-Host "OK: $Out  ($((Get-Item $Out).Length) bytes)"
& $Out version
