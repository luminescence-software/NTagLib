using System;
using System.IO;

namespace NTagLib.Tests;

internal sealed class TestAudioFile : IDisposable
{
   private readonly DirectoryInfo directory;

   private TestAudioFile(string filename, byte[]? contents)
   {
      directory = Directory.CreateTempSubdirectory("NTagLib.Tests-");
      FullPath = Path.Combine(directory.FullName, filename);
      try
      {
         if (contents is null)
            File.Copy(FixturePath(filename), FullPath);
         else
            File.WriteAllBytes(FullPath, contents);
      }
      catch
      {
         Dispose();
         throw;
      }
   }

   public string FullPath { get; }
   public string DirectoryPath => directory.FullName;

   public static string FixturePath(string filename) => Path.Combine(AppContext.BaseDirectory, "TestData", filename);
   public static TestAudioFile Copy(string filename) => new(filename, null);
   public static TestAudioFile Create(string filename, byte[] contents) => new(filename, contents);

   public void Dispose()
   {
      if (File.Exists(FullPath))
      {
         File.SetAttributes(FullPath, File.GetAttributes(FullPath) & ~FileAttributes.ReadOnly);
         File.Delete(FullPath);
      }

      if (directory.Exists)
         directory.Delete();
   }
}
