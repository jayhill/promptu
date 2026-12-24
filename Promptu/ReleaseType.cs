using System;
using System.Reflection;

namespace ZachJohnson.Promptu
{
    public enum ReleaseType
    {
        Release = 0,
        Alpha = 1,
        Beta = 2,
        Preview = 3
    }

    internal static class AppVersion
    {
        internal static string Display { get; } = typeof(AppVersion).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>().InformationalVersion;

        internal static ReleaseType Channel(string version)
        {
            string core = version.Split('+')[0];
            int separator = core.IndexOf('-');
            if (separator < 0) return ReleaseType.Release;

            return core[(separator + 1)..].Split('.')[0].ToLowerInvariant() switch
            {
                "alpha" => ReleaseType.Alpha,
                "beta" => ReleaseType.Beta,
                _ => ReleaseType.Preview
            };
        }
    }
}
