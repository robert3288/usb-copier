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
        'SelectAllDrivesButton','DestinationCheckedListBox','ConcurrencyTopLabel','ConcurrencyComboBox','AlertButton',
        'ProgressLabel','ProgressMeasure','ProgressBar','FormatSummary','CancelJobButton','FormatOnlyButton','CopyButton')
    foreach ($name in $names) {
        $control = Find-Control $name
        if (-not $control.Parent.ClientRectangle.Contains($control.Bounds)) {
            throw "$name is clipped at $($form.Size): $($control.Bounds) in $($control.Parent.ClientRectangle)"
        }
        if ($control -is [Windows.Forms.Button] -or $control -is [Windows.Forms.Label]) {
            $preferred = $control.GetPreferredSize([Drawing.Size]::Empty)
            $allowsEllipsis = $control -is [Windows.Forms.Label] -and $control.AutoEllipsis
            if ((-not $allowsEllipsis -and $control.Width -lt $preferred.Width) -or $control.Height -lt $preferred.Height) {
                throw "$name is smaller than its caption at $($form.Size): $($control.Size) instead of $preferred"
            }
        }
    }
    $selectDrives = Find-Control 'SelectAllDrivesButton'
    $refreshDrives = Find-Control 'RefreshDrivesButton'
    $driveList = Find-Control 'DestinationCheckedListBox'
    $driveRow = $selectDrives.Parent
    if ($driveRow -ne $refreshDrives.Parent -or $driveRow.Parent -ne $driveList.Parent -or
        $selectDrives.Top -ne $refreshDrives.Top -or $selectDrives.Bottom -ne $refreshDrives.Bottom -or
        ($driveRow.Left + $selectDrives.Left) -ne $driveList.Left -or
        ($driveRow.Left + $refreshDrives.Right) -ne $driveList.Right -or $driveRow.Bottom -gt $driveList.Top) {
        throw "Drive buttons are not aligned with each other and the drive list at $($form.Size)."
    }
    $settings = @('ConcurrencyTopLabel','ConcurrencyComboBox','AlertButton') | ForEach-Object { Find-Control $_ }
    $actions = @('CancelJobButton','FormatOnlyButton','CopyButton') | ForEach-Object { Find-Control $_ }
    $rowCenter = $settings[2].Top + ($settings[2].Height / 2.0)
    foreach ($control in $settings) {
        if ($control.Parent -ne $settings[2].Parent -or
            [Math]::Abs($control.Top + ($control.Height / 2.0) - $rowCenter) -gt 1.0) {
            throw "$($control.Name) is not vertically centered in the settings row at $($form.Size)."
        }
    }
    $settingsBottom = ($settings | ForEach-Object { $_.Parent.Top + $_.Bottom } | Measure-Object -Maximum).Maximum
    foreach ($button in $actions) {
        if (($button.Parent.Top + $button.Top - $settingsBottom) -lt 8) {
            throw "$($button.Name) needs more separation below the settings row at $($form.Size)."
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
    $selectDrives = Find-Control 'SelectAllDrivesButton'
    $driveList = Find-Control 'DestinationCheckedListBox'
    $toggleSelection = $formType.GetMethod('ToggleDriveSelection', [Reflection.BindingFlags]'Instance, NonPublic')
    $syncSelection = $formType.GetMethod('UpdateDriveSelectionButton', [Reflection.BindingFlags]'Instance, NonPublic')
    if ($selectDrives.Enabled) { throw 'Select all must be disabled with no drives.' }
    1..20 | ForEach-Object { $null = $driveList.Items.Add("Synthetic drive $_", $false) }
    $null = $syncSelection.Invoke($form, [object[]]@(0))
    if (-not $selectDrives.Enabled -or $driveList.CheckedItems.Count -ne 0) { throw 'Mock drives must start unchecked.' }
    Check-Layout
    $originalSelectBounds = $selectDrives.Bounds
    $null = $toggleSelection.Invoke($form, [object[]]@($selectDrives, [EventArgs]::Empty))
    Check-Layout
    if ($driveList.CheckedItems.Count -ne 20 -or $selectDrives.Text -ne 'Clear selection' -or
        $selectDrives.Bounds -ne $originalSelectBounds) { throw 'Select all failed or the button resized.' }
    $driveList.SetItemChecked(0, $false)
    if ($selectDrives.Text -ne 'Select all drives') { throw 'Manual uncheck did not reset the caption.' }
    $driveList.SetItemChecked(0, $true)
    if ($selectDrives.Text -ne 'Clear selection') { throw 'Manual recheck did not update the caption.' }
    $null = $toggleSelection.Invoke($form, [object[]]@($selectDrives, [EventArgs]::Empty))
    if ($driveList.CheckedItems.Count -ne 0 -or $selectDrives.Text -ne 'Select all drives') { throw 'Clear selection failed.' }
    $driveList.Items.Clear()
    $null = $syncSelection.Invoke($form, [object[]]@(0))
    if ($selectDrives.Enabled) { throw 'Empty list must disable Select all.' }
    $progressPane = Find-Control 'ProgressPane'
    $controlsPane = Find-Control 'ControlsPane'
    if ($progressPane.Parent -ne $controlsPane.Parent -or $progressPane.Right -ge $controlsPane.Left -or
        $sound.Parent.Parent -ne $controlsPane -or $cancel.Parent.Parent -ne $controlsPane -or
        $sound.Parent.Bottom -gt $cancel.Parent.Top) {
        throw 'Progress and the two rows of controls are not split into left and right panes.'
    }
    if ($status.Parent -ne $progressPane -or $measure.Parent -ne $progressPane -or $bar.Parent -ne $progressPane -or
        $summary.Parent -ne $progressPane -or $bar.Left -ne 0 -or $bar.Width -ne $progressPane.ClientSize.Width -or
        $status.Bottom -gt $bar.Top -or $bar.Bottom -gt $summary.Top) {
        throw 'The bar does not span the entire progress pane between its captions.'
    }
    foreach ($windowSize in @($form.Size, $form.MinimumSize)) {
        $form.Size = $windowSize
        Check-Layout
        $originalTrack = $bar.Bounds
        $originalPaneWidth = $progressPane.Width
        foreach ($sample in @(
            @('Formatting E:', '0 of 4.8 GB copied (0%)', 'Drives formatted: 0 of 2'),
            @('Copying to D:, E:, and F: · Formatting G: · Labeling H:', '999.9 of 999.9 GB copied (99%)', 'Drives formatted: 15 of 16'),
            @('Formatting E:', '1 of 2 drives formatted', ''),
            @('Finished with errors', '', ''))) {
            $status.Text = $sample[0]
            $measure.Text = $sample[1]
            $summary.Text = $sample[2]
            Check-Layout
            if ($bar.Left -ne $originalTrack.Left -or $bar.Width -ne $originalTrack.Width -or
                $progressPane.Width -ne $originalPaneWidth) {
                throw "The track moved or changed width when the job status changed at $($form.Size)."
            }
        }
    }
    $status.Text = 'Copying to D: and E:'
    $measure.Text = '4.3 of 4.8 GB copied (88%)'
    $summary.Text = 'Drives formatted: 2 of 2'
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
    # Exercise a larger display-scale geometry, including the rightmost controls,
    # rather than validating only the runner's default window size.
    $form.Size = $form.MinimumSize
    $form.Scale([Drawing.SizeF]::new(1.25, 1.25))
    $status.Text = 'Copying to 8 drives · Formatting I:'
    $measure.Text = '12.0 of 27.0 GB copied (44%)'
    $summary.Text = 'Drives formatted: 8 of 9'
    Check-Layout
    $scaledTrack = $bar.Width
    $sound.Text = 'Sound: on'
    $status.Text = 'Copying to 9 drives'
    $measure.Text = '20.1 of 27.0 GB copied (74%)'
    Check-Layout
    if ($bar.Width -ne $scaledTrack) {
        throw 'Changing a caption or sound state affected the scaled progress track.'
    }
    Write-Output 'Window layout passed at multiple sizes and after simulated 125% scaling; no USB operations invoked.'
} finally {
    $form.Dispose()
}
