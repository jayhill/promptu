using System.Diagnostics;
using System.Xml;
using ZachJohnson.Promptu.Collections;
using ZachJohnson.Promptu.UserModel;
using ZachJohnson.Promptu.UserModel.Collections;

namespace ZachJohnson.Promptu.Tests;

public class ProfilePersistenceTests : IDisposable
{
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("Promptu.Tests-");

    public void Dispose() => root.Delete(recursive: true);

    private string Write(string name, string contents)
    {
        var file = Path.Combine(root.FullName, name);
        Directory.CreateDirectory(Path.GetDirectoryName(file));
        File.WriteAllText(file, contents);
        return file;
    }

    private static XmlElement Parse(string xml)
    {
        var document = new XmlDocument();
        document.LoadXml(xml);
        return document.DocumentElement;
    }

    [Fact]
    public void LegacyPluginSettingsExcludeRetiredPluginsAndKeepCustomPlugins()
    {
        var file = Write("Plugins.xml", """
            <Plugins>
              <Plugin id="http://promptulauncher.com/plugins/calculator" />
              <Plugin id="http://promptulauncher.com/plugins/Notes" />
              <Plugin id="custom" />
            </Plugins>
            """);
        var metadata = new PluginMetaCollection(file);
        metadata.LoadIds();
        Assert.Equal("custom", Assert.Single(metadata));
        Assert.Contains("calculator", File.ReadAllText(file));
    }

    [Theory]
    [InlineData("http://promptulauncher.com/plugins/calculator", false)]
    [InlineData("http://promptulauncher.com/plugins/notes", false)]
    [InlineData("http://example.test/plugins/calculator", true)]
    public void PluginDiscoveryExcludesOnlyTheBundledLegacyIds(string id, bool discoverable)
    {
        Write("plugin.xml", $"""
            <Plugin id="{id}" version="1.0.0.0">
              <Info><Name>Test</Name></Info>
              <TargetApp id="http://promptulauncher.com/promptu" versionCompiledFor="0.9.0.0" />
              <EntryPoint assembly="test.dll" class="Test.Plugin" />
            </Plugin>
            """);
        Write("test.dll", ""); // Discovery must not execute the plugin.
        var plugin = PluginModel.PromptuPlugin.FromFolder(root.FullName);
        Assert.Equal(discoverable, plugin != null);
        if (plugin != null) Assert.False(plugin.HasLoaded);
    }

    [Fact]
    public void EmbeddedStarterProfileResolvesToAnEmptyOwnedList()
    {
        Write("Profile.xml", Defaults.Profile);
        Write("0/List.xml", Defaults.List);
        Write("0/Commands.xml", Defaults.Commands);
        var profile = ProfilePlacemark.FromFolder(root.FullName);
        var list = Assert.Single(profile.GetListDirectories());
        Assert.Equal("0", list.Name);
        Assert.True(profile.ShowSplashScreen);
        Assert.False(profile.IsExternallyLocked);
        Assert.Equal("30min", Parse(Defaults.Profile).SelectSingleNode("Sync/@every")?.Value);
        Assert.Equal("True", Parse(Defaults.Profile).SelectSingleNode("Lists/List/@owner").Value);
        Assert.NotEmpty(Parse(Defaults.Profile).SelectSingleNode("Hotkey/@key").Value);
        Assert.Empty(CommandCollection.FromXml(Parse(File.ReadAllText(list + "Commands.xml"))));
        Assert.Empty(ValueListCollection.FromXml(Parse(Defaults.ValueLists)));
        Assert.Equal("Functions", Parse(Defaults.Functions).Name);
        Assert.Equal("AssemblyReferences", Parse(Defaults.AssemblyReferences).Name);
        Assert.Equal("OwnedReferences", Parse(Defaults.AssemblyReferencesManifest).Name);
    }

    [Fact]
    public void IncompleteStarterFromFirstRunRecoversWithoutRewritingTheFile()
    {
        const string original = """<Profile name="{CurrentUser}'s Profile"><Hotkey modifierKeys="Win" key="Q" /><Lists selectedIndex="0"><List owner="True" folder="0" /></Lists></Profile>""";
        string file = Write("Profile.xml", original);
        var profile = Profile.ReadProfileConfiguration(file);
        Assert.Equal("30min", profile.SelectSingleNode("/Profile/Sync/@every")?.Value);
        Assert.Equal(original, File.ReadAllText(file));
    }

    [Fact]
    public void LoadingCustomizedProfilePreservesItsSettings()
    {
        const string xml = """<Profile name="Personal"><Sync every="2hrs" /><Hotkey modifierKeys="Control" key="R" /></Profile>""";
        var profile = Profile.ReadProfileConfiguration(Write("Profile.xml", xml));
        Assert.Equal(xml, profile.OuterXml);
    }

    [Fact]
    public void ProfileReadsDisplaySettingsAndExistingListsInSavedOrder()
    {
        Write("Profile.xml", """
            <Profile name="Résumé &amp; 工作" showSplashScreen="false">
              <Lists><List folder="2"/><List folder="missing"/><List folder="1"/></Lists>
            </Profile>
            """);
        foreach (var name in new[] { "1", "2", "unlisted" }) root.CreateSubdirectory(name);
        var profile = ProfilePlacemark.FromFolder(root.FullName);
        Assert.Equal("Résumé & 工作", profile.Name);
        Assert.False(profile.ShowSplashScreen);
        Assert.Equal(new[] { "2", "1" }, profile.GetListDirectories().Select(d => d.Name));
    }

    [Fact]
    public void DiscoveryIgnoresBasicAndFoldersWithoutProfiles()
    {
        Write("Basic/Profile.xml", Defaults.Profile);
        Write("other/Profile.xml", "<Profile name='Personal'/>");
        root.CreateSubdirectory("missing");
        var profiles = ProfilePlacemarkCollection.FromFolder(root.FullName, silent: true);
        Assert.Same(profiles["other"], Assert.Single(profiles));
        Assert.Equal("Personal", profiles["other"].Name);
    }

    [Fact]
    public void MissingProfileDoesNotSilentlyCreateOne()
    {
        Assert.Throws<ArgumentException>(() => ProfilePlacemark.FromFolder(root.FullName));
        Assert.Empty(root.GetFileSystemInfos());
    }

    [Fact]
    public void LocalHistoryReadsSimpleAndComplexEntriesSeparately()
    {
        var file = Write("History.xml", """
            <History>
              <Entry itemId="7">find cats &amp; dogs</Entry>
              <ComplexEntry>do(one,two)</ComplexEntry>
            </History>
            """);
        var history = HistoryCollection.FromFile(file);
        var entry = history["find cats & dogs", CaseSensitivity.Sensitive];
        Assert.Equal("7", entry.ItemId);
        Assert.Equal("find cats & dogs", entry.EntryValue);
        var complexKey = Assert.Single(history.ComplexHistory);
        Assert.Equal("do(one,two)", history.ComplexHistory[complexKey, CaseSensitivity.Sensitive].EntryValue);
        Assert.False(history.Contains("do(one,two)", CaseSensitivity.Sensitive));
    }

    [Theory]
    [InlineData("<History>")]
    [InlineData("<History/>")]
    [InlineData("<Unknown/>")]
    public void EmptyOrDamagedHistoryIsRecoverable(string xml)
    {
        var history = HistoryCollection.FromFile(Write("History.xml", xml));
        Assert.Empty(history);
        Assert.Empty(history.ComplexHistory);
    }

    [Fact]
    public void ReloadRebuildsQuotedParameterSuggestionsByCommandIdAndPosition()
    {
        var history = HistoryCollection.FromFile(Write("History.xml", """
            <History>
              <Entry itemId="a">find "two words" "pdf"</Entry>
              <Entry itemId="b">open "other"</Entry>
              <Entry>temporary "untracked"</Entry>
            </History>
            """));
        var parameters = history.CommandParameterHistory["a", CaseSensitivity.Insensitive].ParameterHistory;
        Assert.Equal("two words", parameters[0]["\"two words\"", CaseSensitivity.Sensitive].EntryValue);
        Assert.Equal("pdf", parameters[1]["\"pdf\"", CaseSensitivity.Sensitive].EntryValue);
        Assert.False(parameters[0].Contains("\"other\"", CaseSensitivity.Sensitive));
        Assert.False(parameters[0].Contains("\"untracked\"", CaseSensitivity.Sensitive));
    }

    [Fact]
    public void ValueListNotifiesBindingsOfChangesToSettingsAndItems()
    {
        var list = new ValueList();
        var changes = new List<string>();
        list.PropertyChanged += (_, args) => changes.Add(args.PropertyName);
        list.UseItemTranslations = true;
        list.UseItemTranslations = true;
        list.Add(new ValueListItem("one"));
        Assert.False(list.Remove("absent"));
        list.RemoveAt(0);
        list.Clear();
        Assert.Equal(new[] { "UseItemTranslations", "Count", "Item[]", "Count", "Item[]" }, changes);
    }

    [Fact]
    public void ValueListsPreserveDisplayNamesAndTranslations()
    {
        var values = new ValueList(new Id(3), "Projects", true, true)
        {
            new ValueListItem("build.release", "--release & deploy", true),
            new ValueListItem("local")
        };
        var document = new XmlDocument();
        var xml = new ValueListCollection { values }.ToXml("ValueLists", document);
        var restored = Assert.Single(ValueListCollection.FromXml(Parse(xml.OuterXml)));
        Assert.Equal("Projects", restored.Name);
        Assert.True(restored.UseNamespaceInterpretation);
        Assert.True(restored.UseItemTranslations);
        Assert.Equal("--release & deploy", restored["build.release"].Translation);
        Assert.True(restored["build.release"].AllowTranslation);
        Assert.True(restored.ContainsValue("local"));
    }

    [Fact]
    public void SavingCommandsPreservesAliasesOptionsMetadataAndBehavior()
    {
        var search = new Command("search,s", @"C:\Tools & Apps\tool.exe", "--term=\"<!1!>\"", true,
            ProcessWindowStyle.Minimized, "Notes <&> 日本語", @"D:\work", true, false, new Id(42),
            [new CommandParameterMetaInfo("1-2", 1, true, 2, "Query & filter", null, true)]);
        var commands = new CommandCollection { search, TestCommand.Create("open") };
        var document = new XmlDocument();
        document.AppendChild(commands.ToXml(document));
        var file = Path.Combine(root.FullName, "Commands.xml");
        document.Save(file);

        var loaded = CommandCollection.FromXml(Parse(File.ReadAllText(file)));
        Assert.Equal(new[] { "search,s", "open" }, loaded.Select(c => c.Name));
        var restored = loaded.TryGet("s");
        Assert.Same(restored, loaded.TryGet("search"));
        Assert.Equal(42, restored.Id.Value);
        Assert.Equal(search.ExecutionPath, restored.ExecutionPath);
        Assert.Equal(search.Notes, restored.Notes);
        Assert.Equal(search.StartupDirectory, restored.StartupDirectory);
        Assert.Equal(ProcessWindowStyle.Minimized, restored.StartingWindowState);
        Assert.True(restored.RunAsAdministrator);
        Assert.True(restored.ShowParameterHistory);
        Assert.False(restored.UseExecutionDirectoryAsStartupDirectory);
        Assert.Equal("Query & filter", restored.ParametersMetaInfo.GetDescriptionFor(2));
        Assert.Null(restored.ParametersMetaInfo.GetDescriptionFor(3));
        Assert.True(Assert.Single(restored.ParametersMetaInfo).ShowHistory);
        Assert.Equal("--term=\"red fox\"", restored.GetSubstitutedArguments(TestCommand.WithArguments("red fox")));
    }

    [Fact]
    public void MinimalLegacyCommandUsesConservativeDefaults()
    {
        var command = Command.FromXml(Parse("<command NAME='run'><invokes>app.exe</invokes></command>"));
        Assert.Equal("app.exe", command.ExecutionPath);
        Assert.Empty(command.Arguments);
        Assert.Empty(command.StartupDirectory);
        Assert.False(command.RunAsAdministrator);
        Assert.False(command.ShowParameterHistory);
        Assert.True(command.UseExecutionDirectoryAsStartupDirectory);
        Assert.Equal(ProcessWindowStyle.Normal, command.StartingWindowState);
    }

    [Fact]
    public void ImportKeepsFirstAliasAndDropsDuplicateIdsWithoutDroppingDistinctCommands()
    {
        var commands = CommandCollection.FromXml(Parse("""
            <Commands>
              <Command name="edit,e" id="5"><Invokes>first.exe</Invokes></Command>
              <Command name="other,E"><Invokes>duplicate.exe</Invokes></Command>
              <Command name="broken"/>
              <Command name="bad name"><Invokes>invalid.exe</Invokes></Command>
              <Command name="view" id="5"><Invokes>viewer.exe</Invokes></Command>
            </Commands>
            """));
        Assert.Equal(new[] { "edit,e", "view" }, commands.Select(c => c.Name));
        Assert.Equal(5, commands.TryGet("e").Id.Value);
        Assert.Null(commands.TryGet("view").Id);
    }

    [Theory]
    [InlineData("<Command><Invokes>app</Invokes></Command>")]
    [InlineData("<Command name='run'/>")]
    [InlineData("<Command name='QUIT'><Invokes>app</Invokes></Command>")]
    public void RejectsIncompleteOrReservedCommands(string xml) =>
        Assert.Throws<LoadException>(() => Command.FromXml(Parse(xml)));

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ParameterHistoryPreferenceSurvivesReloadRegardlessOfFallback(bool enabled)
    {
        var node = Parse("<Command/>");
        new CommandDefaults(enabled).ToXml(node, node.OwnerDocument);
        Assert.Equal(enabled, CommandDefaults.FromXml(Parse(node.OuterXml), !enabled).SaveParameterHistory);
        Assert.Equal(enabled, CommandDefaults.FromXml(Parse("<Command/>"), enabled).SaveParameterHistory);
        Assert.Equal(enabled, CommandDefaults.FromXml(Parse("<Command saveParameterHistory='invalid'/>"), enabled).SaveParameterHistory);
    }
}
