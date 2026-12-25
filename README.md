This is the source code for Promptu (https://www.promptulauncher.com/)

## Running a downloaded release

Windows may warn you about this app because it's new/unsigned. Right-click the downloaded ZIP, choose Properties, check Unblock, click OK, and then extract it. If you've already extracted the archive, follow the same procedure for the EXE instead.

## Built-in calculator

Type `=` followed by an expression and press Enter. For example, `=2+3*4` becomes `=14`. Append `/2` and press Enter again for `=7`. The prompt stays open. Invalid expressions remain editable and never run as launcher commands.

Use `+`, `-`, `*`, `/`, `%` (remainder), `^` (power), parentheses, `pi` or `π`, and `e`. Functions include `sqrt`, `abs`, `log` (base 10), `ln`, `lg` (base 2), and trigonometric functions in radians. Decimal input accepts a period or the local decimal comma. Calculations use double precision.

Calculator is built into the launcher. Notes has been retired. Promptu ignores both legacy plugin IDs, so leave their folders out when copying plugins. The Plugins tab remains available for other plugins.

## Building Promptu for Windows

`Promptu.sln` uses .NET 10 LTS, C# 14, WPF and Windows Forms. Install the .NET 10 SDK to build. Build the **whole solution** so the dynamically loaded WPF library lands in `Common` next to the launcher:

```powershell
dotnet build Promptu.sln -c Release -p:Platform=x64
dotnet build Promptu.sln -c Release -p:Platform=ARM64
```

The default platform is x64. A regular solution build requires the matching **.NET 10 Desktop Runtime** on Windows. Run `Promptu.exe` from `Promptu/bin/Release/net10.0-windows/win-x64/` or `win-arm64/`.

## Publishing for Windows

Choose a publish profile and run the corresponding command from the repository root. Replace `win-x64` with `win-arm64` for ARM64 Windows.

```powershell
dotnet publish Promptu/Promptu.csproj -c Release -r win-x64 -p:PublishProfile=Compact
dotnet publish Promptu/Promptu.csproj -c Release -r win-x64 -p:PublishProfile=Standalone
dotnet publish Promptu/Promptu.csproj -c Debug -r win-x64 -p:PublishProfile=Debug
```

| Profile | Output under `publish/` | Contents | Requires .NET 10 Desktop Runtime |
| --- | --- | --- | --- |
| Compact | `compact-x64` or `compact-arm64` | `Promptu.exe` and `Common/` | Yes |
| Standalone | `standalone-x64` or `standalone-arm64` | Application and bundled Windows Desktop runtime | No |
| Debug | `debug-x64` or `debug-arm64` | Unbundled application with launcher and UI symbols | Yes |

Copy the **entire** matching folder to a fresh, writable location on Windows and run `Promptu.exe`. Keep `Common/Promptu.WpfUI.dll` beside the launcher in its `Common` subfolder. Compact builds also include `Common/ref/Promptu.dll`, a metadata-only reference assembly used to check plugin compatibility. Leave it in `ref`; the executable contains the running code. Publishing over a different package layout can leave stale files behind. Keep your live profiles outside the build output directories.

## Running the core tests

```powershell
dotnet test Promptu.sln -c Release -p:Platform=x64
```

Use `-p:Platform=ARM64` on an ARM64 host. The tests reference the compiled launcher and run without starting the UI. They cover command and function syntax, aliases, prefix suggestions, parameter matching, template substitution, and local profile data. File tests create their own temporary directories. They do not load your active profile, run commands, load plugins, or contact shared lists.

`RegressionTests` covers multi-character prefix matching and inclusive argument ranges. Full desktop profile startup, sharing and synchronization are outside the suite.

## CI and releases

**Windows CI** builds the solution, runs the tests and validates Compact and Standalone packages on Windows x64 and ARM64. It runs when a PR is opened, updated or reopened, and on demand. The Actions run summary shows test counts, individual tests and failure details for each architecture. Only failed test runs upload a TRX artifact, retained for seven days. Require the two **Build and test** checks and **Validate release version** in branch protection for `main`. PRs may keep the same version or increase it. Invalid versions and downgrades fail validation.

To prepare a release:

1. Increase `<Version>` in `Promptu/Promptu.csproj` in any PR targeting `main`. Use `major.minor.patch` with an optional prerelease suffix such as `1.1.0-rc.1`. The SDK generates numeric assembly and file versions (`1.1.0.0`) and keeps the full string for About, ZIPs and the GitHub tag (`v1.1.0-rc.1`). A suffix marks the draft as a prerelease.
2. When the project file changes on `main`, **Draft Windows release** compares the version before and after the push. Only an increase triggers packaging for both architectures and attaches the four ZIPs and `SHA256SUMS.txt` to a draft. The workflow does not rerun tests. Drafts can remain unpublished indefinitely.
3. Open the draft under **Releases** on GitHub and edit the generated notes directly. Test the extracted packages in fresh folders, including startup, tray interactions, hotkeys and the calculator. Release ZIPs are unsigned. Publish the draft manually when ready.

**First release or rebuilding an unpublished draft:** Merge any fixes into `main` via an ordinary PR. Save any edits made only on GitHub, discard the old unpublished draft if present, then select **Actions → Draft Windows release → Run workflow → main**. The manual run uses the current version without requiring another bump. Existing tags and drafts block creation. Once a version has been published, bump it for the next release.

## Trying the new build with an existing setup

1. Exit Promptu and back up its installation folder and `%LOCALAPPDATA%\Promptu`. Keep the original installation intact. For an isolated test use a separate Windows account or VM, initially offline: the profile cookie and startup shortcut are per-user, and lists can sync automatically.
2. Start the new build in a fresh folder. Leave autostart off. Create a profile, choose a free hotkey, add a command and restart. Confirm the hotkey, tray menu, command editor, suggestions and saved command work. The original starter files were absent from the source tree, so new profiles start with one empty list.
3. With Promptu closed, try a **copy** of your existing `Profiles` and `Config` folders in a separate copy of the build. Check paths and sync destinations before going online. Test launching an executable with arguments and a working directory, a document, a folder, a shortcut and a URL. Check history, list switching and your customized skin after restarting.
4. Add trusted plugins from `Common\Plugins` and any required external assemblies separately. Keep the new `Common\Promptu.WpfUI.dll`. Legacy .NET Framework plugins may need rebuilding, and native dependencies must match x64 or ARM64. Plugins and shared lists can run code in the launcher process.

## Updating a portable installation

Promptu checks [GitHub Releases](https://github.com/jayhill/promptu/releases) on startup and daily while running. You can also choose **Check for updates** in Setup. Stable builds skip prereleases unless you opt in under **Options → Updates**. Prerelease builds include both channels. Drafts are ignored. **Remind me later** pauses automatic prompts for seven days; manual checks still work.

**Download update** appears when GitHub provides a matching Compact or Standalone ZIP with a SHA-256 digest for the running architecture. Promptu downloads into a temporary folder and checks the size, digest, archive paths, architecture and version. The digest comes from GitHub and is not an independent publisher signature. **View release on GitHub** remains available for manual downloads.

Save open edits and close other copies sharing the same folder, especially on OneDrive. Choose **Install and restart** to approve the switch. The staged executable runs as a helper, waits for the original process to exit cleanly, replaces the files shipped in the ZIP, applies pending data migrations and restarts the installed launcher. No administrator privileges or persistent background service are required. The installation folder must be writable.

- Package replacement leaves `Profiles`, `Config`, `AssemblyCache`, `Shared Lists`, `Common/Plugins`, `Common/CommonFunctions.dll` and other files absent from the ZIP alone. It does not remove obsolete files.
- A failed replacement, migration or early exit before startup confirmation triggers rollback. Keep an independent backup: power loss, a terminated helper, file locks or simultaneous edits from another computer can prevent recovery. Check `.promptu-backup-*` in the installation directory before retrying a failed update.
- For a manual upgrade, extract the ZIP to a fresh folder. Exit Promptu, back up the old folder and `%LOCALAPPDATA%\Promptu`, then copy the data folders and trusted custom dependencies into the new folder. Preserve the new files in `Common`. Plugin updates use their own feeds.

### Data migration hook

Register ordered `DataMigration` steps in `Promptu/Updates/DataMigration.cs` starting at schema 1. The original layout is schema 0. Each step receives a working directory containing copies of `Profiles` and `Config`. Use paths relative to that directory, validate the result, and throw on failure. Steps can reorganize folders or convert individual files, such as value lists. They must not use the live profile or write outside the working directory.

Only pending steps run, in sequence, before Promptu reads settings. The new schema is recorded in `Config/Promptu.schema` in the working copy. Manual ZIP upgrades use the same migration hook at startup. No format changes are registered yet.

### Backups and recovery

Ordinary updates skip identical files and keep the previous copies of changed binaries until the new launcher confirms startup. An update that changes the data schema also creates and verifies a compressed snapshot of the original `Profiles/` and `Config/` before migration. After startup succeeds, Promptu removes the temporary binaries and retains the five newest automatic snapshots in `Backups/Automatic/`. The ZIP name includes a UTC timestamp, target version and schema transition. `backup-manifest.yaml` records the versions and migration steps. A manual ZIP upgrade may have an unknown previous application version.

These archives contain personal settings and history in unencrypted form. They exclude the application, assembly cache, plugin binaries, shared-list destinations and `%LOCALAPPDATA%` state. Keep independent backups of those as needed. Save manual archives outside `Backups/Automatic/`. Failed or interrupted updates may leave `.promptu-backup-*` recovery directories; automatic retention never deletes them.

To restore, exit Promptu on every machine using the installation, pause folder synchronization and back up the current data. Extract the archive to a separate location. In a test copy of the installation, **replace both `Profiles/` and `Config/` together**, including the archived schema marker if present. Merging folders could leave a newer marker behind and prevent required migrations. Start Promptu with shared-list destinations disconnected and verify your data before switching over. The source ZIP stays unchanged.

## Background

Promptu is the largest passion project from my early days as a software engineer, building something I used everyday when I was primarily a Windows user. Development was driven by things I wanted personally and feature requests from family/friends/users.

I learned a ton while building it, and the fact I was using it everyday (and seeing it directly make my life easier) kept my motivation high through the many obstacles along the way.

However, my ability to contribute slowed down when I went to university in 2010, and eventually stopped completely by the time I joined Google full time in 2014.

Around that same time, I primarily became a Linux user.

I did start exploring what it would take to port to Linux (using Mono, hooking into X11 for hotkeys & how to make p/invoke work with , UI abstraction so it could feel native on each platform, etc) but those efforts stalled out because my day job took up all my engineering energy.

The efforts to abstract the UI are present in this codebase already, since I had made the switch from WinForms to WPF with eventually supporting other platforms in mind.

## Here be dragons

If I was starting over, there's a lot I would change. True for all projects, but especially ones from early in your career.

Here's some notable ones which contributors should consider fixing:

> I didn't really write unit tests - mostly hand tested everything
* This worked *okay* when Promptu was my main project, but once I got to university and splitting time on other projects, it quickly became impossible to make changes and know it was going to be safe. yeahhh...really kicking myself on that one.
> The [plugin model](https://www.promptulauncher.com/docs/writing-external-functions.php) allows you to write arbitrary code and run it as part of your commands to transform or source strings. Great for flexibility! Amazing!
* but oh wait, it's running as part of the promptu process without any kind of sandboxing
    * ...yeahhh that's not good
* but wait there's more...there's also a [command list syncing mechanism](https://www.promptulauncher.com/docs/lists.php#list-sharing) which zips up the commands list and DLLs that include that arbitrary code you wrote, and propogates that to anyone who is sharing that same list on your local network share
    * attack vector anyone? ...holy shit wtf was I thinking

## Positive highlights

* TrieList/TrieDictionary - fast character based searching and partial matching. The idea to use a tree of nodes of character dictionaries to keep the number of search steps small came to me the morning after studying the tree example in the K&R ANSI C book. I later found out it was a pre-existing data structure called a trie.


## Tools used

* Visual Studio
* Microsoft Expression Blend (for the WPF UI)
* Microsoft Expression Design (for generating vector icons for the WPF UI & rendering raster counterparts where needed) - looks to be defunct now

