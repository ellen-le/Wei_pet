param(
    [string]$AssetDirectory = (Join-Path $PSScriptRoot '../assets/yui/anime'),
    [string]$OutputPath = (Join-Path $PSScriptRoot '小唯桌宠.exe')
)

$ErrorActionPreference = 'Stop'
$framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
if (-not (Test-Path -LiteralPath (Join-Path $framework 'csc.exe'))) {
    $framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework/v4.0.30319'
}
$compiler = Join-Path $framework 'csc.exe'
$source = Join-Path $PSScriptRoot 'YuiPet.cs'
$hairSource = Join-Path $PSScriptRoot 'HairMotion.cs'
$target = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputPath)
$references = 'WindowsBase', 'PresentationCore', 'PresentationFramework' | ForEach-Object {
    '/reference:' + (Join-Path $framework "WPF/$_.dll")
}
$references += '/reference:' + (Join-Path $framework 'System.Xaml.dll')

$names = @('idle.png', 'walk-right.png', 'walk-left.png')
$walkWeight = @('walk-weight-right.png', 'walk-weight-left.png')
$runSheets = @('run-right.png', 'run-left.png')
$walkCounts = @{}
$bridges = @('react-lead.png', 'shy-out.png', 'react-out.png', 'guitar-in.png', 'guitar-out.png')
$outfitClips = @('shopping.png', 'onion.png', 'tender-look.png', 'door.png')
$gestureSheets = @('turn.png', 'shy.png', 'react.png', 'guitar.png', 'lookback.png', 'greet-sequence.png', 'blink-sequence.png', 'tearful.png') + $bridges + $outfitClips
foreach ($optional in @('greet.png', 'blink.png') + $gestureSheets + $walkWeight + $runSheets) {
    if (Test-Path -LiteralPath (Join-Path $AssetDirectory $optional) -PathType Leaf) {
        $names += $optional
    }
}
Add-Type -AssemblyName System.Drawing
$resources = foreach ($name in $names) {
    $path = (Resolve-Path -LiteralPath (Join-Path $AssetDirectory $name)).ProviderPath
    $image = [Drawing.Image]::FromFile($path)
    try {
        if ($name -eq 'idle.png') {
            $frameWidth = $image.Width
            $frameHeight = $image.Height
        }
        if ($gestureSheets -contains $name -or $name -like 'walk-*' -or $runSheets -contains $name) {
            $count = [int][Math]::Floor($image.Width / $frameWidth)
            if ($name -in 'walk-left.png','walk-right.png') { $walkCounts[$name] = $count }
            $pairedGait = $name.Replace('walk-weight-', 'walk-')
            $contactWeight = $walkWeight -contains $name -and $walkCounts[$pairedGait] -eq 24
            if ($contactWeight -and $count -notin 6,9) { throw "$name 的 24 帧步态须配 6 或 9 帧起停姿势。" }
            if ($runSheets -contains $name -and $count -ne 24) { throw "$name 须包含完整的 24 帧跑步循环。" }
            if ($name -eq 'tearful.png' -and $count -ne 16) { throw "$name 须包含 16 个表情姿势。" }
            if ($name -eq 'door.png' -and $count -lt 14) { throw "$name 须包含至少 14 个开门姿势。" }
            $minimum = if ($contactWeight) { 6 } elseif ($walkWeight -contains $name) { 11 } elseif ($name -like 'walk-*') { 8 } elseif ($outfitClips -contains $name) { 6 } elseif ($bridges -contains $name) { 2 } elseif ($name -like '*-sequence.png') { 3 } else { 4 }
            if ($count -lt $minimum -or $image.Width % $frameWidth -ne 0) {
                throw "$name 须包含至少 $minimum 个完整的横排动作帧，每帧宽 $frameWidth 像素。"
            }
        } else {
            $count = 1
        }
        if ($image.Width -ne $count * $frameWidth -or $image.Height -ne $frameHeight) {
            throw "$name 的画布应为 $($count * $frameWidth) × $frameHeight 像素。"
        }
    } finally {
        $image.Dispose()
    }
    "/resource:$path,$name"
}

# Opt the .NET Framework WPF application into per-monitor DPI changes during dragging.
$manifest = [IO.Path]::GetTempFileName()
try {
    [IO.File]::WriteAllText($manifest, @"
<?xml version="1.0" encoding="UTF-8" standalone="yes"?>
<assembly xmlns="urn:schemas-microsoft-com:asm.v1" manifestVersion="1.0">
  <assemblyIdentity name="WeiMusice.YuiAnimeWalker" version="1.0.0.0" type="win32" />
  <application xmlns="urn:schemas-microsoft-com:asm.v3">
    <windowsSettings>
      <dpiAware xmlns="http://schemas.microsoft.com/SMI/2005/WindowsSettings">true/pm</dpiAware>
      <dpiAwareness xmlns="http://schemas.microsoft.com/SMI/2016/WindowsSettings">PerMonitorV2,PerMonitor</dpiAwareness>
    </windowsSettings>
  </application>
</assembly>
"@)
    & $compiler /nologo /codepage:65001 /target:winexe /platform:anycpu /optimize+ $references $resources "/win32manifest:$manifest" "/out:$target" $source $hairSource
    if ($LASTEXITCODE -ne 0) { throw "Compiler exited with code $LASTEXITCODE." }
} finally {
    [IO.File]::Delete($manifest)
}
Get-Item -LiteralPath $target
