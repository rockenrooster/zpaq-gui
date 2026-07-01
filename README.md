# ZPAQ GUI

A small Windows GUI and right-click menu wrapper for ZPAQ 7.15.

This repo includes the original ZPAQ command-line source and binaries, plus a WinForms front end that can add, extract, list, and test `.zpaq` archives. The GUI can install per-user Explorer context menu entries for files, folders, and `.zpaq` archives.

## Quick Start

Run `ZpaqGui.exe`.

From the app you can:

- choose files or folders to add to an archive
- extract, list, or test an archive
- install or remove the Windows right-click menu entries

The context menu adds presets for:

- add to `.zpaq`
- add with methods `-m1` through `-m5`
- extract here
- extract to folder
- test or list an archive

Preset add and extract actions close automatically after successful completion. Add presets stay open when no archive change was made, so the output is visible.

## Command Line

Install the context menu:

```powershell
.\ZpaqGui.exe --install-context-menu
```

Remove the context menu:

```powershell
.\ZpaqGui.exe --uninstall-context-menu
```

Run a self-test:

```powershell
.\ZpaqGui.exe --self-test
```

## Build

Requires the .NET 8 SDK on Windows.

```powershell
dotnet build .\gui\ZpaqGui\ZpaqGui.csproj
dotnet publish .\gui\ZpaqGui\ZpaqGui.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:PublishTrimmed=false -o .\gui\ZpaqGui\bin\Release\publish
```

Copy the published `ZpaqGui.exe` to the repo root if you want the included install scripts and examples to use that build.

## ZPAQ

ZPAQ is a journaling archiver by Matt Mahoney. The original upstream notes are in `readme.txt`, with license details in `COPYING`.
