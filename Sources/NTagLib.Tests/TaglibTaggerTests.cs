using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace NTagLib.Tests;

[TestClass]
public class TaglibTaggerTests
{
   private static readonly byte[] CoverData = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=");

   [TestMethod]
   [DataRow("no-tags.flac", 0)]
   [DataRow("xing.mp3", 0)]
   [DataRow("empty.ogg", 0)]
   [DataRow("silence-1.wma", 0)]
   [DataRow("has-tags.m4a", 2)]
   [DataRow("correctness_gain_silent_output.opus", 0)]
   public void WriteTags(string filename, int initialPictureCount)
   {
      AudioFileFormat format = AudioFileFormats.FromExtension(filename);

      using var file = TestAudioFile.Copy(filename);
      string path = file.FullPath;
      var tagger = new TaglibTagger(path);
      Assert.HasCount(initialPictureCount, tagger.Pictures);
      tagger.ReplaceTag(TagNameKey.Artist, "artist 1", "artist 2");
      tagger.AddTag("FAKE", "toto");

      byte[] data = CoverData;
      tagger.Pictures.Clear();
      tagger.Pictures.Add(new Picture(data, MimeTypes.PNG, PictureTypes.BackCover, "test cover"));
      IEnumerable<string> rejectedTags = tagger.SaveTags();

      tagger.ReloadTags();
      Picture picture = tagger.Pictures.Single();

      if (format == AudioFileFormat.Wma)
         Assert.IsTrue(tagger.Tags.TryGetValue(TagNameKey.Artist, out var artists) && artists.Count == 1 && artists.Contains("artist 1") && rejectedTags.Contains(TagNameKey.Artist));
      else
         Assert.IsTrue(tagger.Tags.TryGetValue(TagNameKey.Artist, out var artists) && artists.Count == 2 && artists.Contains("artist 1") && artists.Contains("artist 2"));

      if (!rejectedTags.Contains("FAKE"))
         Assert.IsTrue(tagger.Tags.TryGetValue("FAKE", out var fakes) && fakes.Contains("toto"));

      Assert.AreSequenceEqual(data, picture.Data);
      Assert.AreEqual(MimeTypes.PNG, picture.MimeType);
      Assert.AreEqual(format == AudioFileFormat.M4a ? PictureTypes.FrontCover : PictureTypes.BackCover, picture.PictureType);
      Assert.AreEqual(format == AudioFileFormat.M4a ? "" : "test cover", picture.Description);
   }

   [TestMethod]
   [DataRow(Id3Version.id3v23, Id3Version.id3v23, Id3Version.id3v23, Id3Version.id3v23)]
   [DataRow(Id3Version.id3v23, Id3Version.id3v23, Id3Version.id3v24, Id3Version.id3v23)]
   [DataRow(Id3Version.id3v23, Id3Version.id3v24, Id3Version.id3v24, Id3Version.id3v24)]
   [DataRow(Id3Version.id3v24, Id3Version.id3v23, Id3Version.id3v23, Id3Version.id3v23)]
   [DataRow(Id3Version.id3v24, Id3Version.id3v23, Id3Version.id3v24, Id3Version.id3v24)]
   public void Id3VersionOptionsAreApplied(Id3Version initialVersion, Id3Version minimumVersion, Id3Version maximumVersion, Id3Version expectedVersion)
   {
      using var file = TestAudioFile.Copy("xing.mp3");
      var initial = new TaglibTagger(file.FullPath, new TaglibOptions(initialVersion, initialVersion));
      initial.Tags.Clear();
      initial.ReplaceTag(TagNameKey.Title, "single value");
      initial.SaveTags();
      Assert.AreEqual((int)initialVersion, ReadId3MajorVersion(file.FullPath));

      var tagger = new TaglibTagger(file.FullPath, new TaglibOptions(minimumVersion, maximumVersion));
      tagger.SaveTags();

      Assert.AreEqual((int)expectedVersion, ReadId3MajorVersion(file.FullPath));
   }

   [TestMethod]
   [DataRow("artist", new[] { "value 1", "value 2" }, Id3Version.id3v24)]
   [DataRow("FAKE", new[] { "value 1", "value 2" }, Id3Version.id3v24)]
   [DataRow("GENRE", new[] { "Rock", "Pop" }, Id3Version.id3v23)]
   [DataRow("GENRE", new[] { "Rock", "Custom genre" }, Id3Version.id3v24)]
   [DataRow("DISCSUBTITLE", new[] { "value" }, Id3Version.id3v24)]
   [DataRow("ENCODINGTIME", new[] { "value" }, Id3Version.id3v24)]
   [DataRow("COMPOSERSORT", new[] { "value" }, Id3Version.id3v24)]
   public void Id3VersionIsSelectedForTags(string tag, string[] values, Id3Version expectedVersion)
   {
      using var file = TestAudioFile.Copy("xing.mp3");
      var tagger = new TaglibTagger(file.FullPath, new TaglibOptions(Id3Version.id3v23, Id3Version.id3v23));
      tagger.Tags.Clear();
      tagger.AddTag(tag, values);
      tagger.SaveTags();

      Assert.AreEqual((int)expectedVersion, ReadId3MajorVersion(file.FullPath));
   }

   [TestMethod]
   public void DistinctInvolvedRolesKeepId3v23()
   {
      using var file = TestAudioFile.Copy("xing.mp3");
      var tagger = new TaglibTagger(file.FullPath, new TaglibOptions(Id3Version.id3v23, Id3Version.id3v23));
      tagger.Tags.Clear();
      tagger.AddTag(TagNameKey.Arranger, "arranger");
      tagger.AddTag(TagNameKey.Producer, "producer");
      tagger.AddTag("PERFORMER:GUITAR", "performer");
      tagger.SaveTags();

      Assert.AreEqual(3, ReadId3MajorVersion(file.FullPath));
   }

   [TestMethod]
   [DataRow("no-tags.flac", "FLAC", 2, 44100, 16, 3685)]
   [DataRow("xing.mp3", "MP3", 2, 44100, 0, 2064)]
   [DataRow("empty.ogg", "Vorbis", 2, 44100, 0, 3685)]
   [DataRow("silence-1.wma", "WMA", 2, 48000, 16, 3712)]
   [DataRow("has-tags.m4a", "AAC", 2, 44100, 16, 3708)]
   [DataRow("empty_alac.m4a", "ALAC", 2, 44100, 16, 3705)]
   [DataRow("correctness_gain_silent_output.opus", "Opus", 1, 48000, 0, 7737)]
   public void ReadAudioProperties(string filename, string codec, int channels, int sampleRate, int bitsPerSample, int durationMilliseconds)
   {
      var tagger = new TaglibTagger(TestAudioFile.FixturePath(filename));

      Assert.AreEqual(codec, tagger.Codec);
      Assert.AreEqual(bitsPerSample, tagger.BitsPerSample);
      Assert.AreEqual(channels, tagger.Channels);
      Assert.AreEqual(sampleRate, tagger.SampleRate);
      Assert.AreEqual(TimeSpan.FromMilliseconds(durationMilliseconds), tagger.Duration);
   }

   [TestMethod]
   [DataRow("has-tags.m4a", "AAC")]
   [DataRow("empty_alac.m4a", "ALAC")]
   [DataRow("ac3.m4a", "AC3")]
   [DataRow("eac3.m4a", "EAC3")]
   [DataRow("flac.m4a", "FLAC")]
   [DataRow("opus.m4a", "Opus")]
   public void M4aCodecsAreIdentified(string filename, string codec)
   {
      using var file = TestAudioFile.Copy(filename);
      var tagger = new TaglibTagger(file.FullPath);
      Assert.AreEqual(codec, tagger.Codec);
      Assert.AreEqual(codec, tagger.CodecVersion);
   }

   [TestMethod]
   [DataRow("xing.mp3", false)]
   [DataRow("no-tags.flac", false)]
   [DataRow("xing.mp3", true)]
   [DataRow("no-tags.flac", true)]
   public void InstanceEncodingIsPreservedOnReload(string filename, bool useId3v1)
   {
      using var file = CreateLatin1AudioFile(filename, useId3v1);
      string path = file.FullPath;
      var western = new TaglibTagger(path, new TaglibOptions(1252));
      _ = new TaglibTagger(path, new TaglibOptions(1251));
      _ = new TaglibTagger(path, new TaglibOptions(Id3Version.id3v23, Id3Version.id3v24, false, 1251));

      western.ReloadTags();
      Assert.AreEqual("é", western.GetTagValues(TagNameKey.Artist).Single());
   }

   [TestMethod]
   public void FailedId3ReadDoesNotAffectSubsequentReads()
   {
      using var invalidFile = TestAudioFile.Create("invalid.mp3", [0]);
      using var file = CreateLatin1AudioFile("xing.mp3");
      string invalidPath = invalidFile.FullPath;
      string path = file.FullPath;
      Assert.ThrowsExactly<InvalidFileFormatException>(() => new TaglibTagger(invalidPath, new TaglibOptions(1251)));
      var tagger = new TaglibTagger(path, new TaglibOptions(1252));
      Assert.AreEqual("é", tagger.GetTagValues(TagNameKey.Artist).Single());
   }

   [TestMethod]
   [DataRow("xing.mp3", false)]
   [DataRow("no-tags.flac", false)]
   [DataRow("xing.mp3", true)]
   [DataRow("no-tags.flac", true)]
   public void DisabledOverrideUsesNativeLatin1(string filename, bool useId3v1)
   {
      using var file = CreateLatin1AudioFile(filename, useId3v1, [0x80]);
      var western = new TaglibTagger(file.FullPath, new TaglibOptions(1252));
      var nativeDefault = new TaglibTagger(file.FullPath, new TaglibOptions(Id3Version.id3v23, Id3Version.id3v24, false, 1252));
      Assert.AreEqual("€", western.GetTagValues(TagNameKey.Artist).Single());
      Assert.AreEqual("\u0080", nativeDefault.GetTagValues(TagNameKey.Artist).Single());
   }

   [TestMethod]
   [DataRow(false, "  text  ")]
   [DataRow(true, "text")]
   public void DefaultId3WhitespaceHandlingIsPreserved(bool useId3v1, string expected)
   {
      using var file = CreateLatin1AudioFile("xing.mp3", useId3v1, "  text  "u8.ToArray());
      var tagger = new TaglibTagger(file.FullPath, new TaglibOptions(Id3Version.id3v23, Id3Version.id3v24, false, 1251));
      Assert.AreEqual(expected, tagger.GetTagValues(TagNameKey.Artist).Single());
   }

   [TestMethod]
   [DataRow("xing.mp3", false)]
   [DataRow("no-tags.flac", false)]
   [DataRow("xing.mp3", true)]
   [DataRow("no-tags.flac", true)]
   public void ConcurrentReadsKeepPerOperationEncoding(string filename, bool useId3v1)
   {
      using var file = CreateLatin1AudioFile(filename, useId3v1);
      Parallel.For(0, 96, iteration =>
      {
         bool overrideEncoding = iteration % 3 != 2;
         int codepage = iteration % 3 == 0 ? 1252 : 1251;
         string expected = overrideEncoding && codepage == 1251 ? "й" : "é";
         var options = new TaglibOptions(Id3Version.id3v23, Id3Version.id3v24, overrideEncoding, codepage);
         var tagger = new TaglibTagger(file.FullPath, options);
         Assert.AreEqual(expected, tagger.GetTagValues(TagNameKey.Artist).Single());
         tagger.ReloadTags();
         Assert.AreEqual(expected, tagger.GetTagValues(TagNameKey.Artist).Single());
      });
   }

   [TestMethod]
   [DataRow("empty.ogg")]
   [DataRow("correctness_gain_silent_output.opus")]
   [DataRow("silence-1.wma")]
   [DataRow("has-tags.m4a")]
   public void ConcurrentReadsOfSameFileSucceed(string filename)
   {
      using var file = TestAudioFile.Copy(filename);
      Parallel.For(0, 96, _ =>
      {
         var tagger = new TaglibTagger(file.FullPath);
         tagger.ReloadTags();
      });
   }

   [TestMethod]
   public void ConcurrentWritesKeepPerOperationEncoding()
   {
      Parallel.For(0, 8, worker =>
      {
         using var file = CreateLatin1AudioFile(worker % 2 == 0 ? "xing.mp3" : "no-tags.flac", worker % 4 >= 2);
         bool overrideEncoding = worker % 3 != 2;
         int codepage = worker % 3 == 0 ? 1252 : 1251;
         string expected = overrideEncoding && codepage == 1251 ? "й" : "é";
         var tagger = new TaglibTagger(file.FullPath, new TaglibOptions(Id3Version.id3v23, Id3Version.id3v24, overrideEncoding, codepage));
         for (int iteration = 0; iteration < 8; iteration++)
         {
            tagger.ReplaceTag(TagNameKey.Title, $"worker {worker}, iteration {iteration}");
            tagger.SaveTags();
            tagger.ReloadTags();
            Assert.AreEqual(expected, tagger.GetTagValues(TagNameKey.Artist).Single());
         }
      });
   }

   [TestMethod]
   public void ZeroCodepageIsResolved()
   {
      Assert.IsGreaterThan(0, new TaglibOptions(0).ID3Latin1EncodingCodepage);
   }

   [TestMethod]
   public void InvalidOptionsAreRejected()
   {
      Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new TaglibOptions(0, Id3Version.id3v24));
      Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new TaglibOptions(Id3Version.id3v23, (Id3Version)5));
      Assert.ThrowsExactly<ArgumentException>(() => new TaglibOptions(Id3Version.id3v24, Id3Version.id3v23));
      Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new TaglibOptions(-1));
      Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new TaglibOptions(99999));
      Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new TaglibOptions(1200)); // UTF-16 is not a Windows multibyte code page.
      Assert.ThrowsExactly<ArgumentNullException>(() => new TaglibTagger("unused.mp3", null!));
   }

   [TestMethod]
   public void AddTagPreservesOrderAndRemovesDuplicates()
   {
      var tagger = new TaglibTagger(TestAudioFile.FixturePath("no-tags.flac"));
      tagger.Tags.Clear();
      tagger.AddTag("artist", ["one", "two", "one"]);
      tagger.AddTag(TagNameKey.Artist, "two");
      tagger.AddTag(TagNameKey.Artist, "three");
      tagger.AddTag(TagNameKey.Artist, ["two", "THREE", "three", "", ""]);

      Assert.AreSequenceEqual(["one", "two", "three", "THREE", ""], tagger.GetTagValues(TagNameKey.Artist));
      Assert.HasCount(1, tagger.Tags);
   }

   [TestMethod]
   public void ReplaceTagReplacesAndDeduplicatesValues()
   {
      var tagger = new TaglibTagger(TestAudioFile.FixturePath("no-tags.flac"));
      tagger.Tags.Clear();
      tagger.AddTag(TagNameKey.Title, "old");
      tagger.ReplaceTag("title", ["new", "new", "NEW", "next"]);
      Assert.AreSequenceEqual(["new", "NEW", "next"], tagger.GetTagValues(TagNameKey.Title));

      tagger.ReplaceTag(TagNameKey.Title, "last");
      Assert.AreSequenceEqual(["last"], tagger.GetTagValues(TagNameKey.Title));
      tagger.ReplaceTag(TagNameKey.Title, []);
      Assert.IsTrue(tagger.Tags.ContainsKey(TagNameKey.Title));
      Assert.IsEmpty(tagger.GetTagValues(TagNameKey.Title));
   }

   [TestMethod]
   [DataRow(false)]
   [DataRow(true)]
   public void InvalidValuesPreserveExistingTag(bool replace)
   {
      var tagger = new TaglibTagger(TestAudioFile.FixturePath("no-tags.flac"));
      tagger.Tags.Clear();
      tagger.AddTag(TagNameKey.Title, "original");
      var originalValues = tagger.Tags[TagNameKey.Title];
      void update(string[] values)
      {
         if (replace)
            tagger.ReplaceTag(TagNameKey.Title, values);
         else
            tagger.AddTag(TagNameKey.Title, values);
      }

      Assert.ThrowsExactly<ArgumentNullException>(() => update(null!));
      Assert.ThrowsExactly<ArgumentException>(() => update(["new", null!]));
      if (replace)
         Assert.ThrowsExactly<ArgumentNullException>(() => tagger.ReplaceTag(TagNameKey.Title, (string)null!));
      else
         Assert.ThrowsExactly<ArgumentNullException>(() => tagger.AddTag(TagNameKey.Title, (string)null!));

      Assert.AreSame(originalValues, tagger.Tags[TagNameKey.Title]);
      Assert.AreSequenceEqual(["original"], originalValues);
      Assert.HasCount(1, tagger.Tags);
   }

   [TestMethod]
   [DataRow(false)]
   [DataRow(true)]
   public void InvalidValuesDoNotCreateTag(bool replace)
   {
      var tagger = new TaglibTagger(TestAudioFile.FixturePath("no-tags.flac"));
      tagger.Tags.Clear();
      if (replace)
         Assert.ThrowsExactly<ArgumentException>(() => tagger.ReplaceTag(TagNameKey.Title, ["new", null!]));
      else
         Assert.ThrowsExactly<ArgumentException>(() => tagger.AddTag(TagNameKey.Title, ["new", null!]));
      Assert.IsEmpty(tagger.Tags);
   }

   [TestMethod]
   public void SuccessfulSaveRestoresReadOnlyAndPreservesOtherAttributes()
   {
      using var file = TestAudioFile.Copy("xing.mp3");
      var tagger = new TaglibTagger(file.FullPath);
      tagger.ReplaceTag(TagNameKey.Title, "saved title");
      var attributes = FileAttributes.ReadOnly | FileAttributes.Hidden | FileAttributes.NotContentIndexed;
      File.SetAttributes(file.FullPath, attributes);

      tagger.SaveTags();

      Assert.AreEqual(attributes, File.GetAttributes(file.FullPath) & ~FileAttributes.Archive);
      tagger.ReloadTags();
      Assert.AreEqual("saved title", tagger.GetTagValues(TagNameKey.Title).Single());
   }

   [TestMethod]
   [DataRow("empty name")]
   [DataRow("null list")]
   [DataRow("null value")]
   [DataRow("null picture")]
   public void InvalidPendingChangesThrowsInvalidOperationException(string invalidChange)
   {
      using var file = TestAudioFile.Copy("xing.mp3");

      var tagger = new TaglibTagger(file.FullPath);
      tagger.Tags.Clear();
      tagger.ReplaceTag(TagNameKey.Title, "unsaved title");
      tagger.Pictures.Add(new Picture(CoverData, MimeTypes.PNG, PictureTypes.FrontCover, ""));

      switch (invalidChange)
      {
         case "empty name":
            tagger.Tags[""] = ["value"];
            break;
         case "null list":
            tagger.Tags[TagNameKey.Title] = null!;
            break;
         case "null value":
            tagger.Tags[TagNameKey.Title].Add(null!);
            break;
         case "null picture":
            tagger.Pictures.Add(null!);
            break;
         default:
            throw new ArgumentOutOfRangeException(nameof(invalidChange));
      }

      Assert.ThrowsExactly<InvalidOperationException>(() => tagger.SaveTags());
   }

   [TestMethod]
   [DoNotParallelize] // The current directory is shared by the entire process.
   public void RelativeSourceRemainsStableAfterCurrentDirectoryChanges()
   {
      using var file = TestAudioFile.Copy("xing.mp3");
      string originalDirectory = Environment.CurrentDirectory;
      try
      {
         Environment.CurrentDirectory = file.DirectoryPath;
         var tagger = new TaglibTagger("xing.mp3");
         Environment.CurrentDirectory = originalDirectory;

         Assert.AreEqual(file.FullPath, tagger.Source);
         tagger.ReplaceTag(TagNameKey.Title, "saved to the original path");
         tagger.SaveTags();
         tagger.ReloadTags();
         Assert.AreEqual("saved to the original path", tagger.GetTagValues(TagNameKey.Title).Single());
      }
      finally
      {
         Environment.CurrentDirectory = originalDirectory;
      }
   }

   [TestMethod]
   [DataRow(false)]
   [DataRow(true)]
   public void FailedSourceChangePreservesState(bool missing)
   {
      using var file = TestAudioFile.Copy("xing.mp3");
      using var invalidFile = TestAudioFile.Create("invalid.mp3", [0]);
      if (missing)
         File.Delete(invalidFile.FullPath);
      var tagger = new TaglibTagger(file.FullPath);
      tagger.ReplaceTag(TagNameKey.Title, "pending title");
      var tags = tagger.Tags;
      var pictures = tagger.Pictures;
      TimeSpan duration = tagger.Duration;

      if (missing)
         Assert.ThrowsExactly<FileNotFoundException>(() => tagger.ChangeSource(invalidFile.FullPath, true));
      else
         Assert.ThrowsExactly<InvalidFileFormatException>(() => tagger.ChangeSource(invalidFile.FullPath, true));

      Assert.AreEqual(file.FullPath, tagger.Source);
      Assert.AreSame(tags, tagger.Tags);
      Assert.AreSame(pictures, tagger.Pictures);
      Assert.AreEqual(duration, tagger.Duration);
      tagger.SaveTags();
      tagger.ReloadTags();
      Assert.AreEqual("pending title", tagger.GetTagValues(TagNameKey.Title).Single());
   }

   private static TestAudioFile CreateLatin1AudioFile(string filename, bool useId3v1 = false, byte[]? artistBytes = null)
   {
      var file = TestAudioFile.Copy(filename);
      try
      {
         if (AudioFileFormats.FromExtension(filename) == AudioFileFormat.Flac)
         {
            // Avoid a Vorbis artist taking precedence over the legacy ID3 artist.
            var tagger = new TaglibTagger(file.FullPath);
            tagger.Tags.Clear();
            tagger.SaveTags();
         }

         byte[] data = File.ReadAllBytes(file.FullPath);
         int audioOffset = 0;
         if (data.AsSpan().StartsWith("ID3"u8))
         {
            int tagSize = (data[6] << 21) | (data[7] << 14) | (data[8] << 7) | data[9];
            audioOffset = 10 + tagSize + (data[3] == 4 && (data[5] & 0x10) != 0 ? 10 : 0);
         }

         artistBytes ??= [0xE9]; // é in Windows-1252/ISO-8859-1, й in Windows-1251.
         if (useId3v1)
         {
            // Keep only the audio and append a fixed-width ID3v1 artist field.
            if (data.Length >= 128 && data.AsSpan(data.Length - 128, 3).SequenceEqual("TAG"u8))
               data = data[..^128];
            byte[] tag = new byte[128];
            "TAG"u8.CopyTo(tag);
            artistBytes.CopyTo(tag, 33);
            tag[127] = 255; // No genre.
            File.WriteAllBytes(file.FullPath, [.. data.AsSpan(audioOffset), .. tag]);
         }
         else
         {
            // ID3v2.3 TPE1, Latin1 marker; all test lengths fit in a single syncsafe byte.
            byte[] tag = [0x49, 0x44, 0x33, 3, 0, 0, 0, 0, 0, (byte)(11 + artistBytes.Length), 0x54, 0x50, 0x45, 0x31, 0, 0, 0, (byte)(1 + artistBytes.Length), 0, 0, 0, .. artistBytes];
            File.WriteAllBytes(file.FullPath, [.. tag, .. data.AsSpan(audioOffset)]);
         }
         return file;
      }
      catch
      {
         file.Dispose();
         throw;
      }
   }

   private static int ReadId3MajorVersion(string path)
   {
      using var stream = File.OpenRead(path);
      Span<byte> header = stackalloc byte[4];
      stream.ReadExactly(header);
      Assert.IsTrue(header[..3].SequenceEqual("ID3"u8));
      return header[3];
   }
}
