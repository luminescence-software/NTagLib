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
   private const string TestAudioFilesDirectory = @"D:\Home\Important\Development\Toolkit\Tests\Audio\Tags";

   [TestMethod]
   [DataRow("flac.flac")]
   [DataRow("mp3.mp3")]
   [DataRow("vorbis.ogg")]
   [DataRow("wma.wma")]
   [DataRow("aac.m4a")]
   [DataRow("opus.opus")]
   public void WriteTags(string filename)
   {
      AudioFileFormat format = AudioFileFormats.FromExtension(filename);

      string path = WorkOnCopy(Path.Combine(TestAudioFilesDirectory, filename));
      var tagger = new TaglibTagger(path);
      tagger.ReplaceTag(TagNameKey.Artist, "artist 1", "artist 2");
      tagger.AddTag("FAKE", "toto");

      byte[] data = File.ReadAllBytes(Path.Combine(TestAudioFilesDirectory, "cover.jpg"));
      tagger.Pictures.Clear();
      tagger.Pictures.Add(new Picture(data, MimeTypes.JPEG, PictureTypes.FrontCover, String.Empty));
      IEnumerable<string> rejectedTags = tagger.SaveTags();

      tagger.ReloadTags();
      Picture? picture = tagger.Pictures.FirstOrDefault();

      if (format == AudioFileFormat.Wma)
         Assert.IsTrue(tagger.Tags.TryGetValue(TagNameKey.Artist, out var artists) && artists.Count == 1 && artists.Contains("artist 1") && rejectedTags.Contains(TagNameKey.Artist));
      else
         Assert.IsTrue(tagger.Tags.TryGetValue(TagNameKey.Artist, out var artists) && artists.Count == 2 && artists.Contains("artist 1") && artists.Contains("artist 2"));

      if (!rejectedTags.Contains("FAKE"))
         Assert.IsTrue(tagger.Tags.TryGetValue("FAKE", out var fakes) && fakes.Contains("toto"));

      Assert.IsTrue(picture != null && picture.Data.SequenceEqual(data) && picture is { PictureType: PictureTypes.FrontCover, MimeType: MimeTypes.JPEG, Description: "" });

      File.Delete(path);
   }

   [TestMethod]
   [DataRow("artist")]
   [DataRow("FAKE")]
   [DataRow("MUSICBRAINZ_ALBUMID")]
   [DataRow("ARRANGER")]
   [DataRow("DJMIXER")]
   [DataRow("ENGINEER")]
   [DataRow("MIXER")]
   [DataRow("PRODUCER")]
   [DataRow("PERFORMER:GUITAR")]
   public void MultipleTextValuesForceId3v24(string tag)
   {
      string path = WorkOnCopy(Path.Combine(TestAudioFilesDirectory, "mp3.mp3"));

      try
      {
         var tagger = new TaglibTagger(path, new TaglibOptions(Id3Version.id3v23, Id3Version.id3v24));
         tagger.Tags.Clear();
         tagger.AddTag(tag, "value 1", "value 2");
         tagger.SaveTags();

         Assert.AreEqual(4, ReadId3MajorVersion(path));

         tagger.ReloadTags();
         Assert.IsTrue(tagger.Tags.TryGetValue(tag, out List<string>? values), $"Available tags: {String.Join(", ", tagger.Tags.Keys)}");
         Assert.AreSequenceEqual(["value 1", "value 2"], values);
      }
      finally
      {
         File.Delete(path);
      }
   }

   [TestMethod]
   public void MultipleGenresKeepId3v23()
   {
      string path = WorkOnCopy(Path.Combine(TestAudioFilesDirectory, "mp3.mp3"));

      try
      {
         var tagger = new TaglibTagger(path);
         tagger.Tags.Clear();
         tagger.AddTag(TagNameKey.Genre, "Rock", "Pop");
         tagger.SaveTags();

         Assert.AreEqual(3, ReadId3MajorVersion(path));

         tagger.ReloadTags();
         Assert.IsTrue(tagger.Tags.TryGetValue(TagNameKey.Genre, out List<string>? values));
         Assert.AreSequenceEqual(["Rock", "Pop"], values);
      }
      finally
      {
         File.Delete(path);
      }
   }

   [TestMethod]
   public void DistinctInvolvedRolesKeepId3v23()
   {
      string path = WorkOnCopy(Path.Combine(TestAudioFilesDirectory, "mp3.mp3"));

      try
      {
         var tagger = new TaglibTagger(path);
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
      finally
      {
         File.Delete(path);
      }
   }

   [TestMethod]
   [DataRow("DISCSUBTITLE")]
   [DataRow("ENCODINGTIME")]
   [DataRow("COMPOSERSORT")]
   public void Id3v24OnlyTextFrameForcesId3v24WithOneValue(string tag)
   {
      string path = WorkOnCopy(Path.Combine(TestAudioFilesDirectory, "mp3.mp3"));

      try
      {
         var tagger = new TaglibTagger(path, new TaglibOptions(Id3Version.id3v23, Id3Version.id3v24));
         tagger.Tags.Clear();
         tagger.AddTag(tag, "value");
         tagger.SaveTags();

         Assert.AreEqual(4, ReadId3MajorVersion(path));

         tagger.ReloadTags();
         Assert.IsTrue(tagger.Tags.TryGetValue(tag, out List<string>? values));
         Assert.AreEqual("value", values.Single());
      }
      finally
      {
         File.Delete(path);
      }
   }

   [TestMethod]
   [DataRow("flac.flac")]
   [DataRow("mp3.mp3")]
   [DataRow("vorbis.ogg")]
   [DataRow("wma.wma")]
   [DataRow("aac.m4a")]
   [DataRow("opus.opus")]
   public void ReadAudioProperties(string filename)
   {
      var tagger = new TaglibTagger(Path.Combine(TestAudioFilesDirectory, filename));

      Assert.IsGreaterThan(0, tagger.Bitrate);
      Assert.IsTrue(tagger.BitsPerSample is 0 or 16);
      Assert.AreEqual(2, tagger.Channels);
      Assert.IsTrue(tagger.SampleRate is 22_050 or 44_100 or 48_000);
      Assert.IsGreaterThan(TimeSpan.Zero, tagger.Duration);
   }

   [TestMethod]
   [DataRow("mp3.mp3")]
   [DataRow("flac.flac")]
   public void InstanceEncodingIsPreservedOnReload(string filename)
   {
      string path = CreateLatin1AudioFile(filename);
      try
      {
         var western = new TaglibTagger(path, new TaglibOptions(1252));
         var cyrillic = new TaglibTagger(path, new TaglibOptions(1251));

         Assert.AreEqual("é", western.GetTagValues(TagNameKey.Artist).Single());
         Assert.AreEqual("й", cyrillic.GetTagValues(TagNameKey.Artist).Single());

         western.ReloadTags();
         Assert.AreEqual("é", western.GetTagValues(TagNameKey.Artist).Single());
      }
      finally
      {
         File.Delete(path);
      }
   }

   [TestMethod]
   public void FailedId3ReadReleasesHandlerScope()
   {
      string invalidPath = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.mp3");
      string path = CreateLatin1AudioFile("mp3.mp3");
      try
      {
         File.WriteAllBytes(invalidPath, [0]);
         Assert.ThrowsExactly<InvalidFileFormatException>(() => new TaglibTagger(invalidPath, new TaglibOptions(1251)));
         // Use another thread so a leaked exclusive lock cannot be hidden by reentrancy.
         Task<TaglibTagger> read = Task.Run(() => new TaglibTagger(path, new TaglibOptions(1252)));
         Assert.IsTrue(read.Wait(TimeSpan.FromSeconds(10), TestContext.CancellationToken), "The ID3 lock was not released after the failed read.");
         Assert.AreEqual("é", read.Result.GetTagValues(TagNameKey.Artist).Single());
      }
      finally
      {
         File.Delete(invalidPath);
         File.Delete(path);
      }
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
      var tagger = new TaglibTagger(Path.Combine(TestAudioFilesDirectory, "flac.flac"));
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
      var tagger = new TaglibTagger(Path.Combine(TestAudioFilesDirectory, "flac.flac"));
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
      var tagger = new TaglibTagger(Path.Combine(TestAudioFilesDirectory, "flac.flac"));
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
      var tagger = new TaglibTagger(Path.Combine(TestAudioFilesDirectory, "flac.flac"));
      tagger.Tags.Clear();
      if (replace)
         Assert.ThrowsExactly<ArgumentException>(() => tagger.ReplaceTag(TagNameKey.Title, ["new", null!]));
      else
         Assert.ThrowsExactly<ArgumentException>(() => tagger.AddTag(TagNameKey.Title, ["new", null!]));
      Assert.IsEmpty(tagger.Tags);
   }

   private static string CreateLatin1AudioFile(string filename)
   {
      string path = WorkOnCopy(Path.Combine(TestAudioFilesDirectory, filename));
      try
      {
         if (AudioFileFormats.FromExtension(filename) == AudioFileFormat.Flac)
         {
            // Avoid a Vorbis artist taking precedence over the legacy ID3 artist.
            var tagger = new TaglibTagger(path);
            tagger.Tags.Clear();
            tagger.SaveTags();
         }

         byte[] data = File.ReadAllBytes(path);
         int audioOffset = 0;
         if (data.AsSpan().StartsWith("ID3"u8))
         {
            int tagSize = (data[6] << 21) | (data[7] << 14) | (data[8] << 7) | data[9];
            audioOffset = 10 + tagSize + (data[3] == 4 && (data[5] & 0x10) != 0 ? 10 : 0);
         }

         // ID3v2.3 TPE1 with encoding byte 0 and text byte E9: é in Windows-1252/ISO-8859-1, й in Windows-1251.
         byte[] tag = [0x49, 0x44, 0x33, 3, 0, 0, 0, 0, 0, 12, 0x54, 0x50, 0x45, 0x31, 0, 0, 0, 2, 0, 0, 0, 0xE9];
         File.WriteAllBytes(path, [.. tag, .. data.AsSpan(audioOffset)]);
         return path;
      }
      catch
      {
         File.Delete(path);
         throw;
      }
   }

   private static string WorkOnCopy(string path)
   {
      while (true)
      {
         string newPath = Path.Combine(Path.GetTempPath(), Path.ChangeExtension(Path.GetRandomFileName(), Path.GetExtension(path)));
         if (File.Exists(newPath)) continue;

         File.Copy(path, newPath, false);
         return newPath;
      }
   }

   private static int ReadId3MajorVersion(string path)
   {
      using var stream = File.OpenRead(path);
      Span<byte> header = stackalloc byte[4];
      Assert.AreEqual(header.Length, stream.Read(header));
      Assert.AreSequenceEqual("ID3"u8.ToArray(), header[..3].ToArray());
      return header[3];
   }

   public TestContext TestContext { get; set; }
}
