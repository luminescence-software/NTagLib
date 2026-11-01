# NTagLib tests

Build the solution in Visual Studio for x64, then run the tests with Test
Explorer or the generated `NTagLib.Tests.exe`. The native TagLib library must
be built first, as for NTagLib itself.

Tests target behavior controlled by NTagLib's C++/CLI code: managed/native
conversions, image signatures and MIME normalization, format dispatch, codec
labels, ID3 version selection and encoding options, argument validation, source
paths, and file-attribute handling.
Variations handled entirely inside TagLib, such as MPEG headers and WMA
compression modes, do not need additional cases in this suite.

The project copies these fixtures from the pinned TagLib submodule's
`tests/data` directory to `TestData` beside the test executable, preserving
the original filenames:

| Fixture | NTagLib behavior exercised |
| --- | --- |
| `no-tags.flac` | FLAC read/write path; setup for missing Vorbis comments and legacy ID3 decoding |
| `xing.mp3` | MP3 read/write path, ID3 rules and encoding handlers |
| `empty.ogg` | Vorbis read/write path; common write validation |
| `silence-1.wma` | WMA read/write path, audio-property mapping and rejected-property conversion |
| `has-tags.m4a` | AAC label, MP4 read/write path, conversion of multiple covers and replacement by one cover |
| `empty_alac.m4a` | The separate ALAC codec-label branch in NTagLib |
| `ac3.m4a`, `eac3.m4a`, `flac.m4a`, `opus.m4a` | Separate MP4 codec-label branches in NTagLib |
| `correctness_gain_silent_output.opus` | Opus read/write path |

Round-trip tests use one file per supported format to verify tag and picture
conversions. Audio-property assertions verify the managed field assignments
and millisecond-to-TimeSpan conversion. MP4 picture assertions also check
NTagLib's fallback type and description when those fields are absent.

MIME tests exercise NTagLib's signature checks and normalization directly,
including truncated signatures, aliases, null arguments and declared-type
precedence. They use in-memory byte arrays and require no audio files.

ID3 selection tests group option bounds and tag requirements into data rows.
Option tests prepare the initial version explicitly; tag cases cover standard
and arbitrary properties, standard and custom genres, and NTagLib's ID3v2.4-only
property table. A separate case covers distinct roles with one person per role.
These tests assert the version written in the ID3 header; tag conversions are
covered by the round-trip tests above.

Failed-save tests cover the MP3 path, the common writer, and restoration of
ReadOnly. Other attribute, validation and source-change tests exercise the
corresponding NTagLib logic, including after failure.

Initialize the submodule with `git submodule update --init --recursive` before
building. No personal audio directory is required. The cover used by the tests
is a one-pixel PNG embedded in the test source.

Tests that write files use `TestAudioFile` to create an isolated temporary
directory and clean it up on disposal, including after a failed assertion and
when the file is read-only. Source fixtures are never modified.

Only the relative-path test disables parallel execution because it temporarily
changes the process-wide current directory, restoring it in a `finally` block.
ID3 settings are immutable per instance and need no global restoration.
