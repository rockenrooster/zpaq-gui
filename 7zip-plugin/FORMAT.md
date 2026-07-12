# Zpaq7z framed stream format, version 1

The 7-Zip method ID already selects the ZPAQ level (1 through 5). The stream
also contains a level byte so a mismatched or corrupted method is rejected.
All integer fields are unsigned little-endian.

## Stream header: 8 bytes

| Offset | Size | Meaning |
|---:|---:|---|
| 0 | 4 | ASCII magic `Z7Q1` |
| 4 | 1 | format version (`1`) |
| 5 | 1 | ZPAQ level: `1` through `5` |
| 6 | 1 | uncompressed chunk size as `log2`; encoder writes `22` (4 MiB) |
| 7 | 1 | flags/reserved; must be zero |

A decoder accepts chunk logs 16 through 26, which bounds a single chunk to
64 KiB through 64 MiB.

## Frame

Each frame starts with:

| Size | Meaning |
|---:|---|
| 4 | uncompressed size |
| 4 | packed size and flags |

Bit 31 of the packed-size field is the **stored/raw** flag. Bits 0 through 30
are the payload size. A raw frame must have equal packed and uncompressed
sizes. A compressed frame must be strictly smaller than its uncompressed size
and decodes into exactly the declared uncompressed size.

A compressed payload is one complete single-block ZPAQ level-2 stream as
produced by `libzpaq::compressBlock` with no SHA-1 trailer (the `.7z`
container already provides integrity checks). The encoder uses a 4 MiB
working chunk and stores the chunk raw whenever ZPAQ does not make it
smaller.

## Terminator

A frame whose two 32-bit words are both zero ends the stream. Any other frame
with a zero size is invalid.

## Registered method IDs

These are private project assignments, not IDs allocated by a registry. They
follow 7-Zip's random-ID convention: prefix `3F`, randomly generated five-byte
developer ID `6A B3 E4 46 D1`, and a two-byte method number:

| Name | ID | ZPAQ method string |
|---|---:|---|
| `Zpaq1` | `0x3F6AB3E446D10001` | `1` |
| `Zpaq2` | `0x3F6AB3E446D10002` | `2` |
| `Zpaq3` | `0x3F6AB3E446D10003` | `3` |
| `Zpaq4` | `0x3F6AB3E446D10004` | `4` |
| `Zpaq5` | `0x3F6AB3E446D10005` | `5` |

Do not change these after distributing archives. Changing the framing requires
a new format version, and an incompatible algorithm change should receive a
new method ID.
