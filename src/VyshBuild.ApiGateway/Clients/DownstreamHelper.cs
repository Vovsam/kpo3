using System.Net.Http.Json;
using System.Text.Json;
using VyshBuild.Contracts;

namespace VyshBuild.ApiGateway.Clients;

public sealed record CallResult<T>(bool IsSuccess, int StatusCode, T? Value, ApiErrorResponse? Error);

public static class DownstreamHelper
{
    private static readonly JsonSerializerOptions JsonOpts = new() { PropertyNameCaseInsensitive = true };

    public static async Task<bool> PingAsync(HttpClient client, CancellationToken ct)
    {
        try { using var res = await client.GetAsync("health", ct); return res.IsSuccessStatusCode; }
        catch { return false; }
    }

    public static async Task<CallResult<T>> SendAsync<T>(
        string serviceName,
        Func<Task<HttpResponseMessage>> call,
        Guid? submissionId = null,
        Guid? artifactId = null,
        string? downHint = null,
        CancellationToken ct = default)
    {
        try
        {
            using var res = await call();
            if (res.IsSuccessStatusCode)
            {
                var value = typeof(T) == typeof(string)
                    ? (T)(object)await res.Content.ReadAsStringAsync(ct)
                    : await res.Content.ReadFromJsonAsync<T>(JsonOpts, ct);
                return new(true, (int)res.StatusCode, value, null);
            }

            var body = await res.Content.ReadAsStringAsync(ct);
            ApiErrorResponse? parsed = null;
            try { parsed = JsonSerializer.Deserialize<ApiErrorResponse>(body, JsonOpts); } catch { }
            var err = parsed ?? new ApiErrorResponse(serviceName, $"Ошибка {serviceName}", $"HTTP {(int)res.StatusCode}", submissionId, artifactId);
            return new(false, (int)res.StatusCode, default, err);
        }
        catch (TaskCanceledException)
        {
            return new(false, 504, default, new ApiErrorResponse(serviceName, $"Таймаут {serviceName}", downHint ?? "Превышено время ожидания.", submissionId, artifactId));
        }
        catch (HttpRequestException ex)
        {
            var details = downHint is null ? ex.Message : $"{downHint} ({ex.Message})";
            return new(false, 503, default, new ApiErrorResponse(serviceName, $"{serviceName} недоступен", details, submissionId, artifactId));
        }
    }
}
