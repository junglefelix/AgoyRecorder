<#
.SYNOPSIS
    Builds a zip that runs on another Windows 11 computer without installing anything:
    the application, the .NET runtime and FFmpeg.

.PARAMETER FFmpeg
    An unpacked FFmpeg (a folder with bin\ffmpeg.exe and its LICENSE), built after 2026-10-24.
    The "git full" build from https://www.gyan.dev/ffmpeg/builds/ is what the app is tested with.

.PARAMETER Output
    Where the zip is put.
#>
param(
    [string]$FFmpeg = "$env:LOCALAPPDATA\AgoyRecorder-dev\ffmpeg-2026-12-03",
    [string]$Output = (Join-Path (Split-Path $PSScriptRoot) 'dist')
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$project = Join-Path $root 'src\AgoyRecorder.App\AgoyRecorder.App.csproj'

$ffmpegExe = Join-Path $FFmpeg 'bin\ffmpeg.exe'
if (-not (Test-Path $ffmpegExe)) { throw "No FFmpeg at '$ffmpegExe'. Give its folder with -FFmpeg." }
if (-not ((& $ffmpegExe -hide_banner -h filter=gfxcapture) -match 'dup_frames')) {
    throw "This FFmpeg cannot record the screen without drivers (gfxcapture with dup_frames is missing)."
}

$version = ([xml](Get-Content $project -Raw)).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
$stage = Join-Path $Output 'AgoyRecorder'
$zip = Join-Path $Output "AgoyRecorder-$version.zip"
if (Test-Path $stage) { Remove-Item -Recurse -Force $stage }
if (Test-Path $zip) { Remove-Item -Force $zip }

dotnet publish $project -c Release -r win-x64 --self-contained -o $stage -nologo -v quiet `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none
if ($LASTEXITCODE) { throw 'The application could not be built.' }

$own = New-Item -ItemType Directory -Force (Join-Path $stage 'ffmpeg')
Copy-Item $ffmpegExe $own
foreach ($file in 'LICENSE', 'README.txt') {
    Copy-Item (Join-Path $FFmpeg $file) $own       # FFmpeg's licence (GPL) travels with it
}

@"
Agoy Recorder $version

Unpack this folder anywhere you may write to (not "Program Files") and run AgoyRecorder.exe.
Nothing needs to be installed. It needs Windows 11.

If Windows says it "protected your PC", choose "More info", then "Run anyway":
the program is not signed.

Your settings (settings.json) and the logs (logs\) are kept in this folder, so they travel with it.
Recordings go to the AgoyRecorder folder in your Videos unless you choose another in the settings.

The ffmpeg folder holds FFmpeg, which has its own licence; see the files there.
"@ | Set-Content -Encoding utf8 (Join-Path $stage 'Read me.txt')

# tar, which comes with Windows, packs a large file much faster than Compress-Archive.
tar.exe -a -c -f $zip -C $Output 'AgoyRecorder'
if ($LASTEXITCODE) { throw 'The zip could not be written.' }

'{0}  ({1:N0} MB)' -f $zip, ((Get-Item $zip).Length / 1MB)
