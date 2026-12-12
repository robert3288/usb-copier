<Global.Microsoft.VisualBasic.CompilerServices.DesignerGenerated()>
Partial Class Form1
    Inherits System.Windows.Forms.Form

    'Form overrides dispose to clean up the component list.
    <System.Diagnostics.DebuggerNonUserCode()>
    Protected Overrides Sub Dispose(disposing As Boolean)
        Try
            If disposing AndAlso components IsNot Nothing Then
                components.Dispose()
            End If
        Finally
            MyBase.Dispose(disposing)
        End Try
    End Sub

    'Required by the Windows Form Designer
    Private components As System.ComponentModel.IContainer

    <System.Diagnostics.DebuggerStepThrough()>
    Private Sub InitializeComponent()
        Me.components = New System.ComponentModel.Container()
        Dim resources As New System.ComponentModel.ComponentResourceManager(GetType(Form1))
        Me.SourceGroupBox = New GroupBox() With {.Name = "SourceGroupBox", .Text = "Sources", .TabStop = False}
        Me.SourceButton = New Button() With {.Name = "SourceButton"}
        Me.ProgressBar = New ProgressBar() With {.Name = "ProgressBar", .TabStop = False}
        Me.ProgressLabel = New Label() With {.Name = "ProgressLabel", .Text = "Ready", .AutoSize = True}
        Me.CopyButton = New Button() With {.Name = "CopyButton"}
        Me.ToolTip1 = New ToolTip(Me.components)
        Me.LabelTextBox = New TextBox() With {.Name = "LabelTextBox", .AccessibleName = "Volume label"}
        Me.LabelLabel = New Label() With {.Name = "LabelLabel", .Text = "&Volume label", .AutoSize = True}
        Me.FileSystemComboBox = New ComboBox() With {.Name = "FileSystemComboBox", .DropDownStyle = ComboBoxStyle.DropDownList, .AccessibleName = "File system"}
        Me.FileSystemLabel = New Label() With {.Name = "FileSystemLabel", .Text = "File &system", .AutoSize = True}
        Me.AlertButton = New Button() With {.Name = "AlertButton"}
        Me.DestinationGroupBox = New GroupBox() With {.Name = "DestinationGroupBox", .Text = "Destination drives", .TabStop = False}
        Me.DestinationCheckedListBox = New CheckedListBox() With {.Name = "DestinationCheckedListBox", .CheckOnClick = True, .HorizontalScrollbar = True, .IntegralHeight = False}
        Me.ConcurrencyComboBox = New ComboBox() With {.Name = "ConcurrencyComboBox", .DropDownStyle = ComboBoxStyle.DropDownList, .AccessibleName = "Drives at once"}
        Me.ConcurrencyTopLabel = New Label() With {.Name = "ConcurrencyTopLabel", .Text = "Drives at &once", .AutoSize = True}
        Me.RefreshDrivesButton = New Button() With {.Name = "RefreshDrivesButton"}
        Me.SuspendLayout()
        Me.FileSystemComboBox.Items.AddRange(New Object() {"exFAT", "FAT16", "FAT32", "NTFS"})
        Me.ConcurrencyComboBox.Items.AddRange(New Object() {"1", "2", "3", "4", "5", "6", "7", "8", "9"})
        Me.AutoScaleDimensions = New System.Drawing.SizeF(96.0!, 96.0!)
        Me.AutoScaleMode = AutoScaleMode.Dpi
        Me.ClientSize = New System.Drawing.Size(900, 600)
        Me.MinimumSize = New System.Drawing.Size(840, 510)
        Me.Font = New System.Drawing.Font("Segoe UI", 10.0!)
        Me.FormBorderStyle = FormBorderStyle.Sizable
        Me.StartPosition = FormStartPosition.CenterScreen
        Me.Icon = CType(resources.GetObject("$this.Icon"), System.Drawing.Icon)
        Me.Name = "Form1"
        Me.Text = "USB Copier"
        Me.ResumeLayout(False)
    End Sub

    Friend WithEvents SourceGroupBox As GroupBox
    Friend WithEvents SourceButton As Button
    Friend WithEvents ProgressBar As ProgressBar
    Friend WithEvents ProgressLabel As Label
    Friend WithEvents CopyButton As Button
    Friend WithEvents ToolTip1 As ToolTip
    Friend WithEvents LabelTextBox As TextBox
    Friend WithEvents LabelLabel As Label
    Friend WithEvents FileSystemComboBox As ComboBox
    Friend WithEvents FileSystemLabel As Label
    Friend WithEvents AlertButton As Button
    Friend WithEvents DestinationGroupBox As GroupBox
    Friend WithEvents DestinationCheckedListBox As CheckedListBox
    Friend WithEvents ConcurrencyComboBox As ComboBox
    Friend WithEvents ConcurrencyTopLabel As Label
    Friend WithEvents RefreshDrivesButton As Button
End Class
