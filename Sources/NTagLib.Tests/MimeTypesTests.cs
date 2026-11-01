using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace NTagLib.Tests;

[TestClass]
public class MimeTypesTests
{
   [TestMethod]
   [DataRow("FFD8FF", MimeTypes.JPEG)]
   [DataRow("89504E470D0A1A0A", MimeTypes.PNG)]
   [DataRow("524946460000000057454250", MimeTypes.WebP)]
   [DataRow("000000006674797061766966", MimeTypes.AVIF)]
   [DataRow("47494638", MimeTypes.GIF)]
   [DataRow("424D", MimeTypes.BMP)]
   public void ImageSignaturesAreRecognizedOnlyWhenComplete(string signature, string expectedMimeType)
   {
      byte[] data = Convert.FromHexString(signature);
      Assert.AreEqual(expectedMimeType, MimeTypes.GetMimeTypeFromData(data));
      for (int length = 0; length < data.Length; length++)
         Assert.AreEqual(MimeTypes.Unknown, MimeTypes.GetMimeTypeFromData(data[..length]), $"Truncated signature length: {length}");
   }

   [TestMethod]
   [DataRow("000000000000000000000000")]
   [DataRow("89504E470D0A1A00")]
   [DataRow("524946460000000057415645")]
   [DataRow("4E4F50450000000057454250")]
   [DataRow("000000006E6F706561766966")]
   [DataRow("000000006674797068656963")]
   public void UnrecognizedImageDataReturnsUnknown(string hex)
   {
      Assert.AreEqual(MimeTypes.Unknown, MimeTypes.GetMimeTypeFromData(Convert.FromHexString(hex)));
   }

   [TestMethod]
   public void NullImageDataIsRejected()
   {
      var exception = Assert.ThrowsExactly<ArgumentNullException>(() => MimeTypes.GetMimeTypeFromData(null!));
      Assert.AreEqual("data", exception.ParamName);
   }

   [TestMethod]
   [DataRow("image/jpeg", MimeTypes.JPEG)]
   [DataRow("IMAGE/PNG", MimeTypes.PNG)]
   [DataRow("image/gif", MimeTypes.GIF)]
   [DataRow("image/bmp", MimeTypes.BMP)]
   [DataRow("image/webp", MimeTypes.WebP)]
   [DataRow("image/avif", MimeTypes.AVIF)]
   [DataRow("JPG", MimeTypes.JPEG)]
   [DataRow("image/jpg", MimeTypes.JPEG)]
   [DataRow("image/pjpeg", MimeTypes.JPEG)]
   [DataRow("image/x-png", MimeTypes.PNG)]
   [DataRow("image/x-bmp", MimeTypes.BMP)]
   [DataRow("image/x-ms-bmp", MimeTypes.BMP)]
   [DataRow(" image/jpeg ; name=cover.jpg ", MimeTypes.JPEG)]
   public void KnownMimeTypesAndAliasesAreNormalized(string mimeType, string expectedMimeType)
   {
      Assert.AreEqual(expectedMimeType, MimeTypes.Normalize(mimeType, null));
   }

   [TestMethod]
   [DataRow(null)]
   [DataRow("")]
   [DataRow("application/octet-stream")]
   [DataRow("image/notpng")]
   [DataRow("application/jpeg-data")]
   public void UnknownMimeTypesFallBackToImageData(string? mimeType)
   {
      byte[] png = Convert.FromHexString("89504E470D0A1A0A");
      Assert.AreEqual(MimeTypes.PNG, MimeTypes.Normalize(mimeType, png));
      Assert.AreEqual(MimeTypes.Unknown, MimeTypes.Normalize(mimeType, null));
   }

   [TestMethod]
   public void KnownDeclaredMimeTypeTakesPrecedenceOverImageData()
   {
      byte[] png = Convert.FromHexString("89504E470D0A1A0A");
      Assert.AreEqual(MimeTypes.JPEG, MimeTypes.Normalize("image/jpg", png));
   }
}
