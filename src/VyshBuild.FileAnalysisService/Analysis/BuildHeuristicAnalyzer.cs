using System.IO.Compression;
using System.Text;
using VyshBuild.Contracts;

namespace VyshBuild.FileAnalysisService.Analysis;

public sealed class BuildHeuristicAnalyzer
{
    private static readonly HashSet<string> CodeExts = new(StringComparer.OrdinalIgnoreCase)
        { ".cs", ".py", ".cpp", ".c", ".java", ".js", ".ts", ".go", ".rs" };

    private static readonly HashSet<string> BuildFiles = new(StringComparer.OrdinalIgnoreCase)
        { "CMakeLists.txt", "Makefile", "pom.xml", "package.json", "pyproject.toml", "Dockerfile", "go.mod", "Cargo.toml" };

    private static readonly HashSet<string> EntryFiles = new(StringComparer.OrdinalIgnoreCase)
        { "Program.cs", "Main.java", "main.py", "app.py", "main.cpp", "main.c", "index.js", "main.go" };

    public BuildReport Analyze(AnalyzeRequest req, byte[] content)
    {
        var checks = new List<BuildCheckResult>();
        var log = new List<string> { $"[VyshBuild] Проверка {req.FileName} ({req.StudentName}, {req.AssignmentId}, попытка #{req.AttemptNumber})" };

        if (content.Length == 0)
        {
            checks.Add(new("Размер файла", false, "Файл пуст (0 Б)."));
            log.Add("[1/3] Размер файла: FAIL (0 Б)");
            return Build(req, checks, log);
        }

        checks.Add(new("Размер файла", true, $"{content.Length} Б."));
        log.Add($"[1/3] Размер файла: OK ({content.Length} Б)");

        var ext = Path.GetExtension(req.FileName);
        if (ext.Equals(".zip", StringComparison.OrdinalIgnoreCase))
            CheckZip(content, checks, log);
        else if (CodeExts.Contains(ext))
            CheckSingleFile(req.FileName, content, checks, log);
        else
        {
            checks.Add(new("Формат", false, $"Неподдерживаемое расширение '{ext}'."));
            log.Add($"[2/3] Формат: FAIL ({ext})");
        }

        return Build(req, checks, log);
    }

    private static void CheckZip(byte[] content, List<BuildCheckResult> checks, List<string> log)
    {
        List<string> files = [];
        try
        {
            using var archive = new ZipArchive(new MemoryStream(content), ZipArchiveMode.Read);
            foreach (var e in archive.Entries)
            {
                if (!string.IsNullOrEmpty(e.Name))
                    files.Add(e.FullName.Replace('\\', '/'));
            }
        }
        catch (InvalidDataException)
        {
            checks.Add(new("ZIP-архив", false, "Архив повреждён."));
            log.Add("[2/3] ZIP-архив: FAIL (повреждён)");
            return;
        }

        var codeCount = files.Count(f => CodeExts.Contains(Path.GetExtension(f)));
        if (codeCount == 0)
        {
            var onlyReadme = files.Any(f => Path.GetFileName(f).StartsWith("README", StringComparison.OrdinalIgnoreCase));
            var msg = onlyReadme ? "В архиве нет кода (только README)." : "В архиве не найдено исходников.";
            checks.Add(new("Исходный код", false, msg));
            log.Add($"[2/3] Исходный код: FAIL ({msg})");
            return;
        }

        checks.Add(new("Исходный код", true, $"Файлов в архиве: {files.Count}, исходников: {codeCount}."));
        log.Add($"[2/3] Исходный код: OK (исходников: {codeCount})");

        var hasConfigOrEntry = files.Any(f =>
        {
            var name = Path.GetFileName(f);
            var ext = Path.GetExtension(name);
            return BuildFiles.Contains(name) || EntryFiles.Contains(name) ||
                   ext.Equals(".csproj", StringComparison.OrdinalIgnoreCase) ||
                   ext.Equals(".sln", StringComparison.OrdinalIgnoreCase);
        });

        checks.Add(new("Точка входа / конфиг", hasConfigOrEntry,
            hasConfigOrEntry ? "Найден проектный файл или точка входа." : "Не найден конфиг сборки (.csproj/CMake/...) и точка входа."));
        log.Add($"[3/3] Точка входа / конфиг: {(hasConfigOrEntry ? "OK" : "FAIL")}");
    }

    private static void CheckSingleFile(string fileName, byte[] content, List<BuildCheckResult> checks, List<string> log)
    {
        var text = Encoding.UTF8.GetString(content);
        var hasCode = !string.IsNullOrWhiteSpace(text);
        checks.Add(new("Исходный код", hasCode, hasCode ? $"Исходник {fileName} не пуст." : "Файл содержит только пробелы."));
        log.Add($"[2/3] Исходный код: {(hasCode ? "OK" : "FAIL")}");

        var noConflict = !text.Contains("<<<<<<<", StringComparison.Ordinal);
        checks.Add(new("Базовый синтаксис", noConflict, noConflict ? "Конфликтов слияния нет." : "Найдены маркеры merge-конфликта."));
        log.Add($"[3/3] Синтаксис: {(noConflict ? "OK" : "FAIL")}");
    }

    private static BuildReport Build(AnalyzeRequest req, List<BuildCheckResult> checks, List<string> log)
    {
        var passed = checks.All(c => c.Passed);
        var failed = checks.FirstOrDefault(c => !c.Passed);
        var summary = passed ? "Сборка прошла (зелёный билд — можно спать)." : $"Сборка провалена: {failed?.Details}";
        log.Add(passed ? "[RESULT] GREEN" : $"[RESULT] RED — {failed?.Details}");

        return new BuildReport(
            Guid.NewGuid(), req.SubmissionId, req.ArtifactId, req.StudentName, req.AssignmentId,
            req.FileName, req.AttemptNumber, passed ? "Green" : "Red", passed, summary, checks, log, DateTimeOffset.UtcNow);
    }
}
