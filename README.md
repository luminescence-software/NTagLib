# NTagLib

NTagLib is a 64 bits C++/CLI library for tagging audio files with [TagLib](https://github.com/taglib/taglib) in managed code.

**NTagLib requires the [Visual C++ 2022](https://aka.ms/vs/17/release/vc_redist.x64.exe) runtime (x64).**

This library has been designed to be used with my tags editor, [Metatogger](https://www.luminescence-software.org/en/metatogger/about).

Here is a screenshot of that software:
![Screenshot of Metatogger](metatogger_main_fr.png)

Feel free to fork the code and [contribute](https://guides.github.com/activities/contributing-to-open-source/) to NTagLib.

## Building on Windows (x64)

Use an x64 Developer PowerShell for Visual Studio with MSVC v145, C++/CLI
support, the .NET 10 SDK, CMake and Ninja installed. Only Debug and Release
for x64 are supported. Build settings are defined directly in each project.

From the repository root, initialize TagLib and configure your vcpkg installation:

```powershell
git submodule update --init --recursive
$env:VCPKG_ROOT = 'C:\Tools\vcpkg' # Replace with your vcpkg installation.
$env:VCPKG_INSTALLED_DIR = Join-Path $PWD 'lib\vcpkg_installed'
& "$env:VCPKG_ROOT\vcpkg.exe" install zlib utfcpp --triplet x64-windows-static-md "--x-install-root=$env:VCPKG_INSTALLED_DIR"
Copy-Item lib/cmake/taglib/CMakePresets.json lib/vendor/taglib/CMakePresets.json

foreach ($configuration in 'Debug', 'Release') {
    cmake -S lib/vendor/taglib --preset "x64-$configuration"
    cmake --build "lib/obj/taglib/x64-$configuration"
    cmake --install "lib/obj/taglib/x64-$configuration"
}

MSBuild.exe Sources/NTagLib.sln /restore /m /p:Configuration=Debug /p:Platform=x64
MSBuild.exe Sources/NTagLib.sln /restore /m /p:Configuration=Release /p:Platform=x64
```

CMake intermediates go to `lib/obj/taglib`; installed TagLib libraries go to
`lib/bin/x64-Debug/taglib` and `lib/bin/x64-Release/taglib`. By default, project outputs and
intermediates stay in each project's `bin/x64/<configuration>` and
`obj` directories. These paths also work when building a project directly.

To reuse dependencies elsewhere, set `VCPKG_INSTALLED_DIR` to that installation
root before configuring TagLib and building NTagLib. MSBuild also accepts
`/p:VcpkgInstalledDir=...` and `/p:TagLibInstallDir=...` overrides. Without an
override, NTagLib looks for vcpkg dependencies in `lib/vcpkg_installed`.

## Reading tags from the command line

`TagsReader` accepts one or more audio-file paths:

```powershell
.\Sources\TagsReader\bin\x64\Release\TagsReader.exe "C:\Music\track.flac" "C:\Music\track.mp3"
```

File-read errors are reported to standard error with the affected path, and
processing continues with the remaining files. The exit code is `0` when all
files are read successfully, `1` when at least one file fails, and `2` when no
file paths are supplied.

## How to use the tagging API in C♯

```C#
using NTagLib;

// supports the following audio formats: MP3 (*.mp3), FLAC (*.flac), Opus (*.opus), Ogg Vorbis (*.ogg), WMA (*.wma) and MP4 audio (*.m4a: AAC, ALAC, AC3, EAC3, FLAC, DTS, Opus)
var tagger = new TaglibTagger(@"C:\MyFolder\MyAudioFile.flac");

// getting technical informations

string codecName = tagger.Codec; // "FLAC"
string codecVersion = tagger.CodecVersion; // "1.2.1"
int channelsCount = tagger.Channels; // 2
TimeSpan duration = tagger.Duration; // 0:05:23
int sampleRateInHertz = tagger.SampleRate; // 44100
int bitsPerSample = tagger.BitsPerSample; // 16

// getting or setting textual tags

// textual tags is stored in a dictionary where the key is the tag name in uppercase
Dictionary<string, List<string>> tagsRepository = tagger.Tags;
string? artist = tagger.GetTagValues(TagNameKey.Artist).FirstOrDefault();
tagger.AddTag(TagNameKey.Artist, "Artist 2", "Artist 3");
tagger.ReplaceTag(TagNameKey.Title, "All You Need Is Love");
tagger.RemoveTag(TagNameKey.Comment);
tagger.AddTag("MY_KEY_NAME", "Custom Tag Value");

// getting or setting embedded covers

List<Picture> pictures = tagger.Pictures;
if (pictures.Count != 0)
{
   Picture? mainPicture = pictures.FirstOrDefault(p => p.PictureType == PictureTypes.FrontCover);
   if (mainPicture == null) mainPicture = pictures[0];

   byte[] data = mainPicture.Data;
   string pictureMime = mainPicture.MimeType; // "image/jpeg"
}

pictures.Clear();

byte[] bytes = File.ReadAllBytes(@"C:\MyFolder\MyCover.jpg");
pictures.Add(new Picture(bytes, MimeTypes.JPEG, PictureTypes.FrontCover, String.Empty));

tagger.SaveTags(); // save changes
```

### MP3 tag versions

`TaglibOptions.MinId3Version` and `MaxId3Version` define the preferred ID3
version range. `SaveTags()` preserves the existing version within that range,
raising or lowering it to the nearest bound when necessary.

`MaxId3Version` is a preference rather than a strict limit. Tags that require
ID3v2.4 override it: ID3v2.4-only properties, multiple values for a property
other than genre, or a genre outside the standard ID3v1 list. Multiple standard
genres and distinct roles with one person per role remain compatible with
ID3v2.3. These rules preserve tag values even when both bounds are ID3v2.3.

## Licence

NTagLib is distributed under the same licensing conditions as [TagLib](https://github.com/taglib/taglib).

_Sylvain Rougeaux (Cyber Sinh)_
