param([string] $Version)
$ErrorActionPreference = 'Stop'
if (!$Version) {
    $versionPath = Join-Path $PSScriptRoot '..\VERSION'
    if (Test-Path -LiteralPath $versionPath) {
        $Version = (Get-Content -LiteralPath $versionPath -Raw).Trim()
    }
}
if ($Version -and $Version -notmatch '^\d+\.\d+\.\d+(?:-beta\.[1-9]\d*)?$') {
    throw 'Invalid Better Screenshot version.'
}
$buildDir = Join-Path $PSScriptRoot 'dist'
New-Item -ItemType Directory -Path $buildDir -Force | Out-Null
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$output = Join-Path $buildDir 'BetterScreenshot.exe'
$sources = @((Join-Path $PSScriptRoot 'Common.cs'), (Join-Path $PSScriptRoot 'BetterScreenshot.cs'))
if ($Version) {
    $fileVersion = "$($Version.Split('-')[0]).0"
    $versionSource = Join-Path $buildDir 'VersionInfo.g.cs'
    @"
[assembly: System.Reflection.AssemblyVersion("$fileVersion")]
[assembly: System.Reflection.AssemblyFileVersion("$fileVersion")]
[assembly: System.Reflection.AssemblyInformationalVersion("$Version")]
"@ | Set-Content -LiteralPath $versionSource -Encoding UTF8
    $sources += $versionSource
}
& $csc /nologo /target:winexe /platform:anycpu /optimize+ /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Core.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll "/out:$output" "/win32icon:$PSScriptRoot\AppIcon.ico" "/resource:$PSScriptRoot\CaptureCrosshair.cur,CaptureCrosshair.cur" @sources
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
$start = New-Object Diagnostics.ProcessStartInfo
$start.FileName = $output
$start.Arguments = '--self-test'
$start.UseShellExecute = $false
$start.CreateNoWindow = $true
$process = [Diagnostics.Process]::Start($start)
if (!$process.WaitForExit(10000) -or $process.ExitCode -ne 0) { throw 'Self-test failed' }
Write-Output $output
