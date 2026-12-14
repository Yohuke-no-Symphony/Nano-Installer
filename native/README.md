# LZMA2 codec

The C sources in `lzma/` are the unmodified single-threaded subset of Igor Pavlov's [LZMA SDK 25.01](https://www.7-zip.org/a/lzma2501.7z), SHA-256 `cbc3babd589d971e45971d787ff100be8aaa5eab15b2694497ec3e447009e1f2`. See [the SDK notice](lzma/lzma-sdk.txt). The builder loads the shared library. Windows AOT templates link the static library so that setup has no external codec prerequisite.
