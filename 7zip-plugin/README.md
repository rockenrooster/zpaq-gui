# ZPAQ external codec plugin for 7-Zip

This directory builds a Windows external-codec DLL that registers five 7-Zip
compression methods backed by libzpaq:

| Method | ZPAQ level | Character |
|---|---|---|
| `Zpaq1` | `-m1` | fastest, LZ77 |
| `Zpaq2` | `-m2` | LZ77, slower compression, same decompression speed |
| `Zpaq3` | `-m3` | BWT / LZ77+CM hybrid |
| `Zpaq4` | `-m4` | context mixing, slow |
| `Zpaq5` | `-m5` | strongest context mixing, very slow |

The implementation is a C++ adapter implementing 7-Zip's `ICompressCoder`
directly over `libzpaq` (compiled into the DLL from the repository root; no
separate zpaq build is required). The adapter uses a framed, chunked stream,
so it does not retain an entire solid archive block in memory. The default
chunk is 4 MiB; each chunk is compressed as an independent single-block ZPAQ
stream.

## Scope

This lets 7-Zip use ZPAQ compression inside `.7z` archives. It is a codec
plugin, not a file-format plugin: it does not read or write `.zpaq` archives,
and archives it creates are `.7z` files, not journaling ZPAQ archives.

Archives using these methods need a compatible `ZpaqCodec.dll` installed to
extract them. The method IDs and framing are private to this project; see
[`FORMAT.md`](FORMAT.md).

## Prerequisites

- Windows 10 or later
- Visual Studio 2022 or later with **Desktop development with C++**
- CMake 3.24+
- Official 7-Zip source matching the build you intend to support
  (tag `26.01` at the time of writing)

The DLL architecture must match `7z.exe` (`x64`, `Win32`, or `ARM64`; the
ARM64 build defines `NOJIT`, so it runs the ZPAQL interpreter and is slower).

## Repository layout

The plugin lives inside the zpaq repository and compiles `../libzpaq.cpp`:

```text
zpaq/
  libzpaq.h
  libzpaq.cpp
  7zip-plugin/
    CMakeLists.txt
    cpp/
    scripts/
```

## Build

Obtain the official 7-Zip source tree separately, then run a Developer
PowerShell:

```powershell
cd D:\path\to\zpaq\7zip-plugin
.\scripts\build.ps1 -SevenZipSource D:\path\to\7zip-src -Architecture x64
```

The expected result is:

```text
7zip-plugin\build-x64\bin\Release\ZpaqCodec.dll
```

## Install

Run an elevated PowerShell because the default location is under Program
Files:

```powershell
.\scripts\install.ps1 -Dll .\build-x64\bin\Release\ZpaqCodec.dll
```

This copies the DLL to `%ProgramFiles%\7-Zip\Codecs`. Verify discovery:

```powershell
& "$env:ProgramFiles\7-Zip\7z.exe" i | Select-String Zpaq
```

## Create and verify archives

```powershell
7z a sample.7z .\input.bin -m0=Zpaq2
7z t sample.7z
7z x sample.7z -o.\out -y
fc.exe /b .\input.bin .\out\input.bin
```

Modern 7-Zip GUIs (verified against the 26.01 source) also list the five
methods in the Add-to-archive Compression-method drop-down for the `7z`
format: the dialog includes any external codec that reports an encoder,
exactly one stream, and `kIsFilter = false`, all of which this DLL does. The
GUI's compression-level selector has no effect on these methods; pick the
level through the method name instead. On older 7-Zip versions whose dialog
lacks external-codec support, use the command line or the Parameters field
(`m0=Zpaq2`) instead.

After installation, the included automated smoke test covers empty,
repetitive, cross-chunk random, solid, and partial-solid inputs:

```powershell
.\scripts\smoke-test.ps1                          # all five methods (slow)
.\scripts\smoke-test.ps1 -Methods Zpaq1,Zpaq3     # quick pass
```

## Design constraints

The codec resets ZPAQ state for every 4 MiB frame. Memory stays bounded,
streaming through 7-Zip works, solid archives decode incrementally, and
corruption is rejected frame by frame; the tradeoff is that compression
cannot learn across frame boundaries, so ratios trail a monolithic `zpaq`
archive, and per-frame model setup adds overhead. Incompressible frames are
stored raw.

`Zpaq4` and `Zpaq5` are context-mixing models: expect hundreds of megabytes
of memory per stream and speeds well under 1 MB/s on typical hardware. The
same model must be rebuilt to decompress, so extraction is equally slow.

The decoder allocates the exact declared output size for a frame, caps
libzpaq's output at that size, verifies the decoded byte count, respects
7-Zip's `outSize`, supports partial decoding for single-file extraction from
solid archives, and returns `S_FALSE` for malformed data. It implements
`ICompressSetFinishMode`, so 7-Zip can request full-stream validation when
required. As with any ZPAQ decoder, the compressed stream embeds the ZPAQL
decompression program that libzpaq executes (JIT-compiled on x86/x64); this
is inherent to the ZPAQ format.

## Before publishing archives

1. Freeze the method IDs and `FORMAT.md`; the included IDs use a random
   five-byte developer ID as recommended by 7-Zip.
2. Add golden archives for all five methods to CI.
3. Build and test against every 7-Zip version/architecture you support.
4. Fuzz the framed decoder against corrupted and truncated inputs.
5. Publish the DLL, source, build instructions, and applicable license
   notices together (see [`LICENSE-NOTICE.md`](LICENSE-NOTICE.md)).
