# Licensing notes

`libzpaq.h` and `libzpaq.cpp` are released into the public domain by Matt
Mahoney (see `COPYING` in the repository root), except for the portion of
`libzpaq.cpp` identified as `divsufsort.c` from libdivsufsort-lite, which
carries its own permissive license embedded in the file. The plugin sources
in this directory follow the repository's licensing.

The build compiles `CodecExports.cpp` and `DllExportsCompress.cpp` from the
separately obtained official 7-Zip source tree into the DLL. 7-Zip has its own
license terms, including LGPL-covered code. Keep the corresponding 7-Zip
source/version and this buildable glue available with any binary distribution,
and review the official 7-Zip license for your distribution model. This note
is not legal advice.

No 7-Zip source file is copied into this directory.
