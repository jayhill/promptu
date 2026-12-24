using System.Diagnostics;
using ZachJohnson.Promptu.UserModel;

namespace ZachJohnson.Promptu.Tests;

internal static class TestCommand
{
    // The short constructor reads defaults from the active desktop profile.
    public static Command Create(string name = "open", string arguments = "", string target = "tool.exe", string directory = "") =>
        new(name, target, arguments, false, ProcessWindowStyle.Normal, "", directory, false, true, null, null);

    public static ExecutionData WithArguments(params string[] arguments) => new(arguments, null, new());
}
