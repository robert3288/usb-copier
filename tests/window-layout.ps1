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
        'ProgressLabel','ProgressMeasure','ProgressBar','FormatSummary','CancelJobButton','FormatOnlyButton','CopyButton')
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
        @('ProgressLabel','FormatSummary'),
        @('ProgressMeasure','ProgressBar'),
        @('ConcurrencyTopLabel','ConcurrencyComboBox','AlertButton','CancelJobButton','FormatOnlyButton','CopyButton'))) {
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
    (Find-Control 'ProgressLabel').Text = 'Copying to D: and E:'
    (Find-Control 'ProgressMeasure').Text = '4.3 of 4.8 GB copied (88%)'
    $summary = Find-Control 'FormatSummary'
    $summary.Text = 'Drives formatted: 2 of 2'
    $cancel = Find-Control 'CancelJobButton'
    $sound = Find-Control 'AlertButton'
    $status = Find-Control 'ProgressLabel'
    $bar = Find-Control 'ProgressBar'
    $measure = Find-Control 'ProgressMeasure'
    Check-Layout
    if ($sound.Parent -ne $cancel.Parent -or $sound.Top -ne $cancel.Top -or $sound.Right -gt $cancel.Left) {
        throw 'Settings and actions are not on the same toolbar row.'
    }
    if ($status.Parent -ne $summary.Parent -or $status.Top -ge $summary.Top -or
        $status.Parent.Parent -ne $bar.Parent -or $bar.Parent -ne $measure.Parent -or
        $status.Parent.Right -gt $bar.Left -or $bar.Right -gt $measure.Left) {
        throw 'Progress bar and byte count are not inline with the status stack.'
    }
    $form.Size = $form.MinimumSize
    Check-Layout
    $status.Text = 'Copying to D:, E:, and F: · Formatting G:'
    Check-Layout
    $status.Text = 'Copying to D: and E:'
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
    $buildResults = $formType.GetMethod('BuildResultsDialog', [Reflection.BindingFlags]'Instance, NonPublic')
    $dialogArgs = [object[]]::new(1)
    $dialogArgs[0] = [string[]] @('D: formatted successfully.', 'E: formatted successfully.')
    $dialog = $buildResults.Invoke($form, $dialogArgs)
    try {
        if ($dialog.Text -cne 'USB Copier Results' -or $dialog.Icon.Handle -ne $form.Icon.Handle) {
            throw 'The results window title or USB icon does not match.'
        }
        $body = $dialog.Controls.Find('ResultsText', $true)[0]
        $close = $dialog.Controls.Find('CloseResults', $true)[0]
        if (-not $body.ReadOnly -or $body.Text -ne ($dialogArgs[0] -join ("`r`n" + "`r`n")) -or
            $body.Font.SizeInPoints -lt 11 -or $close.Font.SizeInPoints -lt 12 -or
            $close -ne $dialog.AcceptButton -or $close -ne $dialog.CancelButton) {
            throw 'The results text, larger font, or Enter/Esc behavior does not match.'
        }
        foreach ($size in @($dialog.Size, $dialog.MinimumSize)) {
            $dialog.Size = $size
            Layout-Tree $dialog
            $buttonBottom = $close.Bottom + $close.Parent.Top + $close.Parent.Parent.Top
            $buttonRight = $close.Right + $close.Parent.Left + $close.Parent.Parent.Left
            if (-not $close.Parent.ClientRectangle.Contains($close.Bounds) -or
                $buttonBottom -gt ($dialog.ClientSize.Height - 8) -or
                $buttonRight -gt ($dialog.ClientSize.Width - 8) -or $close.Width -lt 90 -or $close.Height -lt 32) {
                throw "Close is clipped or too close to a dialog edge at $($dialog.Size)."
            }
        }
    } finally {
        $dialog.Dispose()
    }
    Write-Output 'Window layout passed: default, minimum, and enlarged sizes; no drive operations invoked.'
} finally {
    $form.Dispose()
}
