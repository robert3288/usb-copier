$ErrorActionPreference = 'Stop'
$appPath = Join-Path (Split-Path -Parent $PSScriptRoot) 'usb\bin\Release\usb-copier.exe'
$formType = [Reflection.Assembly]::LoadFrom($appPath).GetType('usb.Form1', $true)
$form = [Activator]::CreateInstance($formType)

function Find-Control([string] $Name) {
    $matches = $form.Controls.Find($Name, $true)
    if ($matches.Length -ne 1) { throw "Expected one control named $Name." }
    return $matches[0]
}

function Layout-Tree($Control) {
    $Control.PerformLayout()
    foreach ($child in $Control.Controls) { Layout-Tree $child }
}

function Check-Layout {
    Layout-Tree $form
    $names = @('SourceButton','AddFolderButton','RemoveSourceButton','ClearSourcesButton',
        'SourceList','FileSystemLabel','FileSystemComboBox','LabelLabel','LabelTextBox','RefreshDrivesButton',
        'DestinationCheckedListBox','ConcurrencyTopLabel','ConcurrencyComboBox','AlertButton',
        'ProgressLabel','ProgressBar','CancelJobButton','FormatOnlyButton','CopyButton')
    foreach ($name in $names) {
        $control = Find-Control $name
        if (-not $control.Parent.ClientRectangle.Contains($control.Bounds)) {
            throw "$name is clipped at $($form.Size): $($control.Bounds) in $($control.Parent.ClientRectangle)"
        }
        if ($control -is [Windows.Forms.Button] -or $control -is [Windows.Forms.Label]) {
            $preferred = $control.GetPreferredSize([Drawing.Size]::Empty)
            if ($control.Width -lt $preferred.Width -or $control.Height -lt $preferred.Height) {
                throw "$name is smaller than its caption at $($form.Size): $($control.Size) instead of $preferred"
            }
        }
    }
    foreach ($group in @(
        @('SourceButton','AddFolderButton','RemoveSourceButton','ClearSourcesButton'),
        @('FileSystemLabel','FileSystemComboBox','LabelLabel','LabelTextBox','RefreshDrivesButton'),
        @('ProgressLabel','ProgressBar'),
        @('CancelJobButton','FormatOnlyButton','CopyButton'))) {
        for ($i = 0; $i -lt $group.Count; $i++) {
            $a = Find-Control $group[$i]
            for ($k = $i + 1; $k -lt $group.Count; $k++) {
                $b = Find-Control $group[$k]
                if ($a.Parent -eq $b.Parent -and $a.Bounds.IntersectsWith($b.Bounds)) {
                    throw "$($a.Name) overlaps $($b.Name) at $($form.Size)."
                }
            }
        }
    }
}

try {
    # Do not show the form: its Load event discovers drives and can prompt for elevation.
    Check-Layout
    $form.Size = $form.MinimumSize
    Check-Layout
    $sourceAtMinimum = (Find-Control 'SourceList').Size
    $destAtMinimum = (Find-Control 'DestinationCheckedListBox').Size
    $form.Size = [Drawing.Size]::new($form.Width + 280, $form.Height + 210)
    Check-Layout
    foreach ($entry in @( @{ Name = 'SourceList'; Minimum = $sourceAtMinimum },
                           @{ Name = 'DestinationCheckedListBox'; Minimum = $destAtMinimum } )) {
        $size = (Find-Control $entry.Name).Size
        if ($size.Width -le $entry.Minimum.Width -or $size.Height -le $entry.Minimum.Height) {
            throw "$($entry.Name) did not grow with the form."
        }
    }
    Write-Output 'Window layout passed: default, minimum, and enlarged sizes; no drive operations invoked.'
} finally {
    $form.Dispose()
}
