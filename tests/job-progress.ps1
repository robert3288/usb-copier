$ErrorActionPreference = 'Stop'
$appPath = Join-Path (Split-Path -Parent $PSScriptRoot) 'usb\bin\Release\usb-copier.exe'
$formType = [Reflection.Assembly]::LoadFrom($appPath).GetType('usb.Form1', $true)
$trackerType = $formType.GetNestedType('JobProgress', [Reflection.BindingFlags]::NonPublic)
$renderMethod = $formType.GetMethod('RenderProgress', [Reflection.BindingFlags]'Instance, NonPublic')
$form = [Activator]::CreateInstance($formType)

function Tracker([decimal] $Bytes, [bool] $FormatOnly) {
    $ctorArgs = [object[]]::new(3)
    $ctorArgs[0] = [string[]] @('D:\', 'E:\')
    $ctorArgs[1] = $Bytes
    $ctorArgs[2] = $FormatOnly
    [Activator]::CreateInstance($trackerType, $ctorArgs)
}
function Render($Tracker, [bool] $Canceled = $false, [bool] $Finished = $false) {
    $null = $renderMethod.Invoke($form, [object[]] @($Tracker.ReadSnapshot(), $Canceled, $Finished))
}
function Control([string] $Name) {
    $form.Controls.Find($Name, $true)[0]
}
function Verify($Actual, $Expected, [string] $Description) {
    if ($Actual -ne $Expected) { throw "$Description (got '$Actual', expected '$Expected')" }
}
try {
    $bar = Control 'ProgressBar'
    $status = Control 'ProgressLabel'
    $measure = Control 'ProgressMeasure'
    $summary = Control 'FormatSummary'

    $job = Tracker 4000 $false
    $job.SetStage('D:\', 'Formatting')
    Render $job
    Verify $bar.Value 0 'Formatting alone does not fill the byte bar'
    Verify $status.Text 'Formatting D:' 'Formatting drive is visible'
    $job.MarkFormatted('D:\')
    $job.SetStage('D:\', 'Copying')
    $job.SetStage('E:\', 'Formatting')
    $job.ReportBytes('D:\', [long] 3200)
    $job.ReportBytes('D:\', [long] 3200)
    Render $job
    Verify $bar.Value 400 'Repeated copy offsets are not added twice'
    Verify $status.Text 'Copying to D: · Formatting E:' 'Formatting and copying can be displayed together'
    Verify $summary.Text 'Drives formatted: 1 of 2' 'Formatted drive count is separate'
    $job.CommitFile('D:\', [long] 3200)
    $job.SetStage('E:\', 'Copying')
    $job.ReportBytes('E:\', [long] 400)
    Render $job
    Verify $status.Text 'Copying to D: and E:' 'Name both copying drives without a count shortcut'
    $job.SetStage('E:\', 'Formatting')
    Verify $bar.Value 450 'Bytes are aggregated across drives without counting committed files twice'
    $job.ReportBytes('E:\', [long] 0)
    Render $job $true $true
    Verify $bar.Value 400 'Cancel removes partial file bytes from progress'
    Verify $status.Text 'Canceled' 'Cancellation is visible'
    $job.CommitFile('D:\', [long] 800)
    $job.CommitFile('E:\', [long] 4000)
    $job.MarkFormatted('E:\')
    Render $job
    Verify $bar.Value 999 'Do not show complete while the job is still running'
    Verify $status.Text 'Finalizing D: · Formatting E:' 'Finalization status is visible'
    Render $job $false $true
    Verify $bar.Value 999 'Errors must not fill the bar even when all bytes were transferred'
    Verify $status.Text 'Finished with errors' 'Failure is visible'
    $job.MarkSucceeded('D:\')
    $job.MarkSucceeded('E:\')
    Render $job $false $true
    Verify $bar.Value 1000 'Successful jobs finish at full progress'
    Verify $status.Text 'Finished' 'Success is visible'

    $format = Tracker 0 $true
    $format.MarkFormatted('D:\')
    $format.MarkSucceeded('D:\')
    $format.SetStage('E:\', 'Formatting')
    Render $format
    Verify $bar.Value 500 'Format Only uses the same bar to count formatted drives'
    Verify $measure.Text '1 of 2 drives formatted' 'Format Only has no copy-byte counter'
    Verify $summary.Text '' 'Format Only does not repeat its count underneath'

    $empty = Tracker 0 $false
    $empty.MarkFormatted('D:\')
    $empty.MarkFormatted('E:\')
    $empty.MarkSucceeded('D:\')
    $empty.MarkSucceeded('E:\')
    Render $empty $false $true
    Verify $bar.Value 1000 'A folders-only job can complete without a byte denominator'
    $wideArgs = [object[]]::new(3)
    $wideArgs[0] = [string[]] @('A:\', 'B:\', 'C:\', 'D:\', 'E:\', 'F:\', 'G:\', 'H:\', 'I:\')
    $wideArgs[1] = [decimal] 3000000000
    $wideArgs[2] = $false
    $wideJob = [Activator]::CreateInstance($trackerType, $wideArgs)
    foreach ($root in $wideArgs[0][0..7]) {
        $wideJob.MarkFormatted($root)
        $wideJob.SetStage($root, 'Copying')
    }
    $wideJob.SetStage('I:\', 'Formatting')
    Render $wideJob
    Verify $status.Text 'Copying to 8 drives · Formatting I:' 'Large jobs summarize copying and show the single formatter'
    $wideJob.MarkFormatted('I:\')
    $wideJob.SetStage('I:\', 'Copying')
    Render $wideJob
    Verify $status.Text 'Copying to 9 drives' 'When all drives are copying, abbreviate instead of listing nine letters'
    Write-Output 'Single-bar job progress passed in both modes. No USB operations invoked.'
} finally {
    $form.Dispose()
}
