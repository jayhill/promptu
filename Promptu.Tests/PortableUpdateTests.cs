using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using ZachJohnson.Promptu.Updates;

namespace ZachJohnson.Promptu.Tests;

public sealed class PortableUpdateTests : IDisposable
{
    private readonly DirectoryInfo sandbox = Directory.CreateTempSubdirectory("Promptu-Tests-");
    private string Root => Path.Combine(sandbox.FullName, "portable");
    private string Payload => Path.Combine(sandbox.FullName, "payload");
    private string Automatic => Path.Combine(Root, "Backups", "Automatic");
    private static readonly string[] Compact = ["Promptu.exe", "Common/Promptu.WpfUI.dll", "Common/ref/Promptu.dll"];

    public void Dispose() => sandbox.Delete(recursive: true);

    private static void Write(string root, string file, string contents)
    {
        string path = Path.Combine(root, file);
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        File.WriteAllText(path, contents);
    }

    private void SetUpCompact()
    {
        foreach (var file in Compact)
        {
            Write(Root, file, "old");
            Write(Payload, file, "new");
        }
    }

    [Fact]
    public void OrdinaryUpdateOnlyTouchesPackagedFiles()
    {
        SetUpCompact();
        string[] personal = ["Profiles/0/0/ValueLists.xml", "Config/Misc", "AssemblyCache/function.dll",
            "Shared Lists/list.pdc", "Common/Plugins/Custom/plugin.xml", "Common/CommonFunctions.dll", "custom.txt"];
        foreach (var file in personal) Write(Root, file, file);
        new UpdateTransaction(Root).Run(Payload, [], () => true);
        foreach (var file in Compact) Assert.Equal("new", File.ReadAllText(Path.Combine(Root, file)));
        foreach (var file in personal) Assert.Equal(file, File.ReadAllText(Path.Combine(Root, file)));
        Assert.False(File.Exists(Path.Combine(Root, "Config/Promptu.schema")));
        Assert.False(Directory.Exists(Automatic));
        Assert.Empty(Directory.GetDirectories(Root, ".promptu-backup-*"));
    }

    [Fact]
    public void MissingStagedLibraryStopsTheUpdateBeforeReplacement()
    {
        SetUpCompact();
        File.Delete(Path.Combine(Payload, "Common/Promptu.WpfUI.dll"));
        Assert.Throws<InvalidDataException>(() => new UpdateTransaction(Root).Run(Payload, [], () => true));
        foreach (var file in Compact) Assert.Equal("old", File.ReadAllText(Path.Combine(Root, file)));
    }

    [Fact]
    public void PartialFileReplacementRollsBack()
    {
        SetUpCompact();
        File.Delete(Path.Combine(Root, "Promptu.exe"));
        Directory.CreateDirectory(Path.Combine(Root, "Promptu.exe")); // The launcher is replaced last.
        Assert.ThrowsAny<IOException>(() => new UpdateTransaction(Root).Run(Payload, [], () => true));
        Assert.Equal("old", File.ReadAllText(Path.Combine(Root, "Common/Promptu.WpfUI.dll")));
        Assert.Equal("old", File.ReadAllText(Path.Combine(Root, "Common/ref/Promptu.dll")));
    }

    [Fact]
    public void MigrationsRunAfterReplacementBeforeStartupAndOnlyOnce()
    {
        SetUpCompact();
        Write(Root, "Profiles/0/0/ValueLists.xml", "original");
        Write(Root, "Config/Misc", "settings");
        int runs = 0;
        DataMigration[] migrations = [
            new(1, work =>
            {
                Assert.Equal("new", File.ReadAllText(Path.Combine(Root, "Promptu.exe")));
                Assert.NotEqual(Root, work);
                Directory.Move(Path.Combine(work, "Profiles/0/0"), Path.Combine(work, "Profiles/0/primary"));
                runs++;
            }),
            new(2, work =>
            {
                var path = Path.Combine(work, "Profiles/0/primary/ValueLists.xml");
                Assert.Equal("original", File.ReadAllText(path));
                File.WriteAllText(path, "converted");
                runs++;
            })];
        new UpdateTransaction(Root, "0.9.0").Run(Payload, migrations, () =>
        {
            Assert.Empty(Directory.GetFiles(Automatic));
            var recovery = Assert.Single(Directory.GetDirectories(Root, ".promptu-backup-*"));
            Assert.Equal("old", File.ReadAllText(Path.Combine(recovery, "application/Promptu.exe")));
            Assert.Equal(2, DataMigration.CurrentSchema(Root));
            Assert.Equal("converted", File.ReadAllText(Path.Combine(Root, "Profiles/0/primary/ValueLists.xml")));
            return true;
        });
        new UpdateTransaction(Root).Run(null, migrations, () => true);
        Assert.Equal(2, runs);
        Assert.Equal("settings", File.ReadAllText(Path.Combine(Root, "Config/Misc")));
        Assert.Empty(Directory.GetDirectories(Root, ".promptu-backup-*"));
        var backup = Assert.Single(Directory.GetFiles(Automatic, "*.zip"));
        Assert.EndsWith($"_before-{AppVersion.Display}_schema-0-to-2.zip", backup);
        using var zip = ZipFile.OpenRead(backup);
        Assert.All(zip.Entries, entry => Assert.True(entry.FullName == "backup-manifest.yaml" ||
            entry.FullName.StartsWith("Config/") || entry.FullName.StartsWith("Profiles/")));
        using var reader = new StreamReader(zip.GetEntry("backup-manifest.yaml").Open());
        var manifest = reader.ReadToEnd();
        Assert.Contains("previousVersion: \"0.9.0\"", manifest);
        Assert.Contains($"targetVersion: \"{AppVersion.Display}\"", manifest);
        Assert.Contains("previousVersion: 0", manifest);
        Assert.Contains("targetVersion: 2", manifest);
        Assert.Contains("migrations: [1, 2]", manifest);
        var restored = sandbox.CreateSubdirectory("restored").FullName;
        zip.ExtractToDirectory(restored);
        Assert.Equal("original", File.ReadAllText(Path.Combine(restored, "Profiles/0/0/ValueLists.xml")));
        Assert.Equal("settings", File.ReadAllText(Path.Combine(restored, "Config/Misc")));
        Assert.Equal(0, DataMigration.CurrentSchema(restored));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void FailedMigrationOrStartupRestoresDataAndBinaries(bool failMigration)
    {
        SetUpCompact();
        Write(Root, "Profiles/0/Profile.xml", "custom");
        Write(Root, "Config/Misc", "original");
        var migration = new DataMigration(1, work =>
        {
            Write(work, "Profiles/0/Profile.xml", "changed");
            Write(work, "Config/Misc", "changed");
            if (failMigration) throw new IOException("migration failed");
        });
        Assert.Throws<IOException>(() => new UpdateTransaction(Root).Run(Payload, [migration], () => false));
        Assert.Equal(0, DataMigration.CurrentSchema(Root));
        Assert.Equal("custom", File.ReadAllText(Path.Combine(Root, "Profiles/0/Profile.xml")));
        Assert.Equal("original", File.ReadAllText(Path.Combine(Root, "Config/Misc")));
        foreach (string file in Compact) Assert.Equal("old", File.ReadAllText(Path.Combine(Root, file)));
        Assert.Empty(Directory.GetFiles(Automatic));
        var recovery = Assert.Single(Directory.GetDirectories(Root, ".promptu-backup-*"));
        Assert.Single(Directory.GetFiles(recovery, "*.zip"));
    }

    [Fact]
    public void OnlyFiveSuccessfulAutomaticArchivesRotate()
    {
        Write(Root, "Config/Misc", "custom");
        Write(Root, "Backups/manual.zip", "user backup");
        Write(Automatic, "0000_before-test_schema-0-to-1.zip", "unreadable");
        Write(Root, ".promptu-backup-interrupted/Profiles/important", "unresolved");
        var steps = new List<DataMigration>();
        for (int schema = 1; schema <= 7; schema++)
        {
            steps.Add(new DataMigration(schema, _ => { }));
            new UpdateTransaction(Root).Run(null, steps, () => true);
            if (schema == 1)
                File.Copy(Directory.GetFiles(Automatic, "*_before-" + AppVersion.Display + "_*.zip").Single(),
                    Path.Combine(Automatic, "0001_before-manual_schema-0-to-1.zip"));
        }

        var files = Directory.GetFiles(Automatic, "*.zip");
        Assert.Equal(7, files.Length); // Five automatic archives, a renamed copy and an unreadable ZIP.
        Assert.Contains(files, file => file.EndsWith("0001_before-manual_schema-0-to-1.zip"));
        Assert.Equal("unreadable", File.ReadAllText(Path.Combine(Automatic, "0000_before-test_schema-0-to-1.zip")));
        Assert.Equal("user backup", File.ReadAllText(Path.Combine(Root, "Backups/manual.zip")));
        Assert.Equal("unresolved", File.ReadAllText(Path.Combine(Root, ".promptu-backup-interrupted/Profiles/important")));
        for (int schema = 3; schema <= 7; schema++)
            Assert.Contains(files, file => file.EndsWith($"_schema-{schema - 1}-to-{schema}.zip"));

        steps.Add(new DataMigration(8, _ => { }));
        Assert.Throws<IOException>(() => new UpdateTransaction(Root).Run(null, steps, () => false));
        Assert.Equal(files.Order(), Directory.GetFiles(Automatic, "*.zip").Order());
    }

    [Fact]
    public void UnwritableArchiveLocationStopsMigrationAndRestoresApplication()
    {
        SetUpCompact();
        Write(Root, "Backups", "not a directory");
        Write(Root, "Config/Misc", "existing");
        var step = new DataMigration(1, _ => throw new InvalidOperationException("Migration must not run"));
        Assert.ThrowsAny<IOException>(() => new UpdateTransaction(Root).Run(Payload, [step], () => true));
        Assert.Equal("existing", File.ReadAllText(Path.Combine(Root, "Config/Misc")));
        Assert.Equal("old", File.ReadAllText(Path.Combine(Root, "Promptu.exe")));
    }

    [Fact]
    public void ManualMigrationWaitsForStartupConfirmationBeforeRetainingTheArchive()
    {
        Write(Root, "Config/Misc", "before");
        var startup = new UpdateTransaction(Root);
        startup.PrepareManualUpgrade([new(1, work => Write(work, "Config/Misc", "after"))]);
        Assert.Equal("after", File.ReadAllText(Path.Combine(Root, "Config/Misc")));
        Assert.Empty(Directory.GetFiles(Automatic));
        string recovery = Assert.Single(Directory.GetDirectories(Root, ".promptu-backup-*"));
        Assert.Equal("before", File.ReadAllText(Path.Combine(recovery, "Config/Misc")));
        startup.ConfirmStartup();
        Assert.Single(Directory.GetFiles(Automatic));
        Assert.False(Directory.Exists(recovery));
    }

    [Fact]
    public void RestoringAnOlderBackupRunsOnlyOutstandingSteps()
    {
        Write(Root, "Config/Promptu.schema", "1");
        Write(Root, "Profiles/0/0/ValueLists.xml", "legacy");
        Directory.CreateDirectory(Path.Combine(Root, "Profiles/empty"));
        DataMigration[] steps = [new(1, _ => throw new Exception("Already applied")),
            new(2, work => Write(work, "Profiles/0/0/ValueLists.xml", "converted"))];
        new UpdateTransaction(Root).Run(null, steps, () => true);
        string backup = Assert.Single(Directory.GetFiles(Automatic));
        string restored = sandbox.CreateSubdirectory("restored").FullName;
        ZipFile.ExtractToDirectory(backup, restored);
        Assert.True(Directory.Exists(Path.Combine(restored, "Profiles/empty")));
        Assert.Equal(1, DataMigration.CurrentSchema(restored));
        Assert.Equal("legacy", File.ReadAllText(Path.Combine(restored, "Profiles/0/0/ValueLists.xml")));
        new UpdateTransaction(restored).Run(null, steps, () => true);
        Assert.Equal(2, DataMigration.CurrentSchema(restored));
        Assert.Equal("converted", File.ReadAllText(Path.Combine(restored, "Profiles/0/0/ValueLists.xml")));
    }

    [Theory]
    [InlineData("invalid")]
    [InlineData("-1")]
    [InlineData("4")]
    public void UnknownSchemaStopsBeforeLoadingProfiles(string marker)
    {
        Write(Root, "Config/Promptu.schema", marker);
        Assert.Throws<InvalidDataException>(() => new UpdateTransaction(Root).Run(null, [], () => true));
        Assert.Equal(marker, File.ReadAllText(Path.Combine(Root, "Config/Promptu.schema")));
    }

    [Theory]
    [InlineData("Profiles/0/Profile.xml")]
    [InlineData("Config/Misc")]
    [InlineData("Common/Plugins/plugin.dll")]
    [InlineData("Common/CommonFunctions.dll")]
    [InlineData("AssemblyCache/f.dll")]
    [InlineData("Shared Lists/list.pdc")]
    [InlineData("../escape.dll")]
    [InlineData("..\\escape.dll")]
    [InlineData("C:/file.dll")]
    [InlineData("/file.dll")]
    [InlineData("bad:stream.dll")]
    public void PackagesCannotWriteUserDataOrEscapeTheirDirectory(string path)
    {
        Assert.False(UpdateFiles.IsApplicationFile(path, false));
        Assert.False(UpdateFiles.IsApplicationFile(path, true));
    }

    [Fact]
    public void ArchiveIsValidatedBeforeAnyExtraction()
    {
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, true))
        {
            foreach (string name in Compact) archive.CreateEntry(name);
            archive.CreateEntry("Common/Plugins/extra.dll");
        }
        Assert.Throws<InvalidDataException>(() => UpdateFiles.Extract(stream, Payload, true, default));
        Assert.False(Directory.Exists(Payload));
    }

    [Fact]
    public void MixedLayoutsCannotSelfUpdate()
    {
        SetUpCompact();
        Assert.EndsWith("-compact", UpdateAsset.InstalledPackage(Root));
        Write(Root, "coreclr.dll", "runtime");
        Assert.Null(UpdateAsset.InstalledPackage(Root));
    }

    [Fact]
    public void StandaloneMigrationSkipsIdenticalRuntimeFilesAndRetainsOnlyData()
    {
        foreach (string file in new[] { "Promptu.exe", "Promptu.dll", "Common/Promptu.WpfUI.dll", "coreclr.dll",
            "hostfxr.dll", "PresentationFramework.dll", "Promptu.runtimeconfig.json", "Promptu.deps.json" })
        {
            Write(Root, file, "unchanged");
            Write(Payload, file, "unchanged");
        }
        Write(Payload, "Promptu.dll", "different");
        Write(Root, "Config/Misc", "custom");
        new UpdateTransaction(Root).Run(Payload, [new(1, _ => { })], () =>
        {
            var rollback = Assert.Single(Directory.GetDirectories(Root, ".promptu-backup-*"));
            var saved = Assert.Single(Directory.GetFiles(Path.Combine(rollback, "application"), "*", SearchOption.AllDirectories));
            Assert.Equal("Promptu.dll", Path.GetFileName(saved));
            return true;
        });
        Assert.Empty(Directory.GetDirectories(Root, ".promptu-backup-*"));
        using var zip = ZipFile.OpenRead(Assert.Single(Directory.GetFiles(Automatic)));
        Assert.NotNull(zip.GetEntry("Config/Misc"));
        Assert.DoesNotContain(zip.Entries, entry => entry.Name.EndsWith(".dll") || entry.Name.EndsWith(".exe"));
    }

    [Fact]
    public void StandaloneUpdatesKeepOtherRootFilesAndRemoveNewFilesOnRollback()
    {
        string[] shipped = ["Promptu.exe", "Promptu.dll", "Common/Promptu.WpfUI.dll", "coreclr.dll",
            "hostfxr.dll", "PresentationFramework.dll", "Promptu.runtimeconfig.json", "Promptu.deps.json"];
        foreach (string file in shipped)
        {
            Write(Root, file, "old");
            Write(Payload, file, "new");
        }
        Write(Root, "extra.dll", "mine");
        Write(Payload, "de/PresentationFramework.resources.dll", "new satellite");
        Assert.EndsWith("-standalone", UpdateAsset.InstalledPackage(Root));
        Assert.Throws<IOException>(() => new UpdateTransaction(Root).Run(Payload, [], () => false));
        foreach (var file in shipped) Assert.Equal("old", File.ReadAllText(Path.Combine(Root, file)));
        Assert.False(File.Exists(Path.Combine(Root, "de/PresentationFramework.resources.dll")));
        Assert.Equal("mine", File.ReadAllText(Path.Combine(Root, "extra.dll")));
    }

    [Fact]
    public void MigrationResumesFromTheRecordedSchemaAndKeepsEmptyFolders()
    {
        Write(Root, "Config/Promptu.schema", "1");
        Directory.CreateDirectory(Path.Combine(Root, "Profiles/empty"));
        DataMigration[] steps = [new(1, _ => throw new Exception("Already applied")),
            new(2, work => Write(work, "Config/setting", "new"))];
        new UpdateTransaction(Root).Run(null, steps, () => true);
        Assert.Equal(2, DataMigration.CurrentSchema(Root));
        Assert.True(Directory.Exists(Path.Combine(Root, "Profiles/empty")));
        Assert.Equal("new", File.ReadAllText(Path.Combine(Root, "Config/setting")));
    }

    [Fact]
    public async Task MissingDigestRetainsManualReleaseLinkOnly()
    {
        var page = """[{"tag_name":"v1.1.0","draft":false,"prerelease":false,"assets":[{"name":"promptu-1.1.0-win-x64-compact.zip","size":42,"digest":null}]}]""";
        using var client = new HttpClient(new Download(System.Text.Encoding.UTF8.GetBytes(page)));
        var release = await GitHubReleases.FindUpdateAsync(client, "1.0.0", false, package: "win-x64-compact");
        Assert.Null(release.Asset);
        Assert.Equal("https://github.com/jayhill/promptu/releases/tag/v1.1.0", release.PageUrl);
    }

    private sealed class Download(byte[] bytes) : HttpMessageHandler
    {
        public Uri Url { get; private set; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Url = request.RequestUri;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) });
        }
    }

    [Fact]
    public async Task WrongDigestBlocksExtractionAndOnlyTheMatchingGitHubAssetIsRequested()
    {
        const string name = "promptu-1.1.0-win-x64-compact.zip";
        string digest = "sha256:" + Convert.ToHexString(SHA256.HashData(new byte[] { 1, 2, 3 }));
        var metadata = JsonSerializer.SerializeToElement(new { assets = new[] { new { name, size = 3, digest } } });
        Assert.Null(UpdateAsset.Find(metadata, "v1.1.0", "1.1.0", "win-arm64-compact"));
        Assert.Null(UpdateAsset.Find(metadata, "v1.1.0", "1.1.0", "win-x64-standalone"));
        var asset = UpdateAsset.Find(metadata, "v1.1.0", "1.1.0", "win-x64-compact");
        var handler = new Download([1, 2, 4]);
        using var client = new HttpClient(handler);
        var error = await Assert.ThrowsAsync<InvalidDataException>(() => asset.StageAsync(client, Payload, default));
        Assert.Contains("SHA-256", error.Message);
        Assert.Equal($"https://github.com/jayhill/promptu/releases/download/v1.1.0/{name}", handler.Url.AbsoluteUri);
        Assert.False(Directory.Exists(Payload));
    }
}
