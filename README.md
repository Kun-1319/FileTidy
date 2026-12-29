# FileTidy

[简体中文](README.zh-CN.md) · Windows 10 / 11 · .NET Framework 4.8 · [GPL-3.0-only](LICENSE)

**Preview files, compare duplicates and undo a batch of moves.** FileTidy is a portable Windows file organizer. Your files stay on your PC.

**[Download FileTidy.exe](https://github.com/Kun-1319/FileTidy/releases/latest/download/FileTidy.exe)** · [Releases](https://github.com/Kun-1319/FileTidy/releases) · [Source by version](https://github.com/Kun-1319/FileTidy/tags) · [Build from source](#build-from-source)

Did you download `Lecture archive.7z` twice? Select the second copy and press **Alt + P** to compare the files byte by byte and locate the copy to keep.

![The two lecture archives match. Preview and advice shows the other copy’s path and lists the archive contents.](docs/preview-en.png)

*The screenshots use sample files.* [All files](docs/files-en.png) · [Compact sidebar](docs/compact-en.png) · [Deletion review](docs/delete-en.png) · [Dark mode](docs/dark-en.png)

**New in 1.7.0** — Press **Ctrl + B** or use the top button on the white rail to collapse the glass sidebar. Folder icons still filter the list. Expand the sidebar again to see names and counts. Your search, checks and open preview stay in place.

![The lens follows the pointer across the five views in the bottom bar](docs/liquid.gif)

Hover or drag to move the lens. Click or lift your finger to switch views. Release outside or press **Esc** to cancel. FileTidy respects Windows animation settings.

If FileTidy helped you sort a folder, you can [star the project](https://github.com/Kun-1319/FileTidy) to find it again. The **Star on GitHub** button above Settings opens this page in your browser.

## Organize your first batch

Run `FileTidy.exe`. The initial scan leaves files in place. English is the default. Press **Ctrl + ,** for language and theme settings.

1. Click **+** in the sidebar, choose folders and click **Save**. Each scan covers one level. Add subfolders separately.
2. Preview a row with **Alt + P**. **Open file** uses a local app or shows properties for programs and installers. **Locate** opens the folder.
3. Check files with **Space**. Override suggestions with **Category**. Click **Organize**, review paths and confirm. Only checked files move.
4. Select a batch in **History** and click **Undo batch**. Edited files, missing files and occupied paths are skipped. Empty folders remain. Add any removed source folders back first. Undo still works if you deleted the rule.

**Ctrl + F** searches names and extensions. **Ctrl + A** checks the filtered list when focused. Filters clear checkmarks. **F5** and saving settings also reset manual categories.

<details>
<summary><strong>Example · Sort lecture notes with a custom rule</strong></summary>

Open **Settings → Rules → New rule**. Enter extensions `pdf, docx` and keyword `lecture`. Choose **Custom folder…**, enter `Course notes`, then click **Done → Save**.

| File in Downloads | Proposed path under Downloads |
| --- | --- |
| `Lecture 03.pdf` | `已整理\Course notes\Lecture 03.pdf` |
| `Reading list.pdf` | Uses the built-in category |

Set one condition or both. All specified conditions must match. Keywords are literal and case-insensitive. The first enabled match wins. Use supported extensions and one folder name. `已整理` (“Organized”) and built-in paths stay in Chinese. Screenshots use the month from the filename or, failing that, the modification date.

</details>

## Delete and recover

Click a row or check several files. Choose **Delete files** or press **Delete**. Checked items take priority. For one file, right-click it and choose **Delete this file…**. Review paths and sizes, then choose **Move to Recycle Bin**. FileTidy rechecks identities and protections, skips unverifiable files and has no permanent-delete command.

**Restore deleted files from the Windows Recycle Bin while they’re still there.** History only undoes moves. If a result is unconfirmed, check the original folder and the Recycle Bin. Removing an installer leaves installed software in place.

## Scope and privacy

- Use fixed local drives. Scans exclude roots, network paths, system and hidden folders, junctions, output folders, protected components, hidden or read-only files, links and unsupported types. Leave application dependencies in place.
- Same-drive moves free no space. Conflicts receive a number during preview. Later conflicts are skipped.
- **Duplicates** groups nonempty files by size and SHA-256. Advice separately verifies bytes. Check that the retained copy opens and you don’t need a backup. Age and size alone never trigger deletion advice.
- PDF and image previews use Windows components. OCR needs installed language packs and can err. Archive listings may use Windows `tar.exe`. External apps follow their own settings.
- FileTidy has no telemetry. Keep `%LOCALAPPDATA%\FileTidy` private. `settings.json`, backups and `History` can reveal paths and file identifiers. Keep History for undo. Unreadable settings pause scans. Saving replacements preserves the original as `.bak`.

## Build from source

Use 64-bit PowerShell on Windows with .NET SDK 6+, the .NET Framework 4.8 Targeting Pack and a Windows 10 or 11 SDK with `UnionMetadata\<version>\Windows.winmd`. Build outside system folders from the repository root. Local Roslyn requires no NuGet restore.

```powershell
.\build.ps1
.\FileTidy.exe
```

Open `index.html` for the local product page.

<details>
<summary><strong>Tests and contributions</strong></summary>

```powershell
.\Tests.exe smoke
.\Tests.exe render
.\Tests.exe brief
.\Tests.exe features
.\Tests.exe recycle
.\Tests.exe glass
```

These six suites use synthetic files under `.artifacts\checks`. `recycle` simulates removal without touching your Recycle Bin. `glass` checks motion at multiple time steps and exports the demo GIF. Display and compositor determine actual frame rate.

The optional `.\Tests.exe audit` **reads your real default folders** and prints aggregate counts. It is unnecessary for building or testing.

Use sample files in reports and redact private paths. Include conflict and failure tests for changes to moves, undo or duplicate detection.

</details>

FileTidy 1.7.0 is distributed under the [GNU General Public License version 3 only](LICENSE), without warranty.
