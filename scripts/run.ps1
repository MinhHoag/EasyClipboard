param([switch]$NoBuild, [switch]$StartReceiving)
$ErrorActionPreference = 'Stop'
$activation = $null
if ([Threading.EventWaitHandle]::TryOpenExisting('Local\EasyClipboard.Activate', [ref]$activation)) {
    try { [void]$activation.Set() }
    finally { $activation.Dispose() }
    return
}
$receiver = $null
if ([Threading.Mutex]::TryOpenExisting('Local\EasyClipboard.Receiver', [ref]$receiver)) {
    $receiver.Dispose()
    Write-Host 'EasyClipboard is already running. Open it from the system tray, or quit it there before rebuilding.'
    return
}
$projectRoot = Split-Path -Parent $PSScriptRoot
$localDotnet = Join-Path $projectRoot '.tools\dotnet\dotnet.exe'
$dotnetCommand = if (Test-Path -LiteralPath $localDotnet) { $localDotnet } else { 'dotnet' }
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE = '1'
$env:DOTNET_GENERATE_ASPNET_CERTIFICATE = 'false'
$env:DOTNET_CLI_HOME = Join-Path $projectRoot '.tools\cli-home'
$env:NUGET_PACKAGES = Join-Path $projectRoot '.tools\packages'
if (-not $NoBuild) {
    # Small splash while building, so a CMD launch or tray restart doesn't look like nothing happened.
    Add-Type -AssemblyName System.Windows.Forms, System.Drawing
    $appearance = Get-Content -LiteralPath (Join-Path $env:LOCALAPPDATA 'EasyClipboard\appearance.txt') -ErrorAction SilentlyContinue
    $light = $appearance -eq 'Light' -or ($appearance -eq 'System' -and
        (Get-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize' -ErrorAction SilentlyContinue).AppsUseLightTheme -ne 0)
    $splash = New-Object Windows.Forms.Form -Property @{
        FormBorderStyle = 'None'; StartPosition = 'CenterScreen'; Size = New-Object Drawing.Size 360, 110
        ShowInTaskbar = $false; TopMost = $true
        BackColor = if ($light) { [Drawing.Color]::FromArgb(226, 226, 226) } else { [Drawing.Color]::FromArgb(29, 29, 29) }
    }
    $script:frame = 0
    # Windows PowerShell 5.1 (.NET Framework) corrupts 256 px PNG-compressed .ico frames in Icon.ToBitmap(),
    # so read the 256 px PNG entry directly from the ICO directory header.
    $appIconMode = (Get-Content -LiteralPath (Join-Path $env:LOCALAPPDATA 'EasyClipboard\app-icon.txt') -ErrorAction SilentlyContinue | Select-Object -First 1)
    $useLightIcon = $appIconMode -eq 'Light' -or ($appIconMode -eq 'Match theme' -and $light)
    $splashIco = Join-Path $projectRoot ($(if ($useLightIcon) { 'assets\tray-light-active.ico' } else { 'assets\easyclipboard.ico' }))
    $icoBytes = [IO.File]::ReadAllBytes($splashIco)
    $icoCount = [BitConverter]::ToUInt16($icoBytes, 4)
    $iconStream = $null; $iconBmp = $null
    for ($i = 0; $i -lt $icoCount; $i++) {
        $entry = 6 + $i * 16
        if ($icoBytes[$entry] -eq 0) {
            $len = [BitConverter]::ToInt32($icoBytes, $entry + 8)
            $off = [BitConverter]::ToInt32($icoBytes, $entry + 12)
            $iconStream = New-Object IO.MemoryStream (,$icoBytes[$off..($off + $len - 1)])
            $iconBmp = [Drawing.Image]::FromStream($iconStream)
            break
        }
    }
    $textColor = if ($light) { [Drawing.Color]::FromArgb(25, 25, 25) } else { [Drawing.Color]::White }
    $dim = if ($light) { [Drawing.Color]::FromArgb(190, 190, 190) } else { [Drawing.Color]::FromArgb(70, 70, 70) }
    $lit = $textColor # white on dark; dark on the light theme, where white would vanish
    $titleFont = New-Object Drawing.Font 'Segoe UI Semibold', 12
    $canvas = New-Object Windows.Forms.Panel -Property @{ Dock = 'Fill' }
    # Double buffering stops the dots flickering as they repaint.
    $canvas.GetType().GetProperty('DoubleBuffered', [Reflection.BindingFlags]'Instance,NonPublic').SetValue($canvas, $true)
    $canvas.Add_Paint({
        param($sender, $e)
        $g = $e.Graphics; $g.SmoothingMode = 'AntiAlias'; $g.InterpolationMode = 'HighQualityBicubic'; $g.PixelOffsetMode = 'HighQuality'
        if ($iconBmp) { $g.DrawImage($iconBmp, 28, 27, 56, 56) }
        [Windows.Forms.TextRenderer]::DrawText($g, 'Starting EasyClipboard', $titleFont, (New-Object Drawing.Point 106, 30), $textColor)
        # Five dots light up left to right, then start over, like a clip travelling across.
        $step = [int][Math]::Floor($script:frame / 4) % 7
        for ($i = 0; $i -lt 5; $i++) {
            $on = $i -lt $step # step 6 holds all five lit for a beat
            $brush = New-Object Drawing.SolidBrush ($(if ($on) { $lit } else { $dim }))
            $g.FillEllipse($brush, 110 + $i * 22, 68, 11, 11); $brush.Dispose()
        }
    })
    $splash.Controls.Add($canvas)
    $splash.Show()
    $project = Join-Path $projectRoot 'src\EasyClipboard\EasyClipboard.csproj'
    $build = Start-Process -FilePath $dotnetCommand -NoNewWindow -PassThru -ArgumentList @(
        'build', "`"$project`"", '-c', 'Release', '-m:1', '-nodeReuse:false', '--nologo')
    $null = $build.Handle # keeps ExitCode available after exit
    while (-not $build.HasExited) { $script:frame++; $canvas.Invalidate(); [Windows.Forms.Application]::DoEvents(); Start-Sleep -Milliseconds 50 }
    $splash.Close(); if ($iconBmp) { $iconBmp.Dispose() }; if ($iconStream) { $iconStream.Dispose() }; $titleFont.Dispose()
    if ($build.ExitCode -ne 0) {
        # A tray restart has no visible console, so say it out loud.
        [void][Windows.Forms.MessageBox]::Show('EasyClipboard did not build. Run Start EasyClipboard.cmd to see the errors.', 'EasyClipboard')
        throw 'Build failed.'
    }
}
$application = Join-Path $projectRoot 'src\EasyClipboard\bin\Release\net10.0-windows10.0.22621.0\EasyClipboard.exe'
if (Test-Path -LiteralPath $localDotnet) { $env:DOTNET_ROOT = Split-Path -Parent $localDotnet }
$env:EASYCLIPBOARD_SOURCE_ROOT = $projectRoot
if ($StartReceiving) {
    Start-Process -FilePath $application -WorkingDirectory $projectRoot -ArgumentList '--start-receiving'
} else {
    Start-Process -FilePath $application -WorkingDirectory $projectRoot
}
