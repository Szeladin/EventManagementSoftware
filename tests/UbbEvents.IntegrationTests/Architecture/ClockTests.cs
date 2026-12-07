using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace UbbEvents.IntegrationTests.Architecture;

public sealed partial class ClockTests
{
    private static readonly string[] Folders = ["src", "tests"];
    private static readonly string[] Allowed = ["ClockTests.cs", "AccountTwoFactorTests.cs"];

    [GeneratedRegex(@"\bDateTime(Offset)?\.(UtcNow|Now|Today)\b")]
    private static partial Regex SystemClock();

    private static string Root([CallerFilePath] string file = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(file)!, "..", "..", ".."));

    [Fact]
    public void TimeComesOnlyFromTimeProvider()
    {
        var files = Folders
            .SelectMany(folder => Directory.EnumerateFiles(Path.Combine(Root(), folder), "*.*", SearchOption.AllDirectories))
            .Where(file => Path.GetExtension(file) is ".cs" or ".razor")
            .Where(file => !file.Split(Path.DirectorySeparatorChar).Any(part => part is "bin" or "obj" or "Migrations"))
            .ToList();

        Assert.NotEmpty(files);
        Assert.Empty(files
            .Where(file => !Allowed.Contains(Path.GetFileName(file)) && SystemClock().IsMatch(File.ReadAllText(file)))
            .Select(file => Path.GetRelativePath(Root(), file)));
    }
}
