$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$appPath = Join-Path $project 'usb\bin\Release\usb-copier.exe'
$assembly = [Reflection.Assembly]::LoadFrom($appPath)
$form = $assembly.GetType('usb.Form1', $true)
$targetType = $form.GetNestedType('TargetVolume', [Reflection.BindingFlags]::NonPublic)
$preflight = $form.GetMethod('Preflight', [Reflection.BindingFlags]'Static, NonPublic')

function Get-Plan([string[]] $Sources, [switch] $FormatOnly) {
    $inputs = [object[]]::new(6)
    $inputs[0] = [Array]::CreateInstance($targetType, 0)
    $inputs[1] = $Sources
    $inputs[2] = 'NTFS'
    $inputs[3] = 'A&^'
    $inputs[4] = [bool] $FormatOnly
    $inputs[5] = [Threading.CancellationToken]::None
    $preflight.Invoke($null, $inputs)
}

function Assert-PlanFailure([string[]] $Sources, [string] $MessageFragment) {
    try {
        $null = Get-Plan -Sources $Sources
    } catch {
        if ($_.Exception.ToString().Contains($MessageFragment)) { return }
        throw
    }
    throw "Expected preflight error was not raised: $MessageFragment"
}

$tmp = Join-Path ([IO.Path]::GetTempPath()) ('usb-copier-test-' + [Guid]::NewGuid().ToString('N'))
try {
    $bundle = Join-Path $tmp 'Bundle'
    $nested = Join-Path $bundle 'Nested'
    $empty = Join-Path $bundle 'Empty'
    $first = Join-Path $tmp 'First'
    $second = Join-Path $tmp 'Second'
    foreach ($folder in @($nested, $empty, $first, $second)) {
        $null = New-Item -ItemType Directory -Path $folder -Force
    }
    Set-Content -Path (Join-Path $nested 'Example.txt') -Value 'example' -Encoding ASCII
    $a = Join-Path $first 'Same.txt'
    $b = Join-Path $second 'same.txt'
    Set-Content -Path $a -Value 'a' -Encoding ASCII
    Set-Content -Path $b -Value 'b' -Encoding ASCII

    $paths = @(Get-Plan -Sources @($bundle) | ForEach-Object { $_.RelativePath } | Sort-Object)
    $expected = @('Bundle', 'Bundle\Empty', 'Bundle\Nested', 'Bundle\Nested\Example.txt') | Sort-Object
    if (($paths -join '|') -cne ($expected -join '|')) {
        throw "Nested/empty folder plan mismatch: $($paths -join ', ')"
    }

    Assert-PlanFailure -Sources @() -MessageFragment 'Add files or folders'
    Assert-PlanFailure -Sources @($a, $b) -MessageFragment 'same USB path'
    if (@(Get-Plan -Sources @() -FormatOnly).Count -ne 0) {
        throw 'Format-only plan was not empty.'
    }

    $junction = Join-Path $bundle 'Link'
    $null = New-Item -ItemType Junction -Path $junction -Target $first
    try {
        Assert-PlanFailure -Sources @($bundle) -MessageFragment 'redirected files or folders'
    } finally {
        [IO.Directory]::Delete($junction)
    }
    Write-Output 'Source preflight passed: no sources, nested and empty folders, path collision, junction, format-only planning.'
} finally {
    if (Test-Path -LiteralPath $tmp) { Remove-Item -LiteralPath $tmp -Recurse -Force }
}
