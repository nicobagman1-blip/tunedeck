using TuneDeck.Core.Browsing;

namespace TuneDeck.Core.Tests;

public class ArchitectureTests
{
    [Fact]
    public void Core_DoesNotReferenceTheDeviceLibrary() =>
        Assert.DoesNotContain(
            typeof(DeviceBrowser).Assembly.GetReferencedAssemblies(),
            a => a.Name!.StartsWith("MediaDevices", StringComparison.OrdinalIgnoreCase));

    [Fact]
    public void Tests_DoNotLoadTheDeviceLibrary() =>
        Assert.DoesNotContain(
            typeof(ArchitectureTests).Assembly.GetReferencedAssemblies(),
            a => a.Name!.StartsWith("MediaDevices", StringComparison.OrdinalIgnoreCase) || a.Name == "TuneDeck.Device");

    [Fact]
    public void Core_DoesNotReferenceTheTagLibrary() =>
        Assert.DoesNotContain(
            typeof(DeviceBrowser).Assembly.GetReferencedAssemblies(),
            a => a.Name!.Equals("ATL", StringComparison.OrdinalIgnoreCase));

    // Source-level, because the WPF app can't be loaded from these tests: only the adapter may use ATL.NET.
    [Fact]
    public void OnlyTheTagAdapter_UsesTheTagLibrary()
    {
        string src = Path.Combine(RepositoryRoot(), "src");
        string adapter = Path.Combine(src, "TuneDeck.Tags") + Path.DirectorySeparatorChar;
        var offenders = Directory.EnumerateFiles(src, "*.*", SearchOption.AllDirectories)
            .Where(f => f.EndsWith(".cs", StringComparison.Ordinal) || f.EndsWith(".csproj", StringComparison.Ordinal))
            .Where(f => !f.StartsWith(adapter, StringComparison.OrdinalIgnoreCase))
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Where(f => File.ReadLines(f).Any(l => l.Contains("using ATL", StringComparison.Ordinal) || l.Contains("z440.atl", StringComparison.OrdinalIgnoreCase)))
            .ToList();

        Assert.Empty(offenders);
    }

    private static string RepositoryRoot()
    {
        DirectoryInfo? folder = new(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "TuneDeck.slnx")))
        {
            folder = folder.Parent;
        }

        return folder?.FullName ?? throw new InvalidOperationException("Repository root not found.");
    }
}
