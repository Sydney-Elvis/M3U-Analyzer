namespace M3UAnalyzer.Application.Tests;

[TestClass]
public sealed class AppPathsTests
{
    [TestMethod]
    public void ForCurrentUser_StaysOutOfDocuments()
    {
        var paths = AppPaths.ForCurrentUser();

        Assert.AreEqual("M3UAnalyzer", Path.GetFileName(paths.DataDirectory));
        Assert.IsFalse(paths.DataDirectory.Split(Path.DirectorySeparatorChar).Contains("Documents"), "iCloud Drive and OneDrive upload Documents.");
    }

    [TestMethod]
    public void PreferProjectEnvFile_UsesTheRootFile_OnlyWhenThereIsOne()
    {
        var root = Path.Combine(Path.GetTempPath(), $"m3ua-project-{Guid.NewGuid():N}");
        var output = Directory.CreateDirectory(Path.Combine(root, "src", "App", "bin")).FullName;
        try
        {
            var paths = new AppPaths(Path.Combine(root, "data"));
            File.WriteAllText(Path.Combine(root, "M3UAnalyzer.slnx"), string.Empty);
            Assert.AreEqual(paths.EnvFile, paths.PreferProjectEnvFile(output).EnvFile);

            File.WriteAllText(Path.Combine(root, ".env"), "SOURCE1_NAME=A");

            var found = paths.PreferProjectEnvFile(output);
            Assert.AreEqual(Path.Combine(root, ".env"), found.EnvFile);
            Assert.AreEqual(paths.DataDirectory, found.DataDirectory);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [TestMethod]
    public void Prepare_CreatesFolders_AndRemovesOldDownloads()
    {
        var root = Path.Combine(Path.GetTempPath(), $"m3ua-paths-{Guid.NewGuid():N}");
        try
        {
            var paths = new AppPaths(root);
            paths.Prepare();
            File.WriteAllText(Path.Combine(paths.TempDirectory, "left-over"), "x");
            File.WriteAllText(paths.EnvFile, "SOURCE1_NAME=A");

            paths.Prepare();

            Assert.AreEqual(0, Directory.GetFiles(paths.TempDirectory).Length);
            Assert.IsTrue(File.Exists(paths.EnvFile), "the user's .env file is never touched");
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
