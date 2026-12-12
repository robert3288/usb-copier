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
    Private ReadOnly formatOnlyButton As New Button()
    Private ReadOnly cancelJobButton As New Button()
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

        ConfigureControls()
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

    Private Sub ConfigureControls()
        SourceRichTextBox.Visible = False
        SourceRichTextBox.TabStop = False
        SourceButton.Text = "Add files"
        SourceButton.SetBounds(14, 24, 102, 23)
        ConfigureButton(addFolderButton, "Add folder", 14, 48, 102, 23)
        ConfigureButton(removeButton, "Remove", 14, 72, 102, 23)
        ConfigureButton(clearButton, "Clear", 14, 96, 102, 23)
        For Each button In {SourceButton, addFolderButton, removeButton, clearButton}
            button.Font = New Font("Tahoma", 9.0F)
        Next
        SourceGroupBox.Controls.AddRange(New Control() {addFolderButton, removeButton, clearButton, sourceList})
        sourceList.SetBounds(125, 24, 365, 95)
        sourceList.Font = SourceRichTextBox.Font
        sourceList.IntegralHeight = False
        sourceList.HorizontalScrollbar = True
        sourceList.SelectionMode = SelectionMode.MultiExtended
        CopyButton.Text = "Format && Copy"
        CopyButton.Font = New Font("Tahoma", 10.0F)
        ConfigureButton(formatOnlyButton, "Format only", 427, 406, 90, 27)
        ConfigureButton(cancelJobButton, "Cancel", 325, 406, 90, 27)
        Controls.AddRange(New Control() {formatOnlyButton, cancelJobButton})
        ClientSize = New Size(ClientSize.Width, 444)
        cancelJobButton.Enabled = False
        DestinationCheckedListBox.CheckOnClick = True
        FileSystemComboBox.DropDownStyle = ComboBoxStyle.DropDownList
        ConcurrencyComboBox.DropDownStyle = ComboBoxStyle.DropDownList
        AddHandler addFolderButton.Click, AddressOf AddFolder
        AddHandler removeButton.Click, AddressOf RemoveSources
        AddHandler clearButton.Click, AddressOf ClearSources
        AddHandler formatOnlyButton.Click, AddressOf FormatOnly
        AddHandler cancelJobButton.Click, AddressOf CancelJob
    End Sub

    Private Shared Sub ConfigureButton(button As Button, caption As String, x As Integer, y As Integer, width As Integer, height As Integer)
        button.Text = caption
        button.SetBounds(x, y, width, height)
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
        If failed > 0 Then ProgressLabel.Text = "Some drives unavailable"
    End Sub

    Private Sub RefreshDrivesButton_Click(sender As Object, e As EventArgs) Handles RefreshDrivesButton.Click
        ProgressLabel.Text = "Ready"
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

            ProgressBar.Maximum = targets.Length
            Dim progress As IProgress(Of String) = New Progress(Of String)(Sub(stage)
                If Not token.IsCancellationRequested Then ProgressLabel.Text = stage
            End Sub)
            Dim completed As IProgress(Of Integer) = New Progress(Of Integer)(Sub(unused)
                ProgressBar.Value = Math.Min(ProgressBar.Maximum, ProgressBar.Value + 1)
            End Sub)
            Dim results = Await ExecuteJobAsync(targets, entries, system, label, formatOnly, concurrency, progress, completed, token)
            ProgressLabel.Text = If(token.IsCancellationRequested, "Canceled", "Finished")
            ReloadDrives()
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

    Private Sub ShowResults(results As IEnumerable(Of String))
        Using report As New Form() With {
            .Text = "USB Copier results", .StartPosition = FormStartPosition.CenterParent,
            .ClientSize = New Size(640, 360), .MinimizeBox = False, .MaximizeBox = False
        }
            Dim content As New TextBox() With {
                .Multiline = True, .ReadOnly = True, .Dock = DockStyle.Fill, .ScrollBars = ScrollBars.Vertical,
                .Text = String.Join(Environment.NewLine & Environment.NewLine, results)
            }
            Dim closeReport As New Button() With {.Text = "Close", .Dock = DockStyle.Bottom, .DialogResult = DialogResult.OK}
            report.Controls.Add(content)
            report.Controls.Add(closeReport)
            report.AcceptButton = closeReport
            report.CancelButton = closeReport
            report.ShowDialog(Me)
        End Using
    End Sub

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
                                                   progress As IProgress(Of String), completed As IProgress(Of Integer),
                                                   token As CancellationToken) As Task(Of String())
        Using formatGate As New SemaphoreSlim(1), workGate As New SemaphoreSlim(concurrency)
            Dim volumeIds As New HashSet(Of String)(targets.Select(Function(target) target.VolumePath), PathComparer)
            Dim tasks As New List(Of Task(Of String))()
            For Each target In targets
                Dim targetForTask = target
                tasks.Add(Task.Run(Function() ProcessVolumeAsync(targetForTask, entries, volumeIds, system, label,
                                                                formatOnly, formatGate, workGate, progress, completed, token)))
            Next
            Return Await Task.WhenAll(tasks).ConfigureAwait(False)
        End Using
    End Function

    Private Shared Async Function ProcessVolumeAsync(target As TargetVolume, entries As List(Of CopyEntry),
                                                      volumeIds As HashSet(Of String), system As String, label As String,
                                                      formatOnly As Boolean, formatGate As SemaphoreSlim, workGate As SemaphoreSlim,
                                                      progress As IProgress(Of String), completed As IProgress(Of Integer),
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
                    progress.Report("Formatting " & target.Root)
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
                CheckTarget(target, False)
                If label.Length > 0 Then NativeVolume.ApplyLabel(target.VolumePath, label)
                If formatOnly Then Return target.ToString() & ": formatted successfully."

                stage = "Copy"
                Dim drive As New DriveInfo(target.Root)
                Dim required = entries.Where(Function(entry) Not entry.IsDirectory).Sum(Function(entry) entry.Length)
                If required > drive.AvailableFreeSpace Then Throw New IOException("There is not enough free space after formatting.")
                progress.Report("Copying to " & target.Root)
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
                        NativeVolume.CopySafely(entry.Source, destination, token)
                        copied += 1
                    End If
                Next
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
            completed.Report(1)
        End Try
    End Function

    Private Sub AlertButton_Click(sender As Object, e As EventArgs) Handles AlertButton.Click
        alert = Not alert
        AlertButton.BackgroundImage = If(alert, My.Resources.sound_on, My.Resources.sound_off)
    End Sub

    Private Sub ConcurrencyComboBox_SelectedIndexChanged(sender As Object, e As EventArgs) Handles ConcurrencyComboBox.SelectedIndexChanged
        ConcurrencyBottomLabel.Text = If(ConcurrencyComboBox.Text = "1", "drive at a time", "drives at a time")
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

        Public Shared Sub CopySafely(source As String, destination As String, token As CancellationToken)
            Dim separator = destination.LastIndexOf("\"c)
            Dim temporaryPath = destination.Substring(0, separator + 1) & ".usb-copier-" & Guid.NewGuid().ToString("N") & ".partial"
            Dim shouldClean As Boolean = False
            token.ThrowIfCancellationRequested()
            Try
                ' COPY_FILE_FAIL_IF_EXISTS. The callback's PROGRESS_CANCEL asks Windows to delete its partial copy.
                Dim callback As CopyProgress = Function(total, transferred, streamSize, streamTransferred, streamNumber,
                                                       callbackReason, sourceFile, destinationFile, data)
                                                   Return If(token.IsCancellationRequested, 1UI, 0UI)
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
