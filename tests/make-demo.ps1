[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$project = Split-Path $PSScriptRoot -Parent
$example = Join-Path $project 'docs/example'
New-Item -ItemType Directory -Force $example | Out-Null
Add-Type -AssemblyName System.Drawing
Add-Type -Path (Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/WPF/System.Speech.dll')
$voice = New-Object System.Speech.Synthesis.SpeechSynthesizer
$work = Join-Path $env:TEMP ("ThisBit-Demo-" + [Guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory $work | Out-Null
$previous = $env:THISBIT_TEST_WAV
try {
    $env:THISBIT_TEST_WAV = Join-Path $work 'speech.wav'
    $voice.SelectVoice('Microsoft Zira Desktop')
    $voice.Rate = 2
    $voice.SetOutputToWaveFile($env:THISBIT_TEST_WAV)
    $voice.Speak('Opening this theme menu hides Save. Keep Save visible.')
    $voice.Dispose()
    $log = & (Join-Path $project 'build.ps1') -Test
    $line = $log | Where-Object { $_ -like 'Synthetic session: *' } | Select-Object -Last 1
    if (!$line) { throw 'Missing fixture session' }
    $sessionDir = $line.Substring('Synthetic session: '.Length)
} finally { $voice.Dispose(); $env:THISBIT_TEST_WAV = $previous }
$session = Get-Content -Raw -LiteralPath (Join-Path $sessionDir 'session.json') | ConvertFrom-Json
$frames = @($session.Notes | ForEach-Object { $_.Frames } | ForEach-Object { $_ })
Copy-Item -LiteralPath (Join-Path $sessionDir 'recording.mp4') -Destination (Join-Path $example 'walkthrough.mp4')
Copy-Item -LiteralPath (Join-Path $sessionDir $frames[0].File) -Destination (Join-Path $example 'before.png')
Copy-Item -LiteralPath (Join-Path $sessionDir $frames[-1].File) -Destination (Join-Path $example 'after.png')

$font = New-Object Drawing.Font('Segoe UI',15,[Drawing.FontStyle]::Bold)
$caption = New-Object Drawing.Font('Segoe UI',13)
$ink = New-Object Drawing.SolidBrush([Drawing.Color]::FromArgb(28,48,52))
$accent = New-Object Drawing.SolidBrush([Drawing.Color]::FromArgb(0,105,90))
for ($i=0; $i -lt 3; $i++) {
    $board = New-Object Drawing.Bitmap(1080,398)
    $g = [Drawing.Graphics]::FromImage($board)
    $g.Clear([Drawing.Color]::White)
    $g.TextRenderingHint = [Drawing.Text.TextRenderingHint]::AntiAliasGridFit
    $g.DrawString('Your desktop', $font, $ink, 18, 12)
    $g.DrawString('What the agent receives', $font, $ink, 550, 12)
    $inputName = if ($i -eq 0) {'before.png'} else {'after.png'}
    $markName = if ($i -le 1) {'before.png'} else {'after.png'}
    $left = [Drawing.Image]::FromFile((Join-Path $sessionDir $inputName))
    $right = [Drawing.Image]::FromFile((Join-Path $example $markName))
    $g.DrawImage($left, 18, 60, 512, 295)
    $g.DrawImage($right, 550, 60, 512, 295)
    $left.Dispose(); $right.Dispose()
    $msg = if ($i -le 1) { 'Opening this theme menu hides Save.' } else { 'Keep Save visible.' }
    $g.DrawString($msg, $caption, $accent, 550, 365)
    $board.Save((Join-Path $work ("board"+$i+".png")),[Drawing.Imaging.ImageFormat]::Png)
    $g.Dispose(); $board.Dispose()
}
$font.Dispose(); $caption.Dispose(); $ink.Dispose(); $accent.Dispose()
$ffmpeg = Join-Path $env:LOCALAPPDATA 'ThisBitRightHere/tools/ffmpeg.exe'
if (!(Test-Path -LiteralPath $ffmpeg)) {$ffmpeg=(Get-Command ffmpeg.exe).Source}
& $ffmpeg -hide_banner -loglevel error -y -framerate 0.8 -i (Join-Path $work 'board%d.png') -vf 'split[a][b];[a]palettegen[p];[b][p]paletteuse' -loop 0 (Join-Path $project 'docs/walkthrough.gif')
if ($LASTEXITCODE) { throw 'Demo GIF generation failed' }
Write-Output "Generated public demo from synthetic session $sessionDir"
