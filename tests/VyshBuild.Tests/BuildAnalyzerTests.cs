using System.IO.Compression;
using System.Text;
using VyshBuild.Contracts;
using VyshBuild.FileAnalysisService.Analysis;
using VyshBuild.FileStoringService.Storage;
using Xunit;

namespace VyshBuild.Tests;

public class BuildAnalyzerTests
{
    private readonly BuildHeuristicAnalyzer _analyzer = new();

    [Fact]
    public void ValidCSharpZip_ReturnsGreen()
    {
        var zip = MakeZip(("App.csproj", "<Project/>"), ("Program.cs", "Console.WriteLine(1);"));
        var report = _analyzer.Analyze(Req("app.zip"), zip);

        Assert.True(report.Passed);
        Assert.Equal("Green", report.Status);
    }

    [Fact]
    public void EmptyFile_ReturnsRed()
    {
        var report = _analyzer.Analyze(Req("empty.cs"), []);

        Assert.False(report.Passed);
        Assert.Equal("Red", report.Status);
    }

    [Fact]
    public void ReadmeOnlyZip_ReturnsRed()
    {
        var report = _analyzer.Analyze(Req("readme.zip"), MakeZip(("README.md", "# Docs")));

        Assert.False(report.Passed);
        Assert.Contains(report.Checks, c => !c.Passed && c.Details.Contains("README"));
    }

    [Fact]
    public void BrokenZip_ReturnsRed()
    {
        var report = _analyzer.Analyze(Req("broken.zip"), Encoding.UTF8.GetBytes("not-a-zip"));

        Assert.False(report.Passed);
        Assert.Equal("Red", report.Status);
    }

    [Fact]
    public async Task ArtifactStorage_SavesFileAndIncrementsAttempt()
    {
        var dir = Path.Combine(Path.GetTempPath(), "vyshbuild-" + Guid.NewGuid().ToString("N"));
        try
        {
            var storage = new LocalFileArtifactStorage(dir);
            var data = Encoding.UTF8.GetBytes("Console.WriteLine(42);");

            var first = await storage.SaveAsync("Иван", "HW-3", "Program.cs", new MemoryStream(data), CancellationToken.None);
            var second = await storage.SaveAsync("Иван", "HW-3", "Program.cs", new MemoryStream(data), CancellationToken.None);

            Assert.Equal(1, first.AttemptNumber);
            Assert.Equal(2, second.AttemptNumber);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }

    private static AnalyzeRequest Req(string file) => new(Guid.NewGuid(), Guid.NewGuid(), "Иван", "HW-3", file, 1);

    private static byte[] MakeZip(params (string Name, string Text)[] items)
    {
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, text) in items)
            {
                using var w = new StreamWriter(zip.CreateEntry(name).Open(), Encoding.UTF8);
                w.Write(text);
            }
        }
        return ms.ToArray();
    }
}
