# NTagLib tests

Build the solution in Visual Studio for x64, then run the tests with Test
Explorer or the generated `NTagLib.Tests.exe`. The native TagLib library must
be built first, as for NTagLib itself.

Tests target behavior controlled by NTagLib's C++/CLI code.
Variations handled entirely inside TagLib do not need additional cases in this suite.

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



Initialize the submodule with `git submodule update --init --recursive` before
building. No personal audio directory is required. The cover used by the tests
is a one-pixel PNG embedded in the test source.

Tests that write files use `TestAudioFile` to create an isolated temporary
directory and clean it up on disposal, including after a failed assertion and
when the file is read-only. Source fixtures are never modified.

Only the relative-path test disables parallel execution because it temporarily
changes the process-wide current directory, restoring it in a `finally` block.
