#include "stdafx.h"

#include <asffile.h>
#include <asfproperties.h>
#include <audioproperties.h>
#include <flacfile.h>
#include <flacproperties.h>
#include <id3v1genres.h>
#include <id3v1tag.h>
#include <id3v2.h>
#include <id3v2tag.h>
#include <mp4file.h>
#include <mp4properties.h>
#include <mpegfile.h>
#include <msclr/marshal.h>
#include <msclr/marshal_cppstd.h>
#include <new>
#include <opusfile.h>
#include <string>
#include <string.h>
#include <taglib.h>
#include <tbytevector.h>
#include <tfile.h>
#include <tiostream.h>
#include <tlist.h>
#include <tpropertymap.h>
#include <tstring.h>
#include <tstringlist.h>
#include <tvariant.h>
#include <vorbisfile.h>
#include <windows.h>
#include <xiphcomment.h>

using namespace System;
using namespace System::IO;
using namespace System::Linq;
using namespace System::Collections::Generic;
using namespace System::Collections::ObjectModel;
using namespace System::Reflection;
using namespace System::Resources;

namespace
{
#pragma region Interop functions

    void throw_out_of_memory_exception()
    {
        throw gcnew OutOfMemoryException();
    }

    array<String^>^ PropertyMapToArray(const TagLib::PropertyMap& properties)
    {
        if (properties.size() == 0)
            return Array::Empty<String^>();

        auto tags = gcnew array<String^>(properties.size());
        int i = 0;
        for (auto it = properties.begin(); it != properties.end(); ++it, ++i)
            tags[i] = gcnew String(it->first.toCWString());

        return tags;
    }

    array<byte>^ ByteVectorToManagedArray(const TagLib::ByteVector& data)
    {
        if (data.size() == 0)
            return Array::Empty<byte>();

        auto buffer = gcnew array<byte>(data.size());
        const pin_ptr<byte> p = &buffer[0];
        memcpy(p, data.data(), data.size());
        return buffer;
    }

    TagLib::ByteVector ManagedArrayToByteVector(array<byte>^ data)
    {
        if (data->Length == 0)
        {
            TagLib::ByteVector buffer;
            return buffer;
        }

        const pin_ptr<byte> p = &data[0];
        unsigned char* pby = p;
        const char* pch = reinterpret_cast<char*>(pby);
        TagLib::ByteVector buffer(pch, data->Length);
        return buffer;
    }

#pragma endregion
}

namespace NTagLib
{
#pragma region Cover support

    public ref class PictureTypes abstract sealed
    {
    private:
        static initonly ReadOnlyCollection<String^>^ types = Array::AsReadOnly(gcnew array<String^> {
            Other, FileIcon, OtherFileIcon, FrontCover, BackCover, LeafletPage, Media, LeadArtist,
                Artist, Conductor, Band, Composer, Lyricist, RecordingLocation, DuringRecording, DuringPerformance,
                MovieScreenCapture, ColouredFish, Illustration, BandLogo, PublisherLogo
        });

        static initonly HashSet<String^>^ typesLookup = gcnew HashSet<String^>(types, StringComparer::Ordinal);

    public:
        literal String^ Other = "Other";
        literal String^ FileIcon = "File Icon";
        literal String^ OtherFileIcon = "Other File Icon";
        literal String^ FrontCover = "Front Cover";
        literal String^ BackCover = "Back Cover";
        literal String^ LeafletPage = "Leaflet Page";
        literal String^ Media = "Media";
        literal String^ LeadArtist = "Lead Artist";
        literal String^ Artist = "Artist";
        literal String^ Conductor = "Conductor";
        literal String^ Band = "Band";
        literal String^ Composer = "Composer";
        literal String^ Lyricist = "Lyricist";
        literal String^ RecordingLocation = "Recording Location";
        literal String^ DuringRecording = "During Recording";
        literal String^ DuringPerformance = "During Performance";
        literal String^ MovieScreenCapture = "Movie Screen Capture";
        literal String^ ColouredFish = "Coloured Fish";
        literal String^ Illustration = "Illustration";
        literal String^ BandLogo = "Band Logo";
        literal String^ PublisherLogo = "Publisher Logo";

        static ReadOnlyCollection<String^>^ GetAllTypes()
        {
            return types;
        }

        static String^ Normalize(String^ pictureType)
        {
            return typesLookup->Contains(pictureType) ? pictureType : FrontCover;
        }
    };

    public ref class MimeTypes abstract sealed
    {
    public:
        literal String^ JPEG = "image/jpeg";
        literal String^ PNG = "image/png";
        literal String^ GIF = "image/gif";
        literal String^ BMP = "image/bmp";
        literal String^ WebP = "image/webp";
        literal String^ AVIF = "image/avif";
        literal String^ Unknown = "application/octet-stream";

        static String^ Normalize(String^ mimeType, array<byte>^ data)
        {
            if (mimeType != nullptr)
            {
                if (mimeType->Contains("jpg", StringComparison::OrdinalIgnoreCase) || mimeType->Contains("jpeg", StringComparison::OrdinalIgnoreCase))
                    return JPEG;

                if (mimeType->Contains("png", StringComparison::OrdinalIgnoreCase))
                    return PNG;

                if (mimeType->Contains("webp", StringComparison::OrdinalIgnoreCase))
                    return WebP;

                if (mimeType->Contains("avif", StringComparison::OrdinalIgnoreCase))
                    return AVIF;

                if (mimeType->Contains("gif", StringComparison::OrdinalIgnoreCase))
                    return GIF;

                if (mimeType->Contains("bmp", StringComparison::OrdinalIgnoreCase))
                    return BMP;
            }

            if (data != nullptr)
                return GetMimeTypeFromData(data);

            return Unknown;
        }

        static String^ GetMimeTypeFromData(array<byte>^ data)
        {
            // https://en.wikipedia.org/wiki/List_of_file_signatures

            if (data->Length >= 3 &&
                data[0] == 0xFF &&
                data[1] == 0xD8 &&
                data[2] == 0xFF)
                return JPEG;

            if (data->Length >= 8 &&
                data[0] == 0x89 &&
                data[1] == 0x50 &&
                data[2] == 0x4E &&
                data[3] == 0x47 &&
                data[4] == 0x0D &&
                data[5] == 0x0A &&
                data[6] == 0x1A &&
                data[7] == 0x0A)
                return PNG;

            if (data->Length >= 12 &&
                data[0] == 0x52 &&
                data[1] == 0x49 &&
                data[2] == 0x46 &&
                data[3] == 0x46 &&
                data[8] == 0x57 &&
                data[9] == 0x45 &&
                data[10] == 0x42 &&
                data[11] == 0x50)
                return WebP;

            if (data->Length >= 12 &&
                data[4] == 0x66 &&
                data[5] == 0x74 &&
                data[6] == 0x79 &&
                data[7] == 0x70 &&
                data[8] == 0x61 &&
                data[9] == 0x76 &&
                data[10] == 0x69 &&
                data[11] == 0x66)
                return AVIF;

            if (data->Length >= 4 &&
                data[0] == 0x47 &&
                data[1] == 0x49 &&
                data[2] == 0x46 &&
                data[3] == 0x38)
                return GIF;

            if (data->Length >= 2 &&
                data[0] == 0x42 &&
                data[1] == 0x4D)
                return BMP;

            return Unknown;
        }
    };

    public ref class Picture
    {
    private:
        initonly array<byte>^ _data;
        initonly String^ _mimeType;
        initonly String^ _pictureType;
        initonly String^ _description;

    internal:
        Picture(const TagLib::ByteVector& data, const TagLib::String& mimeType, const TagLib::String& pictureType, const TagLib::String& description)
        {
            if (data.isEmpty())
                throw gcnew ArgumentException("The picture data is empty.");

            _data = ByteVectorToManagedArray(data);
            _mimeType = MimeTypes::Normalize(gcnew String(mimeType.toCString()), _data);
            _pictureType = PictureTypes::Normalize(gcnew String(pictureType.toCString()));
            _description = description.isEmpty() ? String::Empty : gcnew String(description.toCWString());
        }

    public:
        Picture(array<byte>^ data, String^ mimeType, String^ pictureType, String^ description)
        {
            ArgumentNullException::ThrowIfNull(data, "data");

            if (data->Length == 0)
                throw gcnew ArgumentException("The picture data is empty.");

            _data = data;
            _mimeType = MimeTypes::Normalize(mimeType, data);
            _pictureType = PictureTypes::Normalize(pictureType);
            _description = description != nullptr ? description : String::Empty;
        }

        property array<byte>^ Data { array<byte>^ get() { return _data; } }
        property String^ MimeType { String^ get() { return _mimeType; } }
        property String^ PictureType { String^ get() { return _pictureType; } }
        property String^ Description { String^ get() { return _description; } }
    };

#pragma endregion

#pragma region Helper classes

    class ID3StringHandler final : public TagLib::ID3v2::Latin1StringHandler, public TagLib::ID3v1::StringHandler
    {
    private:
        int codepage;

        static std::wstring ConvertEncoding(const char* data, unsigned int size, int codepage)
        {
            std::wstring utf16;
            const int utf16Length = MultiByteToWideChar(codepage, 0, data, size, nullptr, 0);
            utf16.resize(utf16Length);
            MultiByteToWideChar(codepage, 0, data, size, &utf16[0], utf16Length);
            return utf16;
        }

    public:
        explicit ID3StringHandler(int cp = 0) : codepage(cp) {}

        TagLib::String parse(const TagLib::ByteVector& data) const override
        {
            return ConvertEncoding(data.data(), data.size(), codepage);
        }

        int getCodepage() const { return codepage; }
    };

    // TagLib's ID3 handlers are global, including those used by FLAC's legacy
    // tags. Keep them installed and alive until the native file is destroyed.
    class ID3StringHandlerScope final
    {
    private:
        inline static SRWLOCK syncRoot = SRWLOCK_INIT;
        const ID3StringHandler handler;

    public:
        ID3StringHandlerScope(int codepage, bool overrideEncoding) : handler(codepage)
        {
            AcquireSRWLockExclusive(&syncRoot);
            TagLib::ID3v2::Tag::setLatin1StringHandler(overrideEncoding ? &handler : nullptr);
            TagLib::ID3v1::Tag::setStringHandler(overrideEncoding ? &handler : nullptr);
        }

        ~ID3StringHandlerScope()
        {
            TagLib::ID3v2::Tag::setLatin1StringHandler(nullptr);
            TagLib::ID3v1::Tag::setStringHandler(nullptr);
            ReleaseSRWLockExclusive(&syncRoot);
        }

        ID3StringHandlerScope(const ID3StringHandlerScope&) = delete;
        ID3StringHandlerScope& operator=(const ID3StringHandlerScope&) = delete;
    };

    private ref class ResourceStrings abstract sealed
    {
    private:
        static initonly ResourceManager^ rm = gcnew ResourceManager("NTagLib.NTagLibStrings", Assembly::GetExecutingAssembly());

    public:
        static String^ GetString(String^ keyword) { return rm->GetString(keyword); }
    };

    public enum class Id3Version
    {
        id3v23 = 3,
        id3v24 = 4
    };

    public enum class AudioFileFormat
    {
        Unknow, Mp3, Flac, Ogg, Opus, Wma, M4a
    };

    public ref class AudioFileFormats abstract sealed
    {
    private:
        static initonly Dictionary<String^, AudioFileFormat>^ extFormats = gcnew Dictionary<String^, AudioFileFormat>(StringComparer::OrdinalIgnoreCase);

    public:
        static AudioFileFormats()
        {
            for each (AudioFileFormat format in Enum::GetValues<AudioFileFormat>())
            {
                if (format != AudioFileFormat::Unknow)
                    extFormats->Add(GetExtension(format), format);
            }
        }

        static AudioFileFormat FromExtension(String^ path)
        {
            auto format = AudioFileFormat::Unknow;
            extFormats->TryGetValue(Path::GetExtension(path), format);
            return format;
        }

        static String^ GetExtension(AudioFileFormat format)
        {
            switch (format)
            {
            case AudioFileFormat::Mp3:
                return ".mp3";
            case AudioFileFormat::Flac:
                return ".flac";
            case AudioFileFormat::Ogg:
                return ".ogg";
            case AudioFileFormat::Opus:
                return ".opus";
            case AudioFileFormat::Wma:
                return ".wma";
            case AudioFileFormat::M4a:
                return ".m4a";
            default:
                throw gcnew ArgumentException("Unknown format.", "format");
            }
        }

        static String^ GetDescription(AudioFileFormat format)
        {
            switch (format)
            {
            case AudioFileFormat::Mp3:
                return "MP3 (MPEG-1/2 Audio Layer 3)";
            case AudioFileFormat::Flac:
                return "FLAC (Free Lossless Audio Codec)";
            case AudioFileFormat::Ogg:
                return "Ogg Vorbis";
            case AudioFileFormat::Opus:
                return "Opus";
            case AudioFileFormat::Wma:
                return "WMA (Windows Media Audio)";
            case AudioFileFormat::M4a:
                return "AAC (Advanced Audio Coding) - ALAC (Apple Lossless Audio Codec)";
            default:
                throw gcnew ArgumentException("Unknown format.", "format");
            }
        }
    };

    public ref class TaglibOptions sealed
    {
    private:
        initonly Id3Version minId3Version;
        initonly Id3Version maxId3Version;
        initonly bool overrideID3Latin1EncodingCodepage;
        initonly int id3Latin1EncodingCodepage;
        static initonly TaglibOptions^ defaultOptions = gcnew TaglibOptions();

    public:
        TaglibOptions(Id3Version minId3Version, Id3Version maxId3Version, bool overrideID3Latin1EncodingCodepage, int id3Latin1EncodingCodepage)
        {
            if (minId3Version != Id3Version::id3v23 && minId3Version != Id3Version::id3v24)
                throw gcnew ArgumentOutOfRangeException("minId3Version");

            if (maxId3Version != Id3Version::id3v23 && maxId3Version != Id3Version::id3v24)
                throw gcnew ArgumentOutOfRangeException("maxId3Version");

            if (minId3Version > maxId3Version)
                throw gcnew ArgumentException("The minimum ID3 version must not exceed the maximum.", "minId3Version");

            // Resolve the system default once so the instance keeps a concrete code page.
            if (id3Latin1EncodingCodepage == 0)
                id3Latin1EncodingCodepage = static_cast<int>(GetACP());

            if (id3Latin1EncodingCodepage < 0 || !IsValidCodePage(static_cast<UINT>(id3Latin1EncodingCodepage)))
                throw gcnew ArgumentOutOfRangeException("id3Latin1EncodingCodepage");

            this->minId3Version = minId3Version;
            this->maxId3Version = maxId3Version;
            this->overrideID3Latin1EncodingCodepage = overrideID3Latin1EncodingCodepage;
            this->id3Latin1EncodingCodepage = id3Latin1EncodingCodepage;
        }

        TaglibOptions() : TaglibOptions(Id3Version::id3v23, Id3Version::id3v24, true, 0) {}
        TaglibOptions(int id3Latin1EncodingCodepage) : TaglibOptions(Id3Version::id3v23, Id3Version::id3v24, true, id3Latin1EncodingCodepage) {}
        TaglibOptions(Id3Version minId3Version, Id3Version maxId3Version) : TaglibOptions(minId3Version, maxId3Version, true, 0) {}

        static property TaglibOptions^ Default { TaglibOptions^ get() { return defaultOptions; } }
        property Id3Version MinId3Version { Id3Version get() { return minId3Version; } }
        property Id3Version MaxId3Version { Id3Version get() { return maxId3Version; } }
        property bool OverrideID3Latin1EncodingCodepage { bool get() { return overrideID3Latin1EncodingCodepage; } }
        property int ID3Latin1EncodingCodepage { int get() { return id3Latin1EncodingCodepage; } }
    };

    public ref class TagNameKey abstract sealed
    {
    private:
        static initonly ReadOnlyCollection<String^>^ names = Array::AsReadOnly(gcnew array<String^> {
            AcoustidFingerprint, AcoustidID, Album, AlbumArtist, AlbumArtistSort, AlbumSort, Arranger, Artist, ArtistSort, ArtistWebPage, AudioSourceWebPage,
            BPM,
            Comment, Compilation, Composer, ComposerSort, Conductor, Copyright, CopyrightURL,
            Date, DiscNumber, DiscSubtitle, DJMixer,
            EncodedBy, Encoding, EncodingTime, Engineer,
            FileType, FileWebPage,
            Genre,
            InitialKey, ISRC,
            Label, Language, Length, Lyricist, Lyrics,
            Media, Mixer, Mood, MusicBrainzAlbumArtistID, MusicBrainzAlbumID, MusicBrainzArtistID, MusicBrainzReleaseGroupID, MusicBrainzReleaseTrackID, MusicBrainzTrackID, MusicBrainzWorkID, MusicipPUID,
            OriginalAlbum, OriginalArtist, OriginalDate, OriginalFilename, OriginalLyricist, Owner,
            PaymentWebPage, Performer, PlaylistDelay, ProducedNotice, Producer, PublisherWebPage,
            RadioStation, RadioStationOwner, RadioStationWebPage, ReleaseCountry, ReleaseDate, ReleaseStatus, ReleaseType, Remixer,
            Subtitle,
            TaggingDate, Title, TitleSort, TrackNumber,
            URL,
            Work
        });

        static initonly ReadOnlyCollection<String^>^ unsupportedFramesId3v23 = Array::AsReadOnly(gcnew array<String^> {
            AlbumSort, ArtistSort, ComposerSort, DiscSubtitle, EncodingTime, Mood, ProducedNotice, ReleaseDate, TaggingDate, TitleSort
        });

    public:
        literal String^ AcoustidFingerprint = "ACOUSTID_FINGERPRINT"; // TXXX
        literal String^ AcoustidID = "ACOUSTID_ID"; // TXXX
        literal String^ Album = "ALBUM"; // TALB
        literal String^ AlbumArtist = "ALBUMARTIST"; // TPE2
        literal String^ AlbumArtistSort = "ALBUMARTISTSORT"; // TSO2, non-standard, used by iTunes
        literal String^ AlbumSort = "ALBUMSORT"; // TSOA
        literal String^ Arranger = "ARRANGER"; // TIPL
        literal String^ Artist = "ARTIST"; // TPE1
        literal String^ ArtistSort = "ARTISTSORT"; // TSOP
        literal String^ ArtistWebPage = "ARTISTWEBPAGE"; // WOAR
        literal String^ AudioSourceWebPage = "AUDIOSOURCEWEBPAGE"; // WOAS
        literal String^ BPM = "BPM"; // TBPM
        literal String^ Comment = "COMMENT"; // COMM
        literal String^ Compilation = "COMPILATION"; //TCMP
        literal String^ Composer = "COMPOSER"; // TCOM
        literal String^ ComposerSort = "COMPOSERSORT"; // TSOC
        literal String^ Conductor = "CONDUCTOR"; // TPE3
        literal String^ Copyright = "COPYRIGHT"; // TCOP
        literal String^ CopyrightURL = "COPYRIGHTURL"; // WCOP
        literal String^ Date = "DATE"; // TDRC
        literal String^ DiscNumber = "DISCNUMBER"; // TPOS
        literal String^ DiscSubtitle = "DISCSUBTITLE"; // TSST
        literal String^ DJMixer = "DJMIXER"; // TIPL
        literal String^ EncodedBy = "ENCODEDBY"; // TENC
        literal String^ Encoding = "ENCODING"; // TSSE
        literal String^ EncodingTime = "ENCODINGTIME"; // TDEN
        literal String^ Engineer = "ENGINEER"; // TIPL
        literal String^ FileType = "FILETYPE"; // TFLT
        literal String^ FileWebPage = "FILEWEBPAGE"; // WOAF
        literal String^ Genre = "GENRE"; // TCON
        literal String^ InitialKey = "INITIALKEY"; // TKEY
        literal String^ ISRC = "ISRC"; // TSRC
        literal String^ Label = "LABEL"; // TPUB
        literal String^ Language = "LANGUAGE"; // TLAN
        literal String^ Length = "LENGTH"; // TLEN
        literal String^ Lyricist = "LYRICIST"; // TEXT
        literal String^ Lyrics = "LYRICS"; // USLT
        literal String^ Media = "MEDIA"; // TMED
        literal String^ Mixer = "MIXER"; // TIPL
        literal String^ Mood = "MOOD"; // TMOO
        literal String^ MusicBrainzAlbumArtistID = "MUSICBRAINZ_ALBUMARTISTID"; // TXXX
        literal String^ MusicBrainzAlbumID = "MUSICBRAINZ_ALBUMID"; // TXXX
        literal String^ MusicBrainzArtistID = "MUSICBRAINZ_ARTISTID"; // TXXX
        literal String^ MusicBrainzReleaseGroupID = "MUSICBRAINZ_RELEASEGROUPID"; // TXXX
        literal String^ MusicBrainzReleaseTrackID = "MUSICBRAINZ_RELEASETRACKID"; // TXXX
        literal String^ MusicBrainzTrackID = "MUSICBRAINZ_TRACKID"; // UFID
        literal String^ MusicBrainzWorkID = "MUSICBRAINZ_WORKID"; // TXXX
        literal String^ MusicipPUID = "MUSICIP_PUID"; // TXXX
        literal String^ OriginalAlbum = "ORIGINALALBUM"; // TOAL
        literal String^ OriginalArtist = "ORIGINALARTIST"; // TOPE
        literal String^ OriginalDate = "ORIGINALDATE"; // TDOR
        literal String^ OriginalFilename = "ORIGINALFILENAME"; // TOFN
        literal String^ OriginalLyricist = "ORIGINALLYRICIST"; // TOLY
        literal String^ Owner = "OWNER"; // TOWN
        literal String^ PaymentWebPage = "PAYMENTWEBPAGE"; // WPAY
        literal String^ Performer = "PERFORMER:<instrument>"; // TMCL
        literal String^ PlaylistDelay = "PLAYLISTDELAY"; // TDLY
        literal String^ ProducedNotice = "PRODUCEDNOTICE"; // TPRO
        literal String^ Producer = "PRODUCER"; // TIPL
        literal String^ PublisherWebPage = "PUBLISHERWEBPAGE"; // WPUB
        literal String^ RadioStation = "RADIOSTATION"; // TRSN
        literal String^ RadioStationOwner = "RADIOSTATIONOWNER"; // TRSO
        literal String^ RadioStationWebPage = "RADIOSTATIONWEBPAGE"; // WORS
        literal String^ ReleaseCountry = "RELEASECOUNTRY"; // TXXX
        literal String^ ReleaseDate = "RELEASEDATE"; // TDRL
        literal String^ ReleaseStatus = "RELEASESTATUS"; // TXXX
        literal String^ ReleaseType = "RELEASETYPE"; // TXXX
        literal String^ Remixer = "REMIXER"; // TPE4
        literal String^ Subtitle = "SUBTITLE"; // TIT3
        literal String^ TaggingDate = "TAGGINGDATE"; // TDTG
        literal String^ Title = "TITLE"; // TIT2
        literal String^ TitleSort = "TITLESORT"; // TSOT
        literal String^ TrackNumber = "TRACKNUMBER"; // TRCK
        literal String^ URL = "URL"; // WXXX
        literal String^ Work = "WORK"; // TIT1

        static ReadOnlyCollection<String^>^ GetAllNames()
        {
            return names;
        }

        static ReadOnlyCollection<String^>^ GetUnsupportedId3v23Frames()
        {
            return unsupportedFramesId3v23;
        }
    };

    public ref class ID3v1GenresCollection sealed : List<String^>
    {
    private:
        static initonly ReadOnlyCollection<String^>^ allGenres = (gcnew ID3v1GenresCollection(true))->AsReadOnly();

    public:
        ID3v1GenresCollection(bool sort)
        {
            TagLib::StringList genres = TagLib::ID3v1::genreList();
            for each (auto genre in genres)
                Add(gcnew String(genre.toCWString()));

            if (sort)
                Sort();
        }

        ID3v1GenresCollection() : ID3v1GenresCollection(true) {}

        static ReadOnlyCollection<String^>^ GetAllGenres()
        {
            return allGenres;
        }
    };

    [AttributeUsage(AttributeTargets::Class, AllowMultiple = true)]
        public ref class FileFormatAttribute sealed : Attribute
    {
    private:
        initonly AudioFileFormat _format;

    public:
        FileFormatAttribute(AudioFileFormat format)
        {
            _format = format;
        }

        property String^ Extension { String^ get() { return AudioFileFormats::GetExtension(_format); } }
        property String^ File { String^ get() { return AudioFileFormats::GetDescription(_format); } }
    };

    // FileFormatException has been moved from System.IO.dll to System.IO.Packaging.dll, and is no longer .NET built-in.
    [Serializable]
        public ref class InvalidFileFormatException : /*File*/FormatException
    {
    public:
        InvalidFileFormatException(String^ message) : FormatException(message) {}
    };

    [Serializable]
        public ref class NotSupportedFileFormatException : /*File*/FormatException
    {
    public:
        NotSupportedFileFormatException(String^ message) : FormatException(message) {}
    };

#pragma endregion
}

namespace
{
#pragma region Helper functions

    TagLib::PropertyMap GetPropertiesFromTags(Dictionary<String^, List<String^>^>^ tags)
    {
        TagLib::PropertyMap properties;

        for each (auto kvp in tags)
        {
            TagLib::String key = msclr::interop::marshal_as<std::wstring>(kvp.Key);
            TagLib::StringList values;

            for each (auto value in kvp.Value)
                values.append(msclr::interop::marshal_as<std::wstring>(value));

            properties.insert(key, values);
        }

        return properties;
    }

    Dictionary<String^, List<String^>^>^ GetTagsFromProperties(const TagLib::PropertyMap& properties)
    {
        auto tags = gcnew Dictionary<String^, List<String^>^>(properties.size(), StringComparer::OrdinalIgnoreCase);

        for (auto it = properties.begin(); it != properties.end(); ++it)
        {
            TagLib::String tag = it->first;
            TagLib::StringList values = it->second;

            auto ntag = gcnew String(tag.toCWString());
            tags->Add(ntag, gcnew List<String^>(values.size()));

            for (auto it2 = values.begin(); it2 != values.end(); ++it2)
                tags[ntag]->Add(gcnew String(it2->toCWString()));
        }

        return tags;
    }

    List<NTagLib::Picture^>^ GetCoversFromComplexProperties(const TagLib::List<TagLib::VariantMap>& properties)
    {
        auto pictures = gcnew List<NTagLib::Picture^>(properties.size());
        for (const auto& cover : properties)
        {
            auto data = cover.value("data").value<TagLib::ByteVector>();
            if (data.isEmpty())
                continue;

            auto mimeType = cover.value("mimeType").value<TagLib::String>();
            auto pictureType = cover.value("pictureType").value<TagLib::String>();
            auto description = cover.value("description").value<TagLib::String>();

            pictures->Add(gcnew NTagLib::Picture(data, mimeType, pictureType, description));
        }

        return pictures;
    }

    TagLib::List<TagLib::VariantMap> GetComplexPropertiesFromCovers(List<NTagLib::Picture^>^ covers)
    {
        TagLib::List<TagLib::VariantMap> pictures;
        for each (auto cover in covers)
        {
            TagLib::VariantMap picture;
            picture.insert("data", ManagedArrayToByteVector(cover->Data));
            picture.insert("mimeType", TagLib::String(msclr::interop::marshal_as<std::string>(cover->MimeType)));
            picture.insert("pictureType", TagLib::String(msclr::interop::marshal_as<std::string>(cover->PictureType)));
            picture.insert("description", TagLib::String(msclr::interop::marshal_as<std::wstring>(cover->Description)));

            pictures.append(picture);
        }

        return pictures;
    }

#pragma endregion
}

namespace NTagLib
{
#pragma region TaglibTagger class

    constexpr auto PICTURE_KEY = "PICTURE";

    [FileFormat(AudioFileFormat::Mp3)]
    [FileFormat(AudioFileFormat::Flac)]
    [FileFormat(AudioFileFormat::Ogg)]
    [FileFormat(AudioFileFormat::Opus)]
    [FileFormat(AudioFileFormat::Wma)]
    [FileFormat(AudioFileFormat::M4a)]
    public ref class TaglibTagger
    {
    private:
        String^ fullPath;
        initonly TaglibOptions^ options;

        String^ codec;
        String^ codecVersion;
        int channels;
        TimeSpan duration;
        int bitrate;
        int sampleRate;
        int bitsPerSample;

        Dictionary<String^, List<String^>^>^ tags;
        List<Picture^>^ pictures;

        static initonly Dictionary<String^, String^>^ s_vorbisVersionMap;
        static initonly HashSet<String^>^ s_id3v1GenresSet;

        static String^ GetVorbisVersionFromVendor(String^ vendor)
        {
            if (vendor->StartsWith("AO; aoTuV"))
                return "Vorbis aoTuV";

            String^ version;
            s_vorbisVersionMap->TryGetValue(vendor, version);
            return version;
        }

        static void VerifyFile(const TagLib::File& file, bool writeAccessRequired)
        {
            if (!file.isOpen())
                throw gcnew IOException(ResourceStrings::GetString("CannotOpenFile"));

            if (!file.isValid() || (!writeAccessRequired && file.audioProperties() == nullptr))
                throw gcnew InvalidFileFormatException(ResourceStrings::GetString("InvalidAudioFile"));

            if (writeAccessRequired && file.readOnly())
                throw gcnew IOException(ResourceStrings::GetString("CannotWriteFile"));
        }

        void VerifyWriteResult(bool success)
        {
            if (!success)
                throw gcnew IOException(ResourceStrings::GetString("CannotWriteFile"));
        }

        void ReadTags(String^ path)
        {
            path = Path::GetFullPath(path);
            if (!File::Exists(path))
                throw gcnew FileNotFoundException(ResourceStrings::GetString("FileNotFound"), path);

            switch (AudioFileFormats::FromExtension(path))
            {
            case AudioFileFormat::Mp3:
                ReadMp3File(path);
                break;
            case AudioFileFormat::Flac:
                ReadFlacFile(path);
                break;
            case AudioFileFormat::Ogg:
                ReadOggFile(path);
                break;
            case AudioFileFormat::Opus:
                ReadOpusFile(path);
                break;
            case AudioFileFormat::Wma:
                ReadWmaFile(path);
                break;
            case AudioFileFormat::M4a:
                ReadM4aFile(path);
                break;
            default:
                throw gcnew NotSupportedFileFormatException(ResourceStrings::GetString("FileFormatNotSupported"));
            }

            fullPath = path;
        }

        void ReadAudioProperties(const TagLib::AudioProperties* properties)
        {
            bitrate = properties->bitrate(); // in kb/s
            duration = TimeSpan::FromMilliseconds(static_cast<double>(properties->lengthInMilliseconds()));
            sampleRate = properties->sampleRate(); // in Hertz
            channels = properties->channels(); // number of audio channels

            if (bitrate <= 0 || duration <= TimeSpan::Zero)
                throw gcnew InvalidFileFormatException(ResourceStrings::GetString("InvalidAudioFile"));
        }

        void ReadFlacFile(String^ path)
        {
            const ID3StringHandlerScope id3Scope(options->ID3Latin1EncodingCodepage, options->OverrideID3Latin1EncodingCodepage);

            const TagLib::FileName fileName(msclr::interop::marshal_as<std::wstring>(path).c_str());

            TagLib::FLAC::File file(fileName, true, TagLib::AudioProperties::ReadStyle::Average);
            VerifyFile(file, false);

            codec = codecVersion = "FLAC";
            if (const auto* xiph = file.xiphComment())
            {
                const auto parts = xiph->vendorID().split();
                if (parts.size() > 2)
                    codecVersion = "FLAC " + gcnew String(parts[2].toCWString());
            }

            const TagLib::FLAC::Properties* properties = file.audioProperties();
            bitsPerSample = properties->bitsPerSample(); // in bits
            ReadAudioProperties(properties);
            tags = GetTagsFromProperties(file.properties());
            pictures = GetCoversFromComplexProperties(file.complexProperties(PICTURE_KEY));
        }

        IEnumerable<String^>^ WriteFlacFile()
        {
            const ID3StringHandlerScope id3Scope(options->ID3Latin1EncodingCodepage, options->OverrideID3Latin1EncodingCodepage);

            String^ path = fullPath;
            const TagLib::FileName fileName(msclr::interop::marshal_as<std::wstring>(path).c_str());

            TagLib::FLAC::File file(fileName, false);
            VerifyFile(file, true);

            TagLib::Ogg::XiphComment* xiph = file.xiphComment(true);
            const TagLib::PropertyMap map = xiph->setProperties(GetPropertiesFromTags(tags));
            file.setComplexProperties(PICTURE_KEY, GetComplexPropertiesFromCovers(pictures));

            file.strip(TagLib::FLAC::File::ID3v1 | TagLib::FLAC::File::ID3v2);
            VerifyWriteResult(file.save());
            return PropertyMapToArray(map);
        }

        void ReadMp3File(String^ path)
        {
            const ID3StringHandlerScope id3Scope(options->ID3Latin1EncodingCodepage, options->OverrideID3Latin1EncodingCodepage);

            const TagLib::FileName fileName(msclr::interop::marshal_as<std::wstring>(path).c_str());

            const TagLib::MPEG::File file(fileName, true, TagLib::AudioProperties::ReadStyle::Average);
            VerifyFile(file, false);

            codec = codecVersion = "MP3";

            ReadAudioProperties(file.audioProperties());
            tags = GetTagsFromProperties(file.properties());
            pictures = file.hasID3v2Tag() ? GetCoversFromComplexProperties(file.complexProperties(PICTURE_KEY)) : gcnew List<Picture^>();
        }

        IEnumerable<String^>^ WriteMp3File()
        {
            const ID3StringHandlerScope id3Scope(options->ID3Latin1EncodingCodepage, options->OverrideID3Latin1EncodingCodepage);

            String^ path = fullPath;
            const TagLib::FileName fileName(msclr::interop::marshal_as<std::wstring>(path).c_str());

            TagLib::MPEG::File file(fileName, false);
            VerifyFile(file, true);

            TagLib::ID3v2::Tag* id3 = file.ID3v2Tag(true);
            id3->setProperties(GetPropertiesFromTags(tags)); // ID3 implements the complete PropertyMap interface, so id3->setProperties() always returns an empty PropertyMap.
            id3->setComplexProperties(PICTURE_KEY, GetComplexPropertiesFromCovers(pictures));

            auto tagVersion = static_cast<TagLib::ID3v2::Version>(id3->header()->majorVersion());

            const auto minVersion = static_cast<TagLib::ID3v2::Version>(options->MinId3Version);
            const auto maxVersion = static_cast<TagLib::ID3v2::Version>(options->MaxId3Version);

            if (tagVersion < minVersion)
                tagVersion = minVersion;

            if (tagVersion > maxVersion)
                tagVersion = maxVersion;

            if (tagVersion < TagLib::ID3v2::Version::v4)
            {
                for each (String^ frame in TagNameKey::GetUnsupportedId3v23Frames())
                {
                    if (tags->ContainsKey(frame))
                    {
                        tagVersion = TagLib::ID3v2::Version::v4;
                        break;
                    }
                }
            }

            if (tagVersion < TagLib::ID3v2::Version::v4)
            {
                for each (auto tag in tags)
                {
                    // TCON is the only ID3v2.3 frame used by TagLib that can preserve
                    // multiple values of the same property. IPLS remains valid when
                    // every role has a single value, but TagLib comma-joins multiple
                    // people assigned to one role, so only that case requires ID3v2.4.
                    if (tag.Value->Count > 1 && !String::Equals(tag.Key, TagNameKey::Genre, StringComparison::OrdinalIgnoreCase))
                    {
                        tagVersion = TagLib::ID3v2::Version::v4;
                        break;
                    }
                }
            }

            List<String^>^ genres;
            if (tagVersion < TagLib::ID3v2::Version::v4 && tags->TryGetValue(TagNameKey::Genre, genres))
            {
                for each (String^ genre in genres)
                {
                    if (!s_id3v1GenresSet->Contains(genre))
                    {
                        tagVersion = TagLib::ID3v2::Version::v4;
                        break;
                    }
                }
            }

            VerifyWriteResult(file.save(2, TagLib::File::StripTags::StripOthers, tagVersion, TagLib::File::DuplicateTags::DoNotDuplicate));
            return Enumerable::Empty<String^>();
        }

        void ReadOggFile(String^ path)
        {
            const TagLib::FileName fileName(msclr::interop::marshal_as<std::wstring>(path).c_str());

            const TagLib::Ogg::Vorbis::File file(fileName, true, TagLib::AudioProperties::ReadStyle::Average);
            VerifyFile(file, false);

            const TagLib::Ogg::XiphComment* xiph = file.tag();
            auto vendor = gcnew String(xiph->vendorID().toCWString());
            codecVersion = GetVorbisVersionFromVendor(vendor);
            codec = "Vorbis";

            ReadAudioProperties(file.audioProperties());
            tags = GetTagsFromProperties(file.properties());
            pictures = GetCoversFromComplexProperties(file.complexProperties(PICTURE_KEY));
        }

        IEnumerable<String^>^ WriteOggFile()
        {
            String^ path = fullPath;
            const TagLib::FileName fileName(msclr::interop::marshal_as<std::wstring>(path).c_str());

            TagLib::Ogg::Vorbis::File file(fileName, false);
            VerifyFile(file, true);

            TagLib::Ogg::XiphComment* xiph = file.tag();
            const TagLib::PropertyMap map = xiph->setProperties(GetPropertiesFromTags(tags));
            xiph->setComplexProperties(PICTURE_KEY, GetComplexPropertiesFromCovers(pictures));

            VerifyWriteResult(file.save());
            return PropertyMapToArray(map);
        }

        void ReadOpusFile(String^ path)
        {
            const TagLib::FileName fileName(msclr::interop::marshal_as<std::wstring>(path).c_str());

            const TagLib::Ogg::Opus::File file(fileName, true, TagLib::AudioProperties::ReadStyle::Average);
            VerifyFile(file, false);

            const TagLib::Ogg::XiphComment* xiph = file.tag();
            auto vendor = gcnew String(xiph->vendorID().toCWString());
            const int endIndex = vendor->IndexOf(',');
            codecVersion = endIndex != -1 ? vendor->Substring(0, endIndex)->Replace("libopus", "Opus") : "Opus";
            codec = "Opus";

            ReadAudioProperties(file.audioProperties());
            tags = GetTagsFromProperties(file.properties());
            pictures = GetCoversFromComplexProperties(file.complexProperties(PICTURE_KEY));
        }

        IEnumerable<String^>^ WriteOpusFile()
        {
            String^ path = fullPath;
            const TagLib::FileName fileName(msclr::interop::marshal_as<std::wstring>(path).c_str());

            TagLib::Ogg::Opus::File file(fileName, false);
            VerifyFile(file, true);

            TagLib::Ogg::XiphComment* xiph = file.tag();
            const TagLib::PropertyMap map = xiph->setProperties(GetPropertiesFromTags(tags));
            xiph->setComplexProperties(PICTURE_KEY, GetComplexPropertiesFromCovers(pictures));

            VerifyWriteResult(file.save());
            return PropertyMapToArray(map);
        }

        void ReadWmaFile(String^ path)
        {
            const TagLib::FileName fileName(msclr::interop::marshal_as<std::wstring>(path).c_str());

            const TagLib::ASF::File file(fileName, true, TagLib::AudioProperties::ReadStyle::Average);
            VerifyFile(file, false);

            const TagLib::ASF::Properties* properties = file.audioProperties();
            codecVersion = !properties->codecName().isEmpty() ? gcnew String(properties->codecName().toCString()) : "WMA";
            codec = "WMA";
            bitsPerSample = properties->bitsPerSample(); // in bits

            ReadAudioProperties(properties);
            tags = GetTagsFromProperties(file.properties());
            pictures = GetCoversFromComplexProperties(file.complexProperties(PICTURE_KEY));
        }

        IEnumerable<String^>^ WriteWmaFile()
        {
            String^ path = fullPath;
            const TagLib::FileName fileName(msclr::interop::marshal_as<std::wstring>(path).c_str());

            TagLib::ASF::File file(fileName, false);
            VerifyFile(file, true);

            const TagLib::PropertyMap map = file.setProperties(GetPropertiesFromTags(tags));
            file.setComplexProperties(PICTURE_KEY, GetComplexPropertiesFromCovers(pictures));

            VerifyWriteResult(file.save());
            return PropertyMapToArray(map);
        }

        void ReadM4aFile(String^ path)
        {
            const TagLib::FileName fileName(msclr::interop::marshal_as<std::wstring>(path).c_str());

            const TagLib::MP4::File file(fileName, true, TagLib::AudioProperties::ReadStyle::Average);
            VerifyFile(file, false);

            const TagLib::MP4::Properties* properties = file.audioProperties();
            bitsPerSample = properties->bitsPerSample(); // in bits
            switch (properties->codec())
            {
            case TagLib::MP4::Properties::Codec::AAC:
                codec = codecVersion = "AAC";
                break;
            case TagLib::MP4::Properties::Codec::ALAC:
                codec = codecVersion = "ALAC";
                break;
            case TagLib::MP4::Properties::Codec::Unknown:
                throw gcnew NotSupportedFileFormatException(ResourceStrings::GetString("FileFormatNotSupported"));
            }

            ReadAudioProperties(properties);
            tags = GetTagsFromProperties(file.properties());
            pictures = GetCoversFromComplexProperties(file.complexProperties(PICTURE_KEY));
        }

        IEnumerable<String^>^ WriteM4aFile()
        {
            String^ path = fullPath;
            const TagLib::FileName fileName(msclr::interop::marshal_as<std::wstring>(path).c_str());

            TagLib::MP4::File file(fileName, false);
            VerifyFile(file, true);

            const TagLib::PropertyMap map = file.setProperties(GetPropertiesFromTags(tags));
            file.setComplexProperties(PICTURE_KEY, GetComplexPropertiesFromCovers(pictures));

            VerifyWriteResult(file.save());
            return PropertyMapToArray(map);
        }

    public:
        static TaglibTagger()
        {
            std::set_new_handler(throw_out_of_memory_exception);

            s_id3v1GenresSet = gcnew HashSet<String^>(ID3v1GenresCollection::GetAllGenres(), StringComparer::Ordinal);

            // https://gitlab.xiph.org/xiph/vorbis/-/blob/master/CHANGES
            s_vorbisVersionMap = gcnew Dictionary<String^, String^>(22);
            s_vorbisVersionMap->Add("Xiphophorus libVorbis I 20000508", "Vorbis 1.0 Beta 1/2");
            s_vorbisVersionMap->Add("Xiphophorus libVorbis I 20001031", "Vorbis 1.0 Beta 3");
            s_vorbisVersionMap->Add("Xiphophorus libVorbis I 20010225", "Vorbis 1.0 Beta 4");
            s_vorbisVersionMap->Add("Xiphophorus libVorbis I 20010615", "Vorbis 1.0 RC1");
            s_vorbisVersionMap->Add("Xiphophorus libVorbis I 20010813", "Vorbis 1.0 RC2");
            s_vorbisVersionMap->Add("Xiphophorus libVorbis I 20011217", "Vorbis 1.0 RC3");
            s_vorbisVersionMap->Add("Xiphophorus libVorbis I 20011231", "Vorbis 1.0 RC3");
            s_vorbisVersionMap->Add("Xiph.Org libVorbis I 20020717", "Vorbis 1.0.0");
            s_vorbisVersionMap->Add("Xiph.Org libVorbis I 20030909", "Vorbis 1.0.1");
            s_vorbisVersionMap->Add("Xiph.Org libVorbis I 20040629", "Vorbis 1.1.0");
            s_vorbisVersionMap->Add("Xiph.Org libVorbis I 20050304", "Vorbis 1.1.1/2");
            s_vorbisVersionMap->Add("Xiph.Org libVorbis I 20070622", "Vorbis 1.2.0");
            s_vorbisVersionMap->Add("Xiph.Org libVorbis I 20080501", "Vorbis 1.2.1");
            s_vorbisVersionMap->Add("Xiph.Org libVorbis I 20090624", "Vorbis 1.2.2");
            s_vorbisVersionMap->Add("Xiph.Org libVorbis I 20090709", "Vorbis 1.2.3");
            s_vorbisVersionMap->Add("Xiph.Org libVorbis I 20100325 (Everywhere)", "Vorbis 1.3.1");
            s_vorbisVersionMap->Add("Xiph.Org libVorbis I 20101101 (Schaufenugget)", "Vorbis 1.3.2");
            s_vorbisVersionMap->Add("Xiph.Org libVorbis I 20120203 (Omnipresent)", "Vorbis 1.3.3");
            s_vorbisVersionMap->Add("Xiph.Org libVorbis I 20140122 (Turpakäräjiin)", "Vorbis 1.3.4");
            s_vorbisVersionMap->Add(L"Xiph.Org libVorbis I 20150105 (⛄⛄⛄⛄)", "Vorbis 1.3.5");
            s_vorbisVersionMap->Add(L"Xiph.Org libVorbis I 20180316 (Now 100% fewer shells)", "Vorbis 1.3.6");
            s_vorbisVersionMap->Add(L"Xiph.Org libVorbis I 20200704 (Reducing Environment)", "Vorbis 1.3.7");
        }

        TaglibTagger(String^ path) : TaglibTagger(path, TaglibOptions::Default) {}

        TaglibTagger(String^ path, TaglibOptions^ options)
        {
            ArgumentNullException::ThrowIfNull(options, "options");
            this->options = options;
            ReadTags(path);
        }

        property TaglibOptions^ Options { TaglibOptions^ get() { return options; } }

        property String^ Source { String^ get() { return fullPath; } }
        property String^ Codec { String^ get() { return codec; } }
        property String^ CodecVersion { String^ get() { return codecVersion; } }
        property int Channels { int get() { return channels; } }
        property TimeSpan Duration { TimeSpan get() { return duration; } }
        property int Bitrate { int get() { return bitrate; } }
        property int SampleRate { int get() { return sampleRate; } }
        property int BitsPerSample { int get() { return bitsPerSample; } }

        property Dictionary<String^, List<String^>^>^ Tags { Dictionary<String^, List<String^>^>^ get() { return tags; } }
        property List<Picture^>^ Pictures { List<Picture^>^ get() { return pictures; } } // return nullptr if the format doesn't support cover, return empty collection if there is no cover

        static initonly Version^ TagLibVersion = gcnew Version(TAGLIB_MAJOR_VERSION, TAGLIB_MINOR_VERSION, TAGLIB_PATCH_VERSION);

        void ReloadTags()
        {
            ChangeSource(fullPath, true);
        }

        void ChangeSource(String^ newPath, bool reloadTags)
        {
            newPath = Path::GetFullPath(newPath);
            if (AudioFileFormats::FromExtension(fullPath) != AudioFileFormats::FromExtension(newPath))
                throw gcnew ArgumentException("Changing the extension of the source file is not allowed.", "newPath");

            if (reloadTags)
            {
                // Read into a separate instance so a failed read leaves this one unchanged.
                auto loaded = gcnew TaglibTagger(newPath, options);
                codec = loaded->codec;
                codecVersion = loaded->codecVersion;
                channels = loaded->channels;
                duration = loaded->duration;
                bitrate = loaded->bitrate;
                sampleRate = loaded->sampleRate;
                bitsPerSample = loaded->bitsPerSample;
                tags = loaded->tags;
                pictures = loaded->pictures;
            }

            fullPath = newPath;
        }

        IEnumerable<String^>^ SaveTags()
        {
            if (!File::Exists(fullPath))
                throw gcnew FileNotFoundException(ResourceStrings::GetString("FileNotFound"), fullPath);

            auto attributes = File::GetAttributes(fullPath);
            const bool wasReadOnly = (attributes & FileAttributes::ReadOnly) == FileAttributes::ReadOnly;
            if (wasReadOnly)
                File::SetAttributes(fullPath, attributes & ~FileAttributes::ReadOnly);

            try
            {
                switch (AudioFileFormats::FromExtension(fullPath))
                {
                case AudioFileFormat::Mp3:
                    return WriteMp3File();
                case AudioFileFormat::Flac:
                    return WriteFlacFile();
                case AudioFileFormat::Ogg:
                    return WriteOggFile();
                case AudioFileFormat::Opus:
                    return WriteOpusFile();
                case AudioFileFormat::Wma:
                    return WriteWmaFile();
                case AudioFileFormat::M4a:
                    return WriteM4aFile();
                default:
                    throw gcnew NotSupportedFileFormatException(ResourceStrings::GetString("FileFormatNotSupported"));
                }
            }
            finally
            {
                if (wasReadOnly)
                {
                    auto currentAttributes = File::GetAttributes(fullPath);
                    File::SetAttributes(fullPath, currentAttributes | FileAttributes::ReadOnly);
                }
            }
        }

        bool RemoveTag(String^ tag)
        {
            return tags->Remove(tag);
        }

        IEnumerable<String^>^ GetTagValues(String^ tag)
        {
            List<String^>^ tagValues;
            if (tags->TryGetValue(tag, tagValues))
                return tagValues;

            return Enumerable::Empty<String^>();
        }

        void ReplaceTag(String^ tag, ...array<String^>^ values)
        {
            RemoveTag(tag);
            AddTag(tag, values);
        }

        void ReplaceTag(String^ tag, String^ value)
        {
            RemoveTag(tag);
            AddTag(tag, value);
        }

        void AddTag(String^ tag, ...array<String^>^ values)
        {
            List<String^>^ tagValues;
            if (tags->TryGetValue(tag, tagValues))
            {
                for each (String^ value in values)
                {
                    if (!tagValues->Contains(value))
                        tagValues->Add(value);
                }
            }
            else
            {
                auto newValues = gcnew List<String^>(values->Length);
                for each (String^ value in values)
                {
                    if (!newValues->Contains(value))
                        newValues->Add(value);
                }

                tags->Add(tag, newValues);
            }
        }

        void AddTag(String^ tag, String^ value)
        {
            List<String^>^ tagValues;
            if (tags->TryGetValue(tag, tagValues))
            {
                if (!tagValues->Contains(value))
                    tagValues->Add(value);
            }
            else
            {
                auto values = gcnew List<String^>();
                values->Add(value);
                tags->Add(tag, values);
            }
        }
    };

#pragma endregion
}
