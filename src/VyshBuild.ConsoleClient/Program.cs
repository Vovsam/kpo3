using System.IO.Compression;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using VyshBuild.Contracts;

Console.OutputEncoding = Encoding.UTF8;
Console.InputEncoding = Encoding.UTF8;

var baseUrl = (args.FirstOrDefault() ?? Environment.GetEnvironmentVariable("GATEWAY_URL") ?? "http://localhost:5000").TrimEnd('/');
using var http = new HttpClient { BaseAddress = new Uri(baseUrl + "/"), Timeout = TimeSpan.FromSeconds(15) };
var jsonOpts = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };

Console.WriteLine("==================================================");
Console.WriteLine("    СИСТЕМА «ВЫШBUILD» (УЧЕБНЫЙ CI-ЛАЙТ ФКН ВШЭ)");
Console.WriteLine("    Микросервисы · API Gateway · Docker Compose");
Console.WriteLine("==================================================");

var exit = false;
while (!exit)
{
    Console.WriteLine("\nМЕНЮ:\n1. Статус сервисов | 2. Отправить работу | 3. Сводка по заданию\n4. Повторить анализ | 5. [ДЕМО] Сценарий ТЗ | 0. Выход");
    Console.Write("Действие: ");
    var raw = Console.ReadLine();
    if (raw is null) break;
    var cmd = raw.TrimStart('\uFEFF').Trim();
    Console.WriteLine();

    try
    {
        switch (cmd)
        {
            case "1":
                using (var r = await http.GetAsync("health"))
                    Console.WriteLine($"HTTP {(int)r.StatusCode}: {await r.Content.ReadAsStringAsync()}");
                break;

            case "2":
                Console.Write("Студент: "); var student = Console.ReadLine()?.Trim() ?? "";
                Console.Write("Задание (например, HW-3): "); var assign = Console.ReadLine()?.Trim() ?? "";
                Console.Write("Путь к файлу: "); var path = (Console.ReadLine()?.Trim() ?? "").Trim('"');
                if (!File.Exists(path)) { Console.WriteLine("Файл не найден."); break; }
                await SubmitAndPrintAsync(student, assign, Path.GetFileName(path), await File.ReadAllBytesAsync(path));
                break;

            case "3":
                Console.Write("Задание (Enter = HW-3): ");
                var id = Console.ReadLine()?.Trim();
                if (string.IsNullOrEmpty(id)) id = "HW-3";
                await PrintSummaryAsync(id);
                break;

            case "4":
                Console.Write("SubmissionId: ");
                if (!Guid.TryParse(Console.ReadLine()?.Trim(), out var subId)) { Console.WriteLine("Некорректный GUID."); break; }
                using (var r = await http.PostAsync($"api/submissions/{subId}/analyze", null))
                    await HandleSubmissionResponseAsync(r);
                break;

            case "5":
                Console.WriteLine("=== СКВОЗНОЙ СЦЕНАРИЙ «ВЫШBUILD» ===\n");
                await SubmitAndPrintAsync("Иван Иванов", "HW-3", "valid_project.zip", MakeZip(("App.csproj", "<Project/>"), ("Program.cs", "Console.WriteLine(1);")));
                await SubmitAndPrintAsync("Анна Смирнова", "HW-3", "only_readme.zip", MakeZip(("README.md", "# Забыл код")));
                await SubmitAndPrintAsync("Пётр Сидоров", "HW-3", "empty.cs", []);
                await PrintSummaryAsync("HW-3");
                Console.WriteLine("\n=== СЦЕНАРИЙ ЗАВЕРШЁН ===");
                break;

            case "0":
                exit = true;
                break;

            default:
                Console.WriteLine("Неизвестная команда.");
                break;
        }
    }
    catch (Exception ex)
    {
        Console.ForegroundColor = ConsoleColor.Red;
        Console.WriteLine($"[Ошибка] {ex.Message}");
        Console.ResetColor();
    }
}

async Task SubmitAndPrintAsync(string student, string assignment, string fileName, byte[] data)
{
    using var mp = new MultipartFormDataContent();
    mp.Add(new StringContent(student), "studentName");
    mp.Add(new StringContent(assignment), "assignmentId");
    using var content = new ByteArrayContent(data);
    content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
    mp.Add(content, "file", fileName);

    using var res = await http.PostAsync("api/submissions", mp);
    await HandleSubmissionResponseAsync(res);
}

async Task HandleSubmissionResponseAsync(HttpResponseMessage res)
{
    if (!res.IsSuccessStatusCode)
    {
        var err = await res.Content.ReadFromJsonAsync<ApiErrorResponse>(jsonOpts);
        Console.ForegroundColor = ConsoleColor.Red;
        Console.WriteLine($"[HTTP {(int)res.StatusCode} · {err?.Service}] {err?.Error}: {err?.Details}");
        Console.ResetColor();
        return;
    }

    var body = await res.Content.ReadFromJsonAsync<SubmissionWithReportResponse>(jsonOpts);
    if (body is null) return;
    var rep = body.Report;

    Console.ForegroundColor = rep.Passed ? ConsoleColor.Green : ConsoleColor.Red;
    Console.WriteLine($"[{(rep.Passed ? "GREEN" : "RED")}] {rep.StudentName} | {rep.FileName} (попытка #{rep.AttemptNumber})");
    Console.ResetColor();
    Console.WriteLine($"  Итог: {rep.Summary}");
    foreach (var line in rep.BuildLog) Console.WriteLine($"  {line}");
    Console.WriteLine($"  HTML-карточка: {baseUrl}{body.ReportCardUrl}\n");
}

async Task PrintSummaryAsync(string assignmentId)
{
    using var res = await http.GetAsync($"assignments/{Uri.EscapeDataString(assignmentId)}/reports");
    if (!res.IsSuccessStatusCode)
    {
        Console.WriteLine($"HTTP {(int)res.StatusCode}: {await res.Content.ReadAsStringAsync()}");
        return;
    }

    var s = await res.Content.ReadFromJsonAsync<AssignmentReportsSummary>(jsonOpts);
    if (s is null) return;

    Console.WriteLine($"Задание: {s.AssignmentId} | Сдач: {s.TotalSubmissions} | Green: {s.GreenCount} | Red: {s.RedCount} | Успешность: {s.PassRatePercent:F1}%");
    Console.WriteLine("----------------------------------------------------------------");
    Console.WriteLine("| Студент              | Файл                 | Статус         |");
    Console.WriteLine("----------------------------------------------------------------");
    foreach (var r in s.Reports)
        Console.WriteLine($"| {r.StudentName,-20} | {r.FileName,-20} | {r.Status,-14} |");
    Console.WriteLine("----------------------------------------------------------------");
}

static byte[] MakeZip(params (string Name, string Text)[] items)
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
