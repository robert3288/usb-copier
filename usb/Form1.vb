Option Strict On
Option Explicit On

Imports System
Imports System.Collections.Generic
Imports System.ComponentModel
Imports System.Diagnostics
Imports System.Drawing
Imports System.Globalization
Imports System.IO
Imports System.Linq
Imports System.Media
Imports System.Runtime.InteropServices
Imports System.Security.Principal
Imports System.Text
Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows.Forms

Public Class Form1
    Private ReadOnly sources As New List(Of String)()
    Private ReadOnly sourceList As New ListBox()
    Private ReadOnly addFolderButton As New Button()
    Private ReadOnly removeButton As New Button()
    Private ReadOnly clearButton As New Button()
    Private ReadOnly selectAllDrivesButton As New Button() With {.Name = "SelectAllDrivesButton", .Enabled = False}
    Private Const SelectAllDrivesCaption As String = "Select all drives"
    Private Const ClearDriveSelectionCaption As String = "Clear selection"
    Private ReadOnly formatOnlyButton As New Button()
    Private ReadOnly cancelJobButton As New Button()
    Private ReadOnly progressMeasure As New Label() With {.Name = "ProgressMeasure", .AutoSize = True}
    Private ReadOnly formatSummary As New Label() With {.Name = "FormatSummary", .AutoSize = True}
    Private currentJob As CancellationTokenSource
    Private alert As Boolean
    Private Shared ReadOnly PathComparer As StringComparer = StringComparer.OrdinalIgnoreCase

    Private NotInheritable Class TargetVolume
        Public ReadOnly Root As String
        Public ReadOnly VolumePath As String
        Public ReadOnly Label As String
        Public ReadOnly Size As Long

        Public Sub New(root As String, volumePath As String, label As String, size As Long)
            Me.Root = root
            Me.VolumePath = volumePath
            Me.Label = label
            Me.Size = size
        End Sub

        Public Overrides Function ToString() As String
            Return String.Format(CultureInfo.CurrentCulture, "{0}  {1}  ({2:N1} GB)", Root,
                                 If(Label.Length = 0, "(unlabeled)", Label), Size / 1000000000.0)
        End Function
    End Class

    Private NotInheritable Class CopyEntry
        Public ReadOnly Source As String
        Public ReadOnly RelativePath As String
        Public ReadOnly IsDirectory As Boolean
        Public ReadOnly Length As Long

        Public Sub New(source As String, relativePath As String, isDirectory As Boolean, length As Long)
            Me.Source = source
            Me.RelativePath = relativePath
            Me.IsDirectory = isDirectory
            Me.Length = length
        End Sub
    End Class

    Private Sub Form1_Load(sender As Object, e As EventArgs) Handles MyBase.Load
        If Not EnsureRunningAsAdmin() Then
            Close()
            Return
        End If

        FileSystemComboBox.SelectedItem = "NTFS"
        ConcurrencyComboBox.SelectedItem = "4"
        ReloadDrives()
    End Sub

    Private Function EnsureRunningAsAdmin() As Boolean
        Using identity = WindowsIdentity.GetCurrent()
            If New WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator) Then Return True
        End Using
        Try
            Using restarted = Process.Start(New ProcessStartInfo(Application.ExecutablePath) With {
                .UseShellExecute = True, .Verb = "runas"
            })
            End Using
        Catch ex As Exception
            MessageBox.Show(Me, "Administrator access is required to format USB drives.", Text)
        End Try
        Return False
    End Function

    Public Sub New()
        InitializeComponent()
        ConfigureControls()
    End Sub

    Private Sub ConfigureControls()
        SuspendLayout()

        ' The list rows share extra space as the window grows. Text and buttons
        ' are sized from their content rather than placed at fixed coordinates.
        Dim window = NewGrid(1, 3)
        window.Name = "MainLayout"
        window.Dock = DockStyle.Fill
        window.Padding = New Padding(16, 16, 16, 8)
        window.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100.0F))
        window.RowStyles.Add(New RowStyle(SizeType.Percent, 47.0F))
        window.RowStyles.Add(New RowStyle(SizeType.Percent, 53.0F))
        window.RowStyles.Add(New RowStyle(SizeType.AutoSize))
        Controls.Add(window)

        SourceGroupBox.Dock = DockStyle.Fill
        SourceGroupBox.Padding = New Padding(10)
        SourceGroupBox.Margin = New Padding(0, 0, 0, 10)
        window.Controls.Add(SourceGroupBox, 0, 0)

        Dim sourceLayout = NewGrid(1, 2)
        sourceLayout.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100.0F))
        sourceLayout.RowStyles.Add(New RowStyle(SizeType.AutoSize))
        sourceLayout.RowStyles.Add(New RowStyle(SizeType.Percent, 100.0F))
        SourceGroupBox.Controls.Add(sourceLayout)

        Dim sourceActions As New FlowLayoutPanel() With {
            .Dock = DockStyle.Fill, .AutoSize = True, .AutoSizeMode = AutoSizeMode.GrowAndShrink,
            .WrapContents = False, .Margin = New Padding(0, 0, 0, 6)
        }
        sourceLayout.Controls.Add(sourceActions, 0, 0)
        ConfigureButton(SourceButton, "Add &files", 104)
        ConfigureButton(addFolderButton, "Add fol&der", 104)
        ConfigureButton(removeButton, "Re&move", 104)
        ConfigureButton(clearButton, "C&lear", 104)
        addFolderButton.Name = "AddFolderButton"
        removeButton.Name = "RemoveSourceButton"
        clearButton.Name = "ClearSourcesButton"
        For Each button In {SourceButton, addFolderButton, removeButton, clearButton}
            button.Margin = New Padding(0, 0, 8, 0)
            sourceActions.Controls.Add(button)
        Next
        sourceList.Name = "SourceList"
        sourceList.AccessibleName = "Selected files and folders"
        sourceList.Dock = DockStyle.Fill
        sourceList.Margin = New Padding(0)
        sourceList.IntegralHeight = False
        sourceList.HorizontalScrollbar = True
        sourceList.SelectionMode = SelectionMode.MultiExtended
        sourceLayout.Controls.Add(sourceList, 0, 1)

        DestinationGroupBox.Dock = DockStyle.Fill
        DestinationGroupBox.Padding = New Padding(10)
        DestinationGroupBox.Margin = New Padding(0, 0, 0, 10)
        window.Controls.Add(DestinationGroupBox, 0, 1)
        Dim destinationLayout = NewGrid(4, 3)
        For Each columnSizing As SizeType In {SizeType.AutoSize, SizeType.AutoSize, SizeType.AutoSize, SizeType.Percent}
            destinationLayout.ColumnStyles.Add(New ColumnStyle(columnSizing, If(columnSizing = SizeType.Percent, 100.0F, 0.0F)))
        Next
        destinationLayout.RowStyles.Add(New RowStyle(SizeType.AutoSize))
        destinationLayout.RowStyles.Add(New RowStyle(SizeType.AutoSize))
        destinationLayout.RowStyles.Add(New RowStyle(SizeType.Percent, 100.0F))
        DestinationGroupBox.Controls.Add(destinationLayout)
        FileSystemLabel.Anchor = AnchorStyles.Left
        FileSystemLabel.Margin = New Padding(0, 0, 8, 0)
        FileSystemComboBox.MinimumSize = New Size(108, 0)
        FileSystemComboBox.Anchor = AnchorStyles.Left
        FileSystemComboBox.Margin = New Padding(0, 4, 14, 8)
        LabelLabel.Anchor = AnchorStyles.Left
        LabelLabel.Margin = New Padding(0, 0, 8, 0)
        LabelTextBox.Anchor = AnchorStyles.Left Or AnchorStyles.Right
        LabelTextBox.Margin = New Padding(0, 4, 0, 8)
        destinationLayout.Controls.Add(FileSystemLabel, 0, 0)
        destinationLayout.Controls.Add(FileSystemComboBox, 1, 0)
        destinationLayout.Controls.Add(LabelLabel, 2, 0)
        destinationLayout.Controls.Add(LabelTextBox, 3, 0)
        Dim driveActions = NewGrid(3, 1)
        driveActions.Name = "DriveActions"
        driveActions.AutoSize = True
        driveActions.AutoSizeMode = AutoSizeMode.GrowAndShrink
        driveActions.Margin = New Padding(0, 0, 0, 6)
        driveActions.ColumnStyles.Add(New ColumnStyle(SizeType.AutoSize))
        driveActions.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100.0F))
        driveActions.ColumnStyles.Add(New ColumnStyle(SizeType.AutoSize))
        driveActions.RowStyles.Add(New RowStyle(SizeType.AutoSize))
        ConfigureButton(selectAllDrivesButton, ClearDriveSelectionCaption, 136)
        Dim clearSize = selectAllDrivesButton.GetPreferredSize(Size.Empty)
        selectAllDrivesButton.Text = SelectAllDrivesCaption
        Dim selectSize = selectAllDrivesButton.GetPreferredSize(Size.Empty)
        selectAllDrivesButton.MinimumSize = New Size(Math.Max(136, Math.Max(clearSize.Width, selectSize.Width)), 32)
        ConfigureButton(RefreshDrivesButton, "&Refresh drives", 120)
        For Each button In {selectAllDrivesButton, RefreshDrivesButton}
            button.Dock = DockStyle.Fill
            button.Margin = New Padding(0)
        Next
        driveActions.Controls.Add(selectAllDrivesButton, 0, 0)
        driveActions.Controls.Add(RefreshDrivesButton, 2, 0)
        destinationLayout.Controls.Add(driveActions, 0, 1)
        destinationLayout.SetColumnSpan(driveActions, 4)
        DestinationCheckedListBox.Dock = DockStyle.Fill
        DestinationCheckedListBox.Margin = New Padding(0)
        DestinationCheckedListBox.AccessibleName = "USB drives selected for formatting"
        destinationLayout.Controls.Add(DestinationCheckedListBox, 0, 2)
        destinationLayout.SetColumnSpan(DestinationCheckedListBox, 4)
        AddHandler selectAllDrivesButton.Click, AddressOf ToggleDriveSelection
        AddHandler DestinationCheckedListBox.ItemCheck, AddressOf DriveItemCheck

        ' Option B: size the controls column to the buttons at the current DPI.
        ' The track fills its own column independently of the progress captions.
        Dim footer = NewGrid(3, 1)
        footer.Name = "SplitFooter"
        footer.AutoSize = True
        footer.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100.0F))
        footer.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, 1.0F))
        footer.ColumnStyles.Add(New ColumnStyle(SizeType.AutoSize))
        footer.RowStyles.Add(New RowStyle(SizeType.AutoSize))
        window.Controls.Add(footer, 0, 2)

        Dim progressPane = NewGrid(2, 3)
        progressPane.Name = "ProgressPane"
        progressPane.AutoSize = True
        progressPane.Margin = New Padding(0, 0, 12, 0)
        progressPane.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100.0F))
        progressPane.ColumnStyles.Add(New ColumnStyle(SizeType.AutoSize))
        For row As Integer = 0 To 2
            progressPane.RowStyles.Add(New RowStyle(SizeType.AutoSize))
        Next
        ProgressLabel.AutoSize = False
        ProgressLabel.AutoEllipsis = True
        ProgressLabel.TextAlign = ContentAlignment.MiddleLeft
        ProgressLabel.Dock = DockStyle.Fill
        ProgressLabel.MinimumSize = New Size(0, Math.Max(20, Font.Height))
        ProgressLabel.Margin = New Padding(0, 0, 0, 3)
        progressMeasure.Anchor = AnchorStyles.Right
        progressMeasure.Margin = New Padding(8, 0, 3, 3)
        ProgressBar.Dock = DockStyle.Fill
        ProgressBar.MinimumSize = New Size(0, 16)
        ProgressBar.Margin = New Padding(0)
        ProgressBar.Maximum = 1000
        formatSummary.Anchor = AnchorStyles.Left
        formatSummary.Margin = New Padding(0, 3, 0, 0)
        progressPane.Controls.Add(ProgressLabel, 0, 0)
        progressPane.Controls.Add(progressMeasure, 1, 0)
        progressPane.Controls.Add(ProgressBar, 0, 1)
        progressPane.SetColumnSpan(ProgressBar, 2)
        progressPane.Controls.Add(formatSummary, 0, 2)
        progressPane.SetColumnSpan(formatSummary, 2)
        footer.Controls.Add(progressPane, 0, 0)

        Dim divider As New Panel() With {
            .Dock = DockStyle.Fill, .BackColor = SystemColors.ControlDark, .Margin = New Padding(0),
            .TabStop = False
        }
        footer.Controls.Add(divider, 1, 0)

        Dim controlsPane = NewGrid(1, 2)
        controlsPane.Name = "ControlsPane"
        controlsPane.AutoSize = True
        controlsPane.AutoSizeMode = AutoSizeMode.GrowAndShrink
        controlsPane.Margin = New Padding(12, 0, 6, 0)
        controlsPane.ColumnStyles.Add(New ColumnStyle(SizeType.AutoSize))
        controlsPane.RowStyles.Add(New RowStyle(SizeType.AutoSize))
        controlsPane.RowStyles.Add(New RowStyle(SizeType.AutoSize))

        ' An auto-sized grid centers the native-height combo box, label and button on the same row.
        Dim settings As New CenteredSettingsGrid() With {
            .Name = "FooterSettings", .ColumnCount = 3, .RowCount = 1,
            .Dock = DockStyle.Fill, .GrowStyle = TableLayoutPanelGrowStyle.FixedSize,
            .AutoSize = True, .AutoSizeMode = AutoSizeMode.GrowAndShrink, .Margin = New Padding(0, 0, 0, 10)
        }
        For column As Integer = 0 To 2
            settings.ColumnStyles.Add(New ColumnStyle(SizeType.AutoSize))
        Next
        settings.RowStyles.Add(New RowStyle(SizeType.AutoSize))
        ConcurrencyTopLabel.Text = "Drives at &once:"
        ConcurrencyTopLabel.Anchor = AnchorStyles.Left
        ConcurrencyTopLabel.Margin = New Padding(0, 0, 6, 0)
        ConcurrencyComboBox.Width = 64
        ConcurrencyComboBox.MinimumSize = New Size(64, 0)
        ConcurrencyComboBox.Anchor = AnchorStyles.Left
        ConcurrencyComboBox.Margin = New Padding(0)
        ConfigureButton(AlertButton, "Sound: off", 108)
        ' Reserve room for both captions but let the button grow with the font.
        AlertButton.MinimumSize = New Size(108, 36)
        AlertButton.Anchor = AnchorStyles.Left
        AlertButton.Margin = New Padding(8, 0, 0, 0)
        ToolTip1.SetToolTip(AlertButton, "Play a sound when the job is finished")
        settings.Controls.Add(ConcurrencyTopLabel, 0, 0)
        settings.Controls.Add(ConcurrencyComboBox, 1, 0)
        settings.Controls.Add(AlertButton, 2, 0)
        controlsPane.Controls.Add(settings, 0, 0)

        Dim actions As New FlowLayoutPanel() With {
            .Name = "FooterActions", .AutoSize = True, .AutoSizeMode = AutoSizeMode.GrowAndShrink,
            .Dock = DockStyle.Fill, .WrapContents = False, .Margin = New Padding(0)
        }
        ConfigureButton(cancelJobButton, "Cancel", 75)
        ConfigureButton(formatOnlyButton, "Format Only", 97)
        ConfigureButton(CopyButton, "Format && Copy", 123)
        cancelJobButton.Name = "CancelJobButton"
        formatOnlyButton.Name = "FormatOnlyButton"
        cancelJobButton.Enabled = False
        cancelJobButton.Margin = New Padding(0)
        formatOnlyButton.Margin = New Padding(6, 0, 0, 0)
        CopyButton.Margin = New Padding(6, 0, 0, 0)
        actions.Controls.AddRange(New Control() {cancelJobButton, formatOnlyButton, CopyButton})
        controlsPane.Controls.Add(actions, 0, 1)
        footer.Controls.Add(controlsPane, 2, 0)

        AddHandler addFolderButton.Click, AddressOf AddFolder
        AddHandler removeButton.Click, AddressOf RemoveSources
        AddHandler clearButton.Click, AddressOf ClearSources
        AddHandler formatOnlyButton.Click, AddressOf FormatOnly
        AddHandler cancelJobButton.Click, AddressOf CancelJob
        ResumeLayout(True)
    End Sub

    Private NotInheritable Class CenteredSettingsGrid
        Inherits TableLayoutPanel

        Protected Overrides Sub OnLayout(e As LayoutEventArgs)
            MyBase.OnLayout(e)
            ' Center the rendered control heights, including the native ComboBox height.
            SuspendLayout()
            Try
                For Each child As Control In Controls
                    child.Top = DisplayRectangle.Top + Math.Max(0, (DisplayRectangle.Height - child.Height) \ 2)
                Next
            Finally
                ResumeLayout(False)
            End Try
        End Sub
    End Class

    Private Shared Function NewGrid(columns As Integer, rows As Integer) As TableLayoutPanel
        Return New TableLayoutPanel() With {
            .ColumnCount = columns, .RowCount = rows, .Dock = DockStyle.Fill, .Margin = New Padding(0),
            .GrowStyle = TableLayoutPanelGrowStyle.FixedSize
        }
    End Function

    Private Shared Sub ConfigureButton(button As Button, caption As String, minimumWidth As Integer)
        button.Text = caption
        button.AutoSize = True
        button.AutoSizeMode = AutoSizeMode.GrowAndShrink
        button.MinimumSize = New Size(minimumWidth, 32)
        button.Padding = New Padding(8, 2, 8, 2)
        button.UseVisualStyleBackColor = True
    End Sub

    Private Sub SourceButton_Click(sender As Object, e As EventArgs) Handles SourceButton.Click
        Using picker As New OpenFileDialog() With {
            .InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.Desktop),
            .Multiselect = True, .CheckFileExists = True, .Filter = "All files (*.*)|*.*"
        }
            If picker.ShowDialog(Me) = DialogResult.OK Then AddSources(picker.FileNames)
        End Using
    End Sub

    Private Sub AddFolder(sender As Object, e As EventArgs)
        Using picker As New FolderBrowserDialog() With {.ShowNewFolderButton = False, .Description = "Choose a folder to include with its contents"}
            If picker.ShowDialog(Me) = DialogResult.OK Then AddSources({picker.SelectedPath})
        End Using
    End Sub

    Private Sub AddSources(paths As IEnumerable(Of String))
        For Each path In paths
            Dim fullName = IO.Path.GetFullPath(path)
            Dim root = IO.Path.GetPathRoot(fullName)
            If fullName.Length > root.Length Then fullName = fullName.TrimEnd(IO.Path.DirectorySeparatorChar)
            If Not sources.Contains(fullName, PathComparer) Then sources.Add(fullName)
        Next
        ShowSources()
    End Sub

    Private Sub RemoveSources(sender As Object, e As EventArgs)
        For Each path In sourceList.SelectedItems.Cast(Of String).ToArray()
            sources.Remove(path)
        Next
        ShowSources()
    End Sub

    Private Sub ClearSources(sender As Object, e As EventArgs)
        sources.Clear()
        ShowSources()
    End Sub

    Private Sub ShowSources()
        sourceList.Items.Clear()
        sourceList.Items.AddRange(sources.Cast(Of Object).ToArray())
    End Sub

    Private Sub ReloadDrives()
        DestinationCheckedListBox.Items.Clear()
        Dim failed = 0
        For Each drive In DriveInfo.GetDrives()
            Try
                If drive.DriveType <> DriveType.Removable OrElse Not drive.IsReady Then Continue For
                Dim volume = NativeVolume.VolumeName(drive.Name)
                DestinationCheckedListBox.Items.Add(New TargetVolume(drive.Name, volume, drive.VolumeLabel, drive.TotalSize), False)
            Catch ex As IOException
                failed += 1
            Catch ex As UnauthorizedAccessException
                failed += 1
            Catch ex As Win32Exception
                failed += 1
            End Try
        Next
        UpdateDriveSelectionButton(DestinationCheckedListBox.CheckedItems.Count)
        If failed > 0 Then ProgressLabel.Text = "Some drives unavailable"
    End Sub

    Private Sub ToggleDriveSelection(sender As Object, e As EventArgs)
        If currentJob IsNot Nothing Then Return
        Dim count = DestinationCheckedListBox.Items.Count
        If count = 0 Then Return
        Dim selectAll = DestinationCheckedListBox.CheckedItems.Count <> count
        DestinationCheckedListBox.BeginUpdate()
        Try
            For index As Integer = 0 To count - 1
                DestinationCheckedListBox.SetItemChecked(index, selectAll)
            Next
        Finally
            DestinationCheckedListBox.EndUpdate()
        End Try
        UpdateDriveSelectionButton(DestinationCheckedListBox.CheckedItems.Count)
    End Sub

    Private Sub DriveItemCheck(sender As Object, e As ItemCheckEventArgs)
        ' WinForms raises ItemCheck before CheckedItems reflects the change.
        Dim checkedCount = DestinationCheckedListBox.CheckedItems.Count
        If e.CurrentValue <> CheckState.Unchecked Then checkedCount -= 1
        If e.NewValue <> CheckState.Unchecked Then checkedCount += 1
        UpdateDriveSelectionButton(checkedCount)
    End Sub

    Private Sub UpdateDriveSelectionButton(checkedCount As Integer)
        Dim count = DestinationCheckedListBox.Items.Count
        selectAllDrivesButton.Enabled = count > 0
        selectAllDrivesButton.Text = If(count > 0 AndAlso checkedCount = count,
                                       ClearDriveSelectionCaption, SelectAllDrivesCaption)
    End Sub

    Private Sub RefreshDrivesButton_Click(sender As Object, e As EventArgs) Handles RefreshDrivesButton.Click
        ProgressLabel.Text = "Ready"
        progressMeasure.Text = ""
        formatSummary.Text = ""
        ProgressBar.Value = 0
        ReloadDrives()
    End Sub

    Private Async Sub CopyButton_Click(sender As Object, e As EventArgs) Handles CopyButton.Click
        Await RunJobAsync(False)
    End Sub

    Private Async Sub FormatOnly(sender As Object, e As EventArgs)
        Await RunJobAsync(True)
    End Sub

    Private Sub CancelJob(sender As Object, e As EventArgs)
        If currentJob Is Nothing Then Return
        currentJob.Cancel()
        cancelJobButton.Enabled = False
        ProgressLabel.Text = "Canceling..."
    End Sub

    Private Sub Form1_FormClosing(sender As Object, e As FormClosingEventArgs) Handles MyBase.FormClosing
        If currentJob Is Nothing Then Return
        e.Cancel = True
        CancelJob(sender, EventArgs.Empty)
    End Sub

    Private Sub SetRunning(running As Boolean)
        For Each control In New Control() {SourceGroupBox, DestinationGroupBox, ConcurrencyComboBox, CopyButton, formatOnlyButton}
            control.Enabled = Not running
        Next
        cancelJobButton.Enabled = running
    End Sub

    Private Async Function RunJobAsync(formatOnly As Boolean) As Task
        If currentJob IsNot Nothing Then Return
        Dim targets = DestinationCheckedListBox.CheckedItems.Cast(Of TargetVolume).ToArray()
        Dim sourcePaths = sources.ToArray()
        Dim system = FileSystemComboBox.Text
        Dim label = LabelTextBox.Text
        Dim concurrency As Integer
        If Not Integer.TryParse(ConcurrencyComboBox.Text, concurrency) Then concurrency = 1
        concurrency = Math.Max(1, Math.Min(16, concurrency))
        If targets.Length = 0 Then
            MessageBox.Show(Me, "Check the USB drives you intend to erase.", Text)
            Return
        End If

        Dim cts As New CancellationTokenSource()
        currentJob = cts
        SetRunning(True)
        ProgressLabel.Text = "Checking..."
        progressMeasure.Text = ""
        formatSummary.Text = ""
        ProgressBar.Value = 0
        Try
            Dim token = cts.Token
            Dim entries = Await Task.Run(Function() Preflight(targets, sourcePaths, system, label, formatOnly, token), token)
            token.ThrowIfCancellationRequested()

            Dim action As String = If(formatOnly, "Format only (no files will be copied).",
                                      "Format and copy " & entries.Where(Function(entry) Not entry.IsDirectory).Count().ToString(CultureInfo.CurrentCulture) & " files to each drive.")
            Dim driveList = String.Join(Environment.NewLine, targets.Select(Function(target) target.ToString()))
            Dim prompt = "All existing data on these drives will be erased." & Environment.NewLine & Environment.NewLine &
                         driveList & Environment.NewLine & Environment.NewLine & action & Environment.NewLine &
                         "Filesystem: " & system & "   Label: " & If(label.Length = 0, "(none)", label)
            If MessageBox.Show(Me, prompt, If(formatOnly, "Confirm format only", "Confirm format and copy"),
                               MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) <> DialogResult.Yes Then
                ProgressLabel.Text = "No drives erased"
                Return
            End If

            Dim bytesPerDrive = entries.Where(Function(entry) Not entry.IsDirectory).Sum(Function(entry) CDec(entry.Length))
            Dim progress As New JobProgress(targets.Select(Function(target) target.Root).ToArray(), bytesPerDrive, formatOnly)
            Dim results As String()
            Using timer As New System.Windows.Forms.Timer() With {.Interval = 100}
                AddHandler timer.Tick, Sub(timerSender, args) RenderProgress(progress.ReadSnapshot(), token.IsCancellationRequested)
                RenderProgress(progress.ReadSnapshot(), False)
                timer.Start()
                Try
                    results = Await ExecuteJobAsync(targets, entries, system, label, formatOnly, concurrency, progress, token)
                Finally
                    timer.Stop()
                End Try
            End Using
            ReloadDrives()
            RenderProgress(progress.ReadSnapshot(), token.IsCancellationRequested, True)
            If alert Then
                Using player As New SoundPlayer(My.Resources.Ring10)
                    player.PlaySync()
                End Using
            End If
            ShowResults(results)
        Catch ex As OperationCanceledException
            ProgressLabel.Text = "Canceled"
        Catch ex As Exception
            ProgressLabel.Text = "Stopped"
            MessageBox.Show(Me, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning)
        Finally
            SetRunning(False)
            currentJob = Nothing
            cts.Dispose()
        End Try
    End Function

    ' Workers update per-drive counts; the UI samples them on its own timer.
    ' Copy callbacks report a file offset, not additional bytes.
    Private NotInheritable Class JobProgress
        Private NotInheritable Class DriveProgress
            Public Stage As String = ""
            Public Formatted As Boolean
            Public Succeeded As Boolean
            Public Committed As Decimal
            Public InFlight As Long
        End Class

        Private ReadOnly gate As New Object()
        Private ReadOnly drives As New Dictionary(Of String, DriveProgress)(PathComparer)
        Private ReadOnly totalBytes As Decimal
        Private ReadOnly formatOnly As Boolean

        Public Sub New(roots As String(), bytesPerDrive As Decimal, formatOnly As Boolean)
            For Each root In roots
                drives.Add(root, New DriveProgress())
            Next
            Me.totalBytes = bytesPerDrive * roots.Length
            Me.formatOnly = formatOnly
        End Sub

        Public Sub SetStage(root As String, stage As String)
            SyncLock gate
                drives(root).Stage = stage
            End SyncLock
        End Sub

        Public Sub MarkFormatted(root As String)
            SyncLock gate
                drives(root).Formatted = True
            End SyncLock
        End Sub

        Public Sub MarkSucceeded(root As String)
            SyncLock gate
                drives(root).Succeeded = True
            End SyncLock
        End Sub

        Public Sub ReportBytes(root As String, transferred As Long)
            SyncLock gate
                drives(root).InFlight = Math.Max(0L, transferred)
            End SyncLock
        End Sub

        Public Sub CommitFile(root As String, length As Long)
            SyncLock gate
                drives(root).Committed += length
                drives(root).InFlight = 0L
            End SyncLock
        End Sub

        Public Function ReadSnapshot() As JobProgressSnapshot
            SyncLock gate
                Return New JobProgressSnapshot With {
                    .FormatOnly = formatOnly, .DriveCount = drives.Count, .Total = totalBytes,
                    .Formatted = drives.Values.Where(Function(drive) drive.Formatted).Count(),
                    .Succeeded = drives.Values.Where(Function(drive) drive.Succeeded).Count(),
                    .Transferred = Math.Min(totalBytes, drives.Values.Sum(Function(drive) drive.Committed + drive.InFlight)),
                    .Copying = DescribeStage("Copying"),
                    .Formatting = DescribeStage("Formatting"),
                    .Labeling = DescribeStage("Labeling")
                }
            End SyncLock
        End Function

        Private Function DescribeStage(stage As String) As String
            Dim roots = drives.Where(Function(entry) entry.Value.Stage = stage).
                Select(Function(entry) entry.Key.TrimEnd("\"c)).OrderBy(Function(root) root, PathComparer).ToArray()
            Select Case roots.Length
                Case 0
                    Return ""
                Case 1
                    Return roots(0)
                Case 2
                    Return roots(0) & " and " & roots(1)
                Case 3
                    Return roots(0) & ", " & roots(1) & ", and " & roots(2)
                Case Else
                    Return roots.Length.ToString(CultureInfo.CurrentCulture) & " drives"
            End Select
        End Function
    End Class

    Private NotInheritable Class JobProgressSnapshot
        Public FormatOnly As Boolean
        Public DriveCount As Integer
        Public Total As Decimal
        Public Formatted As Integer
        Public Succeeded As Integer
        Public Transferred As Decimal
        Public Copying As String
        Public Formatting As String
        Public Labeling As String
    End Class

    Private Sub RenderProgress(snapshot As JobProgressSnapshot, wasCanceled As Boolean, Optional finished As Boolean = False)
        Dim formatCount = snapshot.Formatted & " of " & snapshot.DriveCount & " drives formatted"
        Dim allSucceeded = finished AndAlso Not wasCanceled AndAlso snapshot.Succeeded = snapshot.DriveCount
        Dim ratio As Decimal
        If snapshot.FormatOnly Then
            ratio = CDec(snapshot.Formatted) / snapshot.DriveCount
            progressMeasure.Text = formatCount
            formatSummary.Text = ""
        Else
            ratio = If(snapshot.Total > 0D, snapshot.Transferred / snapshot.Total, 0D)
            Dim copyPercent = If(ratio < 1D, " (" & Math.Floor(ratio * 100D) & "%)", If(allSucceeded, " (100%)", ""))
            progressMeasure.Text = If(snapshot.Total > 0D, FormatTransferred(snapshot.Transferred, snapshot.Total) & copyPercent, "")
            formatSummary.Text = "Drives formatted: " & snapshot.Formatted & " of " & snapshot.DriveCount
        End If
        ProgressBar.Value = If(allSucceeded, ProgressBar.Maximum,
                               Math.Min(ProgressBar.Maximum - 1, CInt(Math.Floor(ratio * ProgressBar.Maximum))))

        If finished Then
            ProgressLabel.Text = If(wasCanceled, "Canceled", If(allSucceeded, "Finished", "Finished with errors"))
        ElseIf wasCanceled Then
            ProgressLabel.Text = "Canceling..."
        Else
            Dim stages As New List(Of String)()
            If snapshot.Copying <> "" Then
                stages.Add(If(snapshot.Total > 0D AndAlso snapshot.Transferred >= snapshot.Total,
                              "Finalizing " & snapshot.Copying, "Copying to " & snapshot.Copying))
            End If
            If snapshot.Formatting <> "" Then stages.Add("Formatting " & snapshot.Formatting)
            If snapshot.Labeling <> "" Then stages.Add("Labeling " & snapshot.Labeling)
            ProgressLabel.Text = If(stages.Count = 0, "Preparing drives...", String.Join(" · ", stages))
        End If
    End Sub

    Private Shared Function FormatTransferred(transferred As Decimal, total As Decimal) As String
        Dim divisor As Decimal = 1D
        Dim unitIndex As Integer
        Dim units = {"B", "KB", "MB", "GB", "TB", "PB"}
        While unitIndex < units.Length - 1 AndAlso total / divisor >= 1000D
            divisor *= 1000D
            unitIndex += 1
        End While
        Dim precision = If(unitIndex = 0, "N0", "N1")
        Return String.Format(CultureInfo.CurrentCulture, "{0} of {1} {2} copied",
                             (transferred / divisor).ToString(precision, CultureInfo.CurrentCulture),
                             (total / divisor).ToString(precision, CultureInfo.CurrentCulture), units(unitIndex))
    End Function

    Private Sub ShowResults(results As IEnumerable(Of String))
        Using report = BuildResultsDialog(results)
            report.ShowDialog(Me)
        End Using
    End Sub

    Private Function BuildResultsDialog(results As IEnumerable(Of String)) As Form
        Dim report As New Form() With {
            .Text = "USB Copier Results", .Icon = Me.Icon, .ShowIcon = True, .ShowInTaskbar = False,
            .StartPosition = FormStartPosition.CenterParent, .AutoScaleDimensions = New SizeF(96.0F, 96.0F),
            .AutoScaleMode = AutoScaleMode.Dpi, .ClientSize = New Size(640, 360),
            .MinimumSize = New Size(460, 260), .MinimizeBox = False, .MaximizeBox = False
        }
        Dim contentFont As New Font(Me.Font.FontFamily, 11.0F, FontStyle.Regular, GraphicsUnit.Point)
        Dim closeFont As New Font(Me.Font.FontFamily, 12.0F, FontStyle.Regular, GraphicsUnit.Point)
        AddHandler report.Disposed, Sub(sender, e)
                                        contentFont.Dispose()
                                        closeFont.Dispose()
                                    End Sub

        Dim layout = NewGrid(1, 2)
        layout.Padding = New Padding(12)
        layout.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100.0F))
        layout.RowStyles.Add(New RowStyle(SizeType.Percent, 100.0F))
        layout.RowStyles.Add(New RowStyle(SizeType.AutoSize))
        Dim content As New TextBox() With {
            .Name = "ResultsText", .Font = contentFont, .Multiline = True, .ReadOnly = True,
            .Dock = DockStyle.Fill, .Margin = New Padding(0), .ScrollBars = ScrollBars.Vertical,
            .Text = String.Join(Environment.NewLine & Environment.NewLine, results)
        }
        Dim footer As New FlowLayoutPanel() With {
            .Dock = DockStyle.Fill, .AutoSize = True, .AutoSizeMode = AutoSizeMode.GrowAndShrink,
            .FlowDirection = FlowDirection.RightToLeft, .WrapContents = False,
            .Margin = New Padding(0), .Padding = New Padding(0, 10, 0, 0)
        }
        Dim closeReport As New Button() With {
            .Name = "CloseResults", .Text = "Close", .Font = closeFont,
            .AutoSize = True, .AutoSizeMode = AutoSizeMode.GrowAndShrink,
            .MinimumSize = New Size(96, 36), .Margin = New Padding(0), .Padding = New Padding(12, 3, 12, 3),
            .UseVisualStyleBackColor = True, .DialogResult = DialogResult.OK
        }
        footer.Controls.Add(closeReport)
        layout.Controls.Add(content, 0, 0)
        layout.Controls.Add(footer, 0, 1)
        report.Controls.Add(layout)
        report.AcceptButton = closeReport
        report.CancelButton = closeReport
        report.ActiveControl = closeReport
        Return report
    End Function

    Private Shared Function Preflight(targets As TargetVolume(), sourcePaths As String(), system As String, label As String,
                                      formatOnly As Boolean, token As CancellationToken) As List(Of CopyEntry)
        FormatToken(system)
        Dim maxLabel = If(system = "NTFS", 32, 11)
        If label.Length > maxLabel OrElse label.Any(Function(ch) Char.IsControl(ch) OrElse "\/:*?""<>|".Contains(ch)) Then
            Throw New IOException("Enter a valid " & system & " volume label (" & maxLabel & " characters maximum).")
        End If
        Dim volumeIds As New HashSet(Of String)(targets.Select(Function(target) target.VolumePath), PathComparer)
        If volumeIds.Count <> targets.Length Then Throw New IOException("The same destination volume was selected more than once. Refresh the drive list.")

        For Each target In targets
            token.ThrowIfCancellationRequested()
            CheckTarget(target)
        Next
        If formatOnly Then Return New List(Of CopyEntry)()
        If sourcePaths.Length = 0 Then Throw New IOException("Add files or folders before using Format & Copy. No drives were erased.")

        Dim manifest As New List(Of CopyEntry)()
        Dim usedNames As New HashSet(Of String)(PathComparer)
        For Each source In sourcePaths
            token.ThrowIfCancellationRequested()
            SafeSource(source, volumeIds)
            Dim topLevelName = Path.GetFileName(source)
            If String.IsNullOrEmpty(topLevelName) Then Throw New IOException("Select a folder or file, not an entire drive: " & source)
            AddManifestEntry(source, topLevelName, manifest, usedNames, token)
        Next

        Dim totalSize As Long = 0
        For Each entry In manifest
            token.ThrowIfCancellationRequested()
            If Not entry.IsDirectory Then
                If (system = "FAT32" OrElse system = "FAT16") AndAlso entry.Length > UInteger.MaxValue Then
                    Throw New IOException("File is too large for " & system & ": " & entry.Source)
                End If
                For Each target In targets
                    If entry.Length > target.Size - totalSize Then
                        Throw New IOException("The selected files exceed the capacity of " & target.Root & ". No drives were erased.")
                    End If
                Next
                totalSize += entry.Length
            End If
        Next
        Return manifest
    End Function

    Private Shared Sub SafeSource(source As String, targets As HashSet(Of String))
        Dim root = Path.GetPathRoot(source)
        If root Is Nothing OrElse root.Length <> 3 OrElse Not Char.IsLetter(root(0)) OrElse root.Substring(1) <> ":\" OrElse
           New DriveInfo(root).DriveType = DriveType.Network Then
            Throw New IOException("Use local files and folders. A source volume could not be verified: " & source)
        End If
        CheckSourceAttributes(source)
        Dim parent = Path.GetDirectoryName(source)
        While Not String.IsNullOrEmpty(parent) AndAlso Not PathComparer.Equals(parent, root)
            CheckSourceAttributes(parent)
            parent = Path.GetDirectoryName(parent)
        End While
        If targets.Contains(NativeVolume.VolumeName(NativeVolume.MountPoint(source))) Then
            Throw New IOException("A source is on a drive selected for erasing: " & source)
        End If
    End Sub

    Private Shared Function CheckSourceAttributes(path As String) As FileAttributes
        Dim attributes = File.GetAttributes(path)
        If (attributes And FileAttributes.ReparsePoint) <> 0 Then
            Throw New IOException("Links, junctions, and other redirected files or folders are not copied: " & path)
        End If
        Return attributes
    End Function

    Private Shared Sub AddManifestEntry(path As String, relative As String, manifest As List(Of CopyEntry),
                                         names As HashSet(Of String), token As CancellationToken)
        token.ThrowIfCancellationRequested()
        Dim isDirectory = (CheckSourceAttributes(path) And FileAttributes.Directory) <> 0
        If Not names.Add(relative) Then Throw New IOException("Two selections would use the same USB path: " & relative)
        Dim length As Long = If(isDirectory, 0L, New FileInfo(path).Length)
        If Not isDirectory Then
            ' Check actual read access before allowing any drive to be erased.
            Using stream As New FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read)
                If stream.Length <> length Then Throw New IOException("A source file changed during preflight: " & path)
            End Using
        End If
        manifest.Add(New CopyEntry(path, relative, isDirectory, length))
        If Not isDirectory Then Return
        For Each child In Directory.EnumerateFileSystemEntries(path)
            AddManifestEntry(child, IO.Path.Combine(relative, IO.Path.GetFileName(child)), manifest, names, token)
        Next
    End Sub

    Private Shared Sub CheckTarget(target As TargetVolume, Optional requireOriginalSize As Boolean = True)
        Dim drive As New DriveInfo(target.Root)
        If drive.DriveType <> DriveType.Removable OrElse Not drive.IsReady OrElse
           Not PathComparer.Equals(NativeVolume.VolumeName(target.Root), target.VolumePath) OrElse
           (requireOriginalSize AndAlso drive.TotalSize <> target.Size) Then
            Throw New IOException("The checked drive is no longer at " & target.Root & ". Refresh and select it again.")
        End If
    End Sub

    Private Shared Function FormatToken(system As String) As String
        Select Case system
            Case "FAT16"
                Return "FAT"
            Case "NTFS", "exFAT", "FAT32"
                Return system
            Case Else
                Throw New IOException("Select a supported filesystem.")
        End Select
    End Function

    Private Shared Async Function ExecuteJobAsync(targets As TargetVolume(), entries As List(Of CopyEntry), system As String,
                                                   label As String, formatOnly As Boolean, concurrency As Integer,
                                                   progress As JobProgress,
                                                   token As CancellationToken) As Task(Of String())
        Using formatGate As New SemaphoreSlim(1), workGate As New SemaphoreSlim(concurrency)
            Dim volumeIds As New HashSet(Of String)(targets.Select(Function(target) target.VolumePath), PathComparer)
            Dim tasks As New List(Of Task(Of String))()
            For Each target In targets
                Dim targetForTask = target
                tasks.Add(Task.Run(Function() ProcessVolumeAsync(targetForTask, entries, volumeIds, system, label,
                                                                formatOnly, formatGate, workGate, progress, token)))
            Next
            Return Await Task.WhenAll(tasks).ConfigureAwait(False)
        End Using
    End Function

    Private Shared Async Function ProcessVolumeAsync(target As TargetVolume, entries As List(Of CopyEntry),
                                                      volumeIds As HashSet(Of String), system As String, label As String,
                                                      formatOnly As Boolean, formatGate As SemaphoreSlim, workGate As SemaphoreSlim,
                                                      progress As JobProgress,
                                                      token As CancellationToken) As Task(Of String)
        Dim stage = "Before format"
        Dim formatStarted = False
        Dim formatted = False
        Dim copied As Integer = 0
        Try
            Await workGate.WaitAsync(token).ConfigureAwait(False)
            Try
                Await formatGate.WaitAsync(token).ConfigureAwait(False)
                Try
                    For Each entry In entries
                        token.ThrowIfCancellationRequested()
                        SafeSource(entry.Source, volumeIds)
                        If Not entry.IsDirectory AndAlso New FileInfo(entry.Source).Length <> entry.Length Then
                            Throw New IOException("A source file changed after confirmation: " & entry.Source)
                        End If
                    Next
                    CheckTarget(target)
                    Dim program = Path.Combine(Environment.SystemDirectory, "format.com")
                    ' The approved GUID, not a potentially reassigned letter, is passed to format.
                    Dim volumeArg = target.VolumePath.TrimEnd("\"c)
                    Dim arguments = volumeArg & " /FS:" & FormatToken(system) & " /Q /Y"
                    token.ThrowIfCancellationRequested()
                    stage = "Format"
                    progress.SetStage(target.Root, "Formatting")
                    Using formatter As Process = Process.Start(New ProcessStartInfo(program, arguments) With {
                        .UseShellExecute = False, .CreateNoWindow = True, .RedirectStandardInput = True
                    })
                        If formatter Is Nothing Then Throw New IOException("Windows could not start format.")
                        formatStarted = True
                        formatter.StandardInput.Close()
                        ' Do not kill an in-flight format on cancellation.
                        formatter.WaitForExit()
                        If formatter.ExitCode <> 0 Then Throw New IOException("Windows format returned " & formatter.ExitCode & ".")
                        formatted = True
                    End Using
                Finally
                    formatGate.Release()
                End Try

                token.ThrowIfCancellationRequested()
                stage = "Label"
                progress.SetStage(target.Root, "Labeling")
                CheckTarget(target, False)
                If label.Length > 0 Then NativeVolume.ApplyLabel(target.VolumePath, label)
                progress.MarkFormatted(target.Root)
                If formatOnly Then
                    progress.MarkSucceeded(target.Root)
                    Return target.ToString() & ": formatted successfully."
                End If

                stage = "Copy"
                Dim drive As New DriveInfo(target.Root)
                Dim required = entries.Where(Function(entry) Not entry.IsDirectory).Sum(Function(entry) entry.Length)
                If required > drive.AvailableFreeSpace Then Throw New IOException("There is not enough free space after formatting.")
                progress.SetStage(target.Root, "Copying")
                For Each entry In entries
                    token.ThrowIfCancellationRequested()
                    CheckTarget(target, False)
                    SafeSource(entry.Source, volumeIds)
                    Dim destination = target.VolumePath & entry.RelativePath
                    If entry.IsDirectory Then
                        NativeVolume.MakeDirectory(destination)
                    Else
                        If New FileInfo(entry.Source).Length <> entry.Length Then
                            Throw New IOException("A source file changed after confirmation: " & entry.Source)
                        End If
                        Try
                            NativeVolume.CopySafely(entry.Source, destination, token,
                                Sub(transferred) progress.ReportBytes(target.Root, Math.Min(entry.Length, transferred)))
                            progress.CommitFile(target.Root, entry.Length)
                            copied += 1
                        Finally
                            progress.ReportBytes(target.Root, 0L)
                        End Try
                    End If
                Next
                progress.MarkSucceeded(target.Root)
                Return target.ToString() & ": formatted and copied " & copied & " file(s)."
            Finally
                workGate.Release()
            End Try
        Catch ex As OperationCanceledException
            Return target.ToString() & If(formatted, ": canceled after formatting; " & copied & " complete file(s) copied.",
                                          ": canceled before formatting.")
        Catch ex As Exception
            Dim state = If(formatted, "drive erased; " & copied & " complete file(s) copied",
                           If(formatStarted, "format started; drive contents may have changed", "format not started"))
            Return target.ToString() & ": " & stage & " failed (" & state & "). " & ex.Message
        Finally
            progress.SetStage(target.Root, "")
        End Try
    End Function

    Private Sub AlertButton_Click(sender As Object, e As EventArgs) Handles AlertButton.Click
        alert = Not alert
        AlertButton.Text = If(alert, "Sound: on", "Sound: off")
    End Sub

    Private NotInheritable Class NativeVolume
        Private Delegate Function CopyProgress(total As Long, transferred As Long, streamSize As Long, streamTransferred As Long,
                                               streamNumber As UInteger, callbackReason As UInteger, sourceFile As IntPtr,
                                               destinationFile As IntPtr, data As IntPtr) As UInteger

        <DllImport("kernel32.dll", CharSet:=CharSet.Unicode, SetLastError:=True, ExactSpelling:=True)>
        Private Shared Function GetVolumeNameForVolumeMountPointW(mount As String, buffer As StringBuilder, chars As UInteger) As Boolean
        End Function

        <DllImport("kernel32.dll", CharSet:=CharSet.Unicode, SetLastError:=True, ExactSpelling:=True)>
        Private Shared Function GetVolumePathNameW(path As String, buffer As StringBuilder, chars As UInteger) As Boolean
        End Function

        <DllImport("kernel32.dll", CharSet:=CharSet.Unicode, SetLastError:=True, ExactSpelling:=True)>
        Private Shared Function SetVolumeLabelW(root As String, label As String) As Boolean
        End Function

        <DllImport("kernel32.dll", CharSet:=CharSet.Unicode, SetLastError:=True, ExactSpelling:=True)>
        Private Shared Function CreateDirectoryW(path As String, security As IntPtr) As Boolean
        End Function

        <DllImport("kernel32.dll", CharSet:=CharSet.Unicode, SetLastError:=True, ExactSpelling:=True)>
        Private Shared Function CopyFileExW(source As String, destination As String, progressRoutine As CopyProgress,
                                             data As IntPtr, cancel As IntPtr, flags As UInteger) As Boolean
        End Function

        <DllImport("kernel32.dll", CharSet:=CharSet.Unicode, SetLastError:=True, ExactSpelling:=True)>
        Private Shared Function MoveFileExW(existing As String, newName As String, flags As UInteger) As Boolean
        End Function

        <DllImport("kernel32.dll", CharSet:=CharSet.Unicode, SetLastError:=True, ExactSpelling:=True)>
        Private Shared Function DeleteFileW(path As String) As Boolean
        End Function

        <DllImport("kernel32.dll", CharSet:=CharSet.Unicode, SetLastError:=True, ExactSpelling:=True)>
        Private Shared Function SetFileAttributesW(path As String, attributes As UInteger) As Boolean
        End Function

        Public Shared Function VolumeName(mount As String) As String
            Dim buffer As New StringBuilder(1024)
            If Not GetVolumeNameForVolumeMountPointW(mount, buffer, CUInt(buffer.Capacity)) Then Throw New Win32Exception()
            Dim name = buffer.ToString()
            Dim identifier As Guid
            Const prefix As String = "\\?\Volume{"
            If Not name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) OrElse
               Not name.EndsWith("}\", StringComparison.Ordinal) OrElse
               Not Guid.TryParseExact(name.Substring(prefix.Length, name.Length - prefix.Length - 2), "D", identifier) Then
                Throw New IOException("Windows did not return a recognized volume identifier for " & mount)
            End If
            Return name
        End Function

        Public Shared Function MountPoint(path As String) As String
            Dim buffer As New StringBuilder(32768)
            If Not GetVolumePathNameW(path, buffer, CUInt(buffer.Capacity)) Then Throw New Win32Exception()
            Return buffer.ToString()
        End Function

        Public Shared Sub ApplyLabel(root As String, label As String)
            If Not SetVolumeLabelW(root, label) Then Throw New Win32Exception()
        End Sub

        Public Shared Sub MakeDirectory(path As String)
            If Not CreateDirectoryW(path, IntPtr.Zero) Then Throw New Win32Exception()
        End Sub

        Public Shared Sub CopySafely(source As String, destination As String, token As CancellationToken,
                                     reportTransferred As Action(Of Long))
            Dim separator = destination.LastIndexOf("\"c)
            Dim temporaryPath = destination.Substring(0, separator + 1) & ".usb-copier-" & Guid.NewGuid().ToString("N") & ".partial"
            Dim shouldClean As Boolean = False
            token.ThrowIfCancellationRequested()
            Try
                ' COPY_FILE_FAIL_IF_EXISTS. The callback's PROGRESS_CANCEL asks Windows to delete its partial copy.
                Dim callback As CopyProgress = Function(total, transferred, streamSize, streamTransferred, streamNumber,
                                                       callbackReason, sourceFile, destinationFile, data)
                                                   If token.IsCancellationRequested Then Return 1UI
                                                   reportTransferred(transferred)
                                                   Return 0UI
                                               End Function
                If Not CopyFileExW(source, temporaryPath, callback, IntPtr.Zero, IntPtr.Zero, 1UI) Then
                    Dim errorCode = Marshal.GetLastWin32Error()
                    shouldClean = errorCode <> 80 AndAlso errorCode <> 183
                    token.ThrowIfCancellationRequested()
                    Throw New IOException("Could not copy " & source & ": " & New Win32Exception(errorCode).Message)
                End If
                shouldClean = True
                token.ThrowIfCancellationRequested()
                ' No overwrite: a late collision fails rather than replacing data.
                If Not MoveFileExW(temporaryPath, destination, 0UI) Then Throw New Win32Exception()
                shouldClean = False
            Finally
                If shouldClean AndAlso Not DeleteFileW(temporaryPath) Then
                    Dim errorCode = Marshal.GetLastWin32Error()
                    If errorCode <> 2 AndAlso errorCode <> 3 Then
                        ' A copied read-only attribute can prevent cleanup.
                        SetFileAttributesW(temporaryPath, 128UI)
                        If Not DeleteFileW(temporaryPath) Then
                            errorCode = Marshal.GetLastWin32Error()
                            If errorCode <> 2 AndAlso errorCode <> 3 Then
                                Throw New IOException("A partial file could not be removed: " & temporaryPath)
                            End If
                        End If
                    End If
                End If
            End Try
        End Sub
    End Class
End Class
