param(
    [switch]$Test,
    [switch]$LiveTest
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

function Invoke-Checked([string]$Program, [string[]]$Arguments) {
    & $Program @Arguments
    if ($LASTEXITCODE -ne 0) { throw "Command failed ($LASTEXITCODE): $Program" }
}

$root = $PSScriptRoot
$src = Join-Path $root 'src'
$tests = Join-Path $root 'tests'
$dist = Join-Path $root 'dist'
$build = Join-Path $root 'build'
$testOut = Join-Path $build 'tests'
$windows = [Environment]::GetFolderPath('Windows')
$csc = Join-Path $windows 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $csc)) { throw '64-bit .NET Framework C# compiler not found.' }

$gac = Join-Path $windows 'Microsoft.NET\assembly\GAC_MSIL'
$uiaRefs = @('UIAutomationClient', 'UIAutomationTypes', 'WindowsBase') | ForEach-Object {
    $path = Join-Path $gac "$_\v4.0_4.0.0.0__31bf3856ad364e35\$_.dll"
    if (-not (Test-Path -LiteralPath $path)) { throw "Missing .NET Framework assembly: $path" }
    '/reference:' + $path
}

New-Item -ItemType Directory -Force -Path $build, $dist | Out-Null

$iconTool = Join-Path $build 'generate_icon.exe'
$iconFile = Join-Path $build 'app.ico'
$stageExe = Join-Path $build 'ClashTaskbarStatus.exe'
$outExe = Join-Path $dist 'ClashTaskbarStatus.exe'
$cscCommon = @('/nologo', '/codepage:65001', '/platform:x64')

Invoke-Checked $csc ($cscCommon + @(
    '/reference:System.Drawing.dll',
    ('/out:' + $iconTool),
    (Join-Path $root 'tools\GenerateIcon.cs')
))
Invoke-Checked $iconTool @($iconFile)

$appSources = @(
    'ClashStatus.cs',
    'ClashProbe.cs',
    'TaskbarLocator.cs',
    'FlagRenderer.cs',
    'StatusRenderer.cs',
    'StatusOverlayWindow.cs',
    'Autostart.cs',
    'AppSettings.cs',
    'Program.cs'
) | ForEach-Object { Join-Path $src $_ }

$appArgs = $cscCommon + @(
    '/target:winexe',
    '/optimize+',
    ('/out:' + $stageExe),
    '/reference:System.Windows.Forms.dll',
    '/reference:System.Drawing.dll',
    '/reference:System.Web.Extensions.dll',
    ('/win32icon:' + $iconFile)
) + $uiaRefs + $appSources

Invoke-Checked $csc $appArgs

try {
    Copy-Item -LiteralPath $stageExe -Destination $outExe -Force -ErrorAction Stop
} catch {
    $backupExe = Join-Path $build ('ClashTaskbarStatus.running.' + [DateTime]::Now.ToString('yyyyMMddHHmmss') + '.exe')
    Move-Item -LiteralPath $outExe -Destination $backupExe -Force
    Copy-Item -LiteralPath $stageExe -Destination $outExe -Force
    Write-Host "Moved running exe to $backupExe; restart ClashTaskbarStatus.exe to apply the new build."
}
Write-Host "Build complete: $outExe"

if ($Test -or $LiveTest) {
    New-Item -ItemType Directory -Force -Path $testOut | Out-Null

    Invoke-Checked $csc ($cscCommon + @(
        '/reference:System.Drawing.dll',
        '/reference:System.Web.Extensions.dll',
        ('/out:' + (Join-Path $testOut 'clash_status_test.exe')),
        (Join-Path $src 'ClashStatus.cs'),
        (Join-Path $tests 'clash_status_test.cs')
    ))

    Invoke-Checked $csc ($cscCommon + @(
        '/reference:System.Windows.Forms.dll',
        '/reference:System.Drawing.dll',
        ('/out:' + (Join-Path $testOut 'taskbar_layout_test.exe'))
    ) + $uiaRefs + @(
        (Join-Path $src 'TaskbarLocator.cs'),
        (Join-Path $tests 'taskbar_layout_test.cs')
    ))

    Invoke-Checked $csc ($cscCommon + @(
        '/reference:System.Drawing.dll',
        '/reference:System.Web.Extensions.dll',
        ('/out:' + (Join-Path $testOut 'renderer_test.exe')),
        (Join-Path $src 'ClashStatus.cs'),
        (Join-Path $src 'FlagRenderer.cs'),
        (Join-Path $src 'StatusRenderer.cs'),
        (Join-Path $tests 'renderer_test.cs')
    ))

    Invoke-Checked $csc ($cscCommon + @(
        ('/out:' + (Join-Path $testOut 'autostart_test.exe')),
        (Join-Path $src 'Autostart.cs'),
        (Join-Path $tests 'autostart_test.cs')
    ))

    Invoke-Checked $csc ($cscCommon + @(
        '/reference:System.Drawing.dll',
        '/reference:System.Web.Extensions.dll',
        ('/out:' + (Join-Path $testOut 'live_probe_test.exe')),
        (Join-Path $src 'ClashStatus.cs'),
        (Join-Path $src 'ClashProbe.cs'),
        (Join-Path $tests 'live_probe_test.cs')
    ))

    foreach ($name in @('clash_status_test.exe', 'taskbar_layout_test.exe', 'renderer_test.exe', 'autostart_test.exe')) {
        Invoke-Checked (Join-Path $testOut $name) @()
    }
    Write-Host 'All isolated unit tests passed.'

    if ($LiveTest) {
        Invoke-Checked (Join-Path $testOut 'live_probe_test.exe') @('--live')
    }
}
