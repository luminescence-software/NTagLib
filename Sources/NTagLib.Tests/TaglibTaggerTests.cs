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
      Assert.HasCount(1, tagger.Pictures);
      Picture picture = tagger.Pictures[0];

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
   [DataRow("artist")]
   [DataRow("FAKE")]
   public void MultipleTextValuesForceId3v24(string tag)
   {
      using var file = TestAudioFile.Copy("xing.mp3");
      string path = file.FullPath;

      var tagger = new TaglibTagger(path, new TaglibOptions(Id3Version.id3v23, Id3Version.id3v23));
      tagger.Tags.Clear();
      tagger.AddTag(tag, "value 1", "value 2");
      tagger.SaveTags();

      Assert.AreEqual(4, ReadId3MajorVersion(path));

      tagger.ReloadTags();
      Assert.IsTrue(tagger.Tags.TryGetValue(tag, out List<string>? values), $"Available tags: {String.Join(", ", tagger.Tags.Keys)}");
      Assert.AreSequenceEqual(["value 1", "value 2"], values);
   }

   [TestMethod]
   public void MultipleGenresKeepId3v23()
   {
      using var file = TestAudioFile.Copy("xing.mp3");
      string path = file.FullPath;

      var tagger = new TaglibTagger(path, new TaglibOptions(Id3Version.id3v23, Id3Version.id3v23));
      tagger.Tags.Clear();
      tagger.AddTag(TagNameKey.Genre, "Rock", "Pop");
      tagger.SaveTags();

      Assert.AreEqual(3, ReadId3MajorVersion(path));

      tagger.ReloadTags();
      Assert.IsTrue(tagger.Tags.TryGetValue(TagNameKey.Genre, out List<string>? values));
      Assert.AreSequenceEqual(["Rock", "Pop"], values);
   }

   [TestMethod]
   public void DistinctInvolvedRolesKeepId3v23()
   {
      using var file = TestAudioFile.Copy("xing.mp3");
      string path = file.FullPath;

      var tagger = new TaglibTagger(path, new TaglibOptions(Id3Version.id3v23, Id3Version.id3v23));
      tagger.Tags.Clear();
      tagger.AddTag(TagNameKey.Arranger, "arranger");
      tagger.AddTag(TagNameKey.Producer, "producer");
      tagger.AddTag("PERFORMER:GUITAR", "performer");
      tagger.SaveTags();

      Assert.AreEqual(3, ReadId3MajorVersion(path));

      tagger.ReloadTags();
      Assert.AreEqual("arranger", tagger.GetTagValues(TagNameKey.Arranger).Single());
      Assert.AreEqual("producer", tagger.GetTagValues(TagNameKey.Producer).Single());
      Assert.AreEqual("performer", tagger.GetTagValues("PERFORMER:GUITAR").Single());
   }

   [TestMethod]
   [DataRow("DISCSUBTITLE")]
   [DataRow("ENCODINGTIME")]
   [DataRow("COMPOSERSORT")]
   public void Id3v24OnlyTextFrameForcesId3v24WithOneValue(string tag)
   {
      using var file = TestAudioFile.Copy("xing.mp3");
      string path = file.FullPath;

      var tagger = new TaglibTagger(path, new TaglibOptions(Id3Version.id3v23, Id3Version.id3v23));
      tagger.Tags.Clear();
      tagger.AddTag(tag, "value");
      tagger.SaveTags();

      Assert.AreEqual(4, ReadId3MajorVersion(path));

      tagger.ReloadTags();
      Assert.IsTrue(tagger.Tags.TryGetValue(tag, out List<string>? values));
      Assert.AreEqual("value", values.Single());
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
      Assert.IsGreaterThan(0, tagger.Bitrate);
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
      var tagger = new TaglibTagger(TestAudioFile.FixturePath(filename));
      Assert.AreEqual(codec, tagger.Codec);
      Assert.AreEqual(codec, tagger.CodecVersion);
   }

   [TestMethod]
   [DataRow("xing.mp3")]
   [DataRow("no-tags.flac")]
   public void InstanceEncodingIsPreservedOnReload(string filename)
   {
      using var file = CreateLatin1AudioFile(filename);
      string path = file.FullPath;
      var western = new TaglibTagger(path, new TaglibOptions(1252));
      var cyrillic = new TaglibTagger(path, new TaglibOptions(1251));

      Assert.AreEqual("é", western.GetTagValues(TagNameKey.Artist).Single());
      Assert.AreEqual("й", cyrillic.GetTagValues(TagNameKey.Artist).Single());

      western.ReloadTags();
      Assert.AreEqual("é", western.GetTagValues(TagNameKey.Artist).Single());
   }

   [TestMethod]
   public void FailedId3ReadReleasesHandlerScope()
   {
      using var invalidFile = TestAudioFile.Create("invalid.mp3", [0]);
      using var file = CreateLatin1AudioFile("xing.mp3");
      string invalidPath = invalidFile.FullPath;
      string path = file.FullPath;
      Assert.ThrowsExactly<InvalidFileFormatException>(() => new TaglibTagger(invalidPath, new TaglibOptions(1251)));
      // Use another thread so a leaked exclusive lock cannot be hidden by reentrancy.
      Task<TaglibTagger> read = Task.Run(() => new TaglibTagger(path, new TaglibOptions(1252)));
      Assert.IsTrue(read.Wait(TimeSpan.FromSeconds(10), TestContext.CancellationToken), "The ID3 lock was not released after the failed read.");
      Assert.AreEqual("é", read.Result.GetTagValues(TagNameKey.Artist).Single());
   }

   [TestMethod]
   public void ZeroCodepageUsesResolvedSystemDefault()
   {
      int defaultCodepage = TaglibOptions.Default.ID3Latin1EncodingCodepage;
      Assert.IsGreaterThan(0, defaultCodepage);
      Assert.AreEqual(defaultCodepage, new TaglibOptions(0).ID3Latin1EncodingCodepage);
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
      var values = tagger.Tags[TagNameKey.Artist];
      tagger.AddTag(TagNameKey.Artist, "two");
      tagger.AddTag(TagNameKey.Artist, "three");
      tagger.AddTag(TagNameKey.Artist, ["two", "THREE", "three", "", ""]);

      Assert.AreSame(values, tagger.Tags[TagNameKey.Artist]);
      Assert.AreSequenceEqual(["one", "two", "three", "THREE", ""], values);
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
   [DataRow("xing.mp3", false)]
   [DataRow("xing.mp3", true)]
   public void FailedSavePreservesFileAndAttributes(string filename, bool readOnly)
   {
      using var file = TestAudioFile.Copy(filename);
      var tagger = new TaglibTagger(file.FullPath);
      tagger.ReplaceTag(TagNameKey.Title, "unsaved title");
      byte[] originalContents = File.ReadAllBytes(file.FullPath);
      File.SetAttributes(file.FullPath, FileAttributes.Hidden | FileAttributes.NotContentIndexed | (readOnly ? FileAttributes.ReadOnly : 0));
      FileAttributes originalAttributes = File.GetAttributes(file.FullPath);
      // Permit reads but prevent TagLib from acquiring a writable handle.
      using var locked = File.Open(file.FullPath, FileMode.Open, FileAccess.Read, FileShare.Read);

      Assert.ThrowsExactly<IOException>(() => tagger.SaveTags());
      Assert.AreEqual(originalAttributes, File.GetAttributes(file.FullPath));
      Assert.AreSequenceEqual(originalContents, File.ReadAllBytes(file.FullPath));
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

      string expectedMessage;
      switch (invalidChange)
      {
         case "empty name":
            tagger.Tags[""] = ["value"];
            expectedMessage = "name";
            break;
         case "null list":
            tagger.Tags[TagNameKey.Title] = null!;
            expectedMessage = TagNameKey.Title;
            break;
         case "null value":
            tagger.Tags[TagNameKey.Title].Add(null!);
            expectedMessage = TagNameKey.Title;
            break;
         case "null picture":
            tagger.Pictures.Add(null!);
            expectedMessage = "index 1";
            break;
         default:
            throw new ArgumentOutOfRangeException(nameof(invalidChange));
      }

      var exception = Assert.ThrowsExactly<InvalidOperationException>(() => tagger.SaveTags());
      Assert.IsTrue(exception.Message.Contains(expectedMessage, StringComparison.OrdinalIgnoreCase), exception.Message);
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
      Assert.AreEqual("pending title", tagger.GetTagValues(TagNameKey.Title).Single());
      tagger.SaveTags();
      tagger.ReloadTags();
      Assert.AreEqual("pending title", tagger.GetTagValues(TagNameKey.Title).Single());
   }

   [TestMethod]
   [DataRow(Id3Version.id3v23, Id3Version.id3v23, Id3Version.id3v23, 3)]
   [DataRow(Id3Version.id3v23, Id3Version.id3v23, Id3Version.id3v24, 3)]
   [DataRow(Id3Version.id3v23, Id3Version.id3v24, Id3Version.id3v24, 4)]
   [DataRow(Id3Version.id3v24, Id3Version.id3v23, Id3Version.id3v23, 3)]
   [DataRow(Id3Version.id3v24, Id3Version.id3v23, Id3Version.id3v24, 4)]
   public void Id3VersionOptionsApplyToCompatibleTags(Id3Version initialVersion, Id3Version minimum, Id3Version preference, int expectedVersion)
   {
      using var file = TestAudioFile.Copy("xing.mp3");
      var initial = new TaglibTagger(file.FullPath, new TaglibOptions(initialVersion, initialVersion));
      initial.Tags.Clear();
      initial.ReplaceTag(TagNameKey.Title, "initial title");
      initial.SaveTags();
      Assert.AreEqual((int)initialVersion, ReadId3MajorVersion(file.FullPath));

      var tagger = new TaglibTagger(file.FullPath, new TaglibOptions(minimum, preference));
      tagger.ReplaceTag(TagNameKey.Title, "single value");
      tagger.SaveTags();

      Assert.AreEqual(expectedVersion, ReadId3MajorVersion(file.FullPath));
      tagger.ReloadTags();
      Assert.AreEqual("single value", tagger.GetTagValues(TagNameKey.Title).Single());
   }

   private static TestAudioFile CreateLatin1AudioFile(string filename)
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

         // ID3v2.3 TPE1 with encoding byte 0 and text byte E9: é in Windows-1252/ISO-8859-1, й in Windows-1251.
         byte[] tag = [0x49, 0x44, 0x33, 3, 0, 0, 0, 0, 0, 12, 0x54, 0x50, 0x45, 0x31, 0, 0, 0, 2, 0, 0, 0, 0xE9];
         File.WriteAllBytes(file.FullPath, [.. tag, .. data.AsSpan(audioOffset)]);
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

   public TestContext TestContext { get; set; }
}
