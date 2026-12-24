This is the source code for Promptu (https://www.promptulauncher.com/)

## Building Promptu for Windows

`Promptu.sln` uses .NET 10 LTS, C# 14, WPF and Windows Forms. Install the .NET 10 SDK to build. Build the **whole solution** so the dynamically loaded WPF library lands in `Common` next to the launcher:

```powershell
dotnet build Promptu.sln -c Release -p:Platform=x64
dotnet build Promptu.sln -c Release -p:Platform=ARM64
```

The default platform is x64. A regular solution build requires the matching **.NET 10 Desktop Runtime** on Windows. Run `Promptu.exe` from `Promptu/bin/Release/net10.0-windows/win-x64/` or `win-arm64/`.

## Publishing a self-contained Windows build

Publish the launcher project from the repository root. Publishing automatically builds the WPF library and includes it at `Common/Promptu.WpfUI.dll`.

```powershell
dotnet publish Promptu/Promptu.csproj -c Release -r win-x64 --self-contained true -o publish/win-x64
dotnet publish Promptu/Promptu.csproj -c Release -r win-arm64 --self-contained true -o publish/win-arm64
```

Copy the **entire** matching publish folder to a writable location on Windows and run `Promptu.exe`. These folders include the .NET 10 Desktop Runtime, so no separate runtime installation is required.

## Running the core tests

```powershell
dotnet test Promptu.sln -c Release -p:Platform=x64
```

Use `-p:Platform=ARM64` on an ARM64 host. The tests reference the compiled launcher and run without starting the UI. They cover command and function syntax, aliases, prefix suggestions, parameter matching, template substitution, and local profile data. File tests create their own temporary directories. They do not load your active profile, run commands, load plugins, or contact shared lists.

`RegressionTests` covers multi-character prefix matching and inclusive argument ranges. Full desktop profile startup, sharing and synchronization are outside the suite.

## Trying the new build with an existing setup

1. Exit Promptu and back up its installation folder and `%LOCALAPPDATA%\Promptu`. Keep the original installation intact. For an isolated test use a separate Windows account or VM, initially offline: the profile cookie and startup shortcut are per-user, and lists can sync automatically.
2. Start the new build in a fresh folder. Leave autostart off. Create a profile, choose a free hotkey, add a command and restart. Confirm the hotkey, tray menu, command editor, suggestions and saved command work. The original starter files were absent from the source tree, so new profiles start with one empty list.
3. With Promptu closed, try a **copy** of your existing `Profiles` and `Config` folders in a separate copy of the build. Check paths and sync destinations before going online. Test launching an executable with arguments and a working directory, a document, a folder, a shortcut and a URL. Check history, list switching and your customized skin after restarting.
4. Add trusted plugins from `Common\Plugins` and any required external assemblies separately. Keep the new `Common\Promptu.WpfUI.dll`. Legacy .NET Framework plugins may need rebuilding, and native dependencies must match x64 or ARM64. Plugins and shared lists can run code in the launcher process.

The built-in updater still uses the historical release feed. Avoid installing updates from it over this build.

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

