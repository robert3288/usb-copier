# USB Copier

A Windows app for preparing multiple USB drives and copying the same files to each one. The project uses WinForms and targets .NET Framework 4.8.

![usb-copier](https://github.com/user-attachments/assets/c15ec747-6f3a-4cab-b199-20369ed44289)

**Format & Copy and Format Only erase the selected drives.** Back up anything you want to keep. Drives are unchecked when the list is loaded or refreshed. Verify the displayed drive letter, label, and size before approving the erase.

1. Use **Add files** or **Add folder** to build the source list. New picks are added to the list instead of replacing it. **Remove** drops highlighted entries and **Clear** empties the list. A folder is copied with its name, hierarchy, and empty directories.
2. Choose a filesystem and optionally a volume label. Check the removable drives you want to erase, or use **Select all drives** to check every drive in the list. Use **Clear selection** to uncheck them. Refreshing the list clears the selection.
3. Choose **Format & Copy** to erase each selected drive and copy the source list, or **Format only** to erase the selected drives without copying. Review the confirmation; the default is **No**.
4. Review the per-drive results. A drive that fails to format is not copied to. **Cancel** stops queued work and interrupts active copies; it does not undo an erase or interrupt a format already in progress. Completed files stay on their destinations.

Only directly accessible local sources and ready Windows removable volumes are supported. Junctions, symlinks, other reparse points, and network sources are rejected rather than followed. The app rejects duplicate destination paths and sources on the selected target volumes. Some USB devices present as fixed disks and are not listed.

## Build and test

Build `usb.sln` in Visual Studio with the .NET desktop development workload and .NET Framework 4.8 targeting pack, or run `msbuild usb.sln /p:Configuration=Release /p:GenerateManifests=false /p:SignManifests=false` from a Visual Studio Developer Command Prompt. The command builds the executable without the original ClickOnce signing certificate. The Windows workflow runs a source-planning test without touching removable drives. After it passes, its **usb-copier-windows-test** artifact contains an unsigned test executable, not a published release.

Do not test formatting on a drive with data you need. Unplug other removable drives and use only blank, disposable test USB drives. Before accepting formatting changes, check that **No** does not erase anything, **Format & Copy** with no sources is blocked, and a checked drive unplugged before confirmation is not replaced by another drive. Then test nested and empty folders, a label containing `&` and `^`, **Format only**, cancellation during copy and during a format, and the final per-drive status. Verify the resulting contents and label independently in File Explorer. On a spare drive, also compare its volume GUID before and after formatting using `mountvol E:\ /L` (replace `E:\` with that drive's root). USB Copier stops before applying the label or copying if Windows returns a different volume identity; do not accept the build for normal use until the removable-media tests pass.
