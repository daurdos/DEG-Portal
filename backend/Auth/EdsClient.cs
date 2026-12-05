using System.Net.Http.Json;
using System.Text;

namespace DegPortal.Api.Auth;

/// <summary>Ответ eds-service о проверке подписи.</summary>
public record EdsVerifyResult(
    bool Valid,
    string? Iin,
    string? FullName,
    string? Bin,
    string? OrganizationName,
    string? Error,
    string? Serial = null,
    DateTimeOffset? NotAfter = null,
    DateTimeOffset? SignedAt = null,
    bool HasTimestamp = false);

/// <summary>
/// Клиент к eds-service (Java + KalkanCrypt) внутри Docker-сети.
/// Контракт: POST /verify { cms: base64 CMS, data: base64 исходных данных }
/// → { valid, iin, fullName, bin, organizationName, error }.
/// Сервис проверяет: подпись, что подписаны именно эти данные, цепочку НУЦ,
/// срок и статус сертификата (OCSP).
/// </summary>
public class EdsClient(HttpClient http, ILogger<EdsClient> log)
{
    /// <param name="purpose">auth — вход; sign — подписание документа; recheck — повторная проверка принятой подписи</param>
    public async Task<EdsVerifyResult> VerifyAsync(string cmsBase64, string signedText, CancellationToken ct, string purpose = "auth")
    {
        var payload = new
        {
            cms = cmsBase64,
            data = Convert.ToBase64String(Encoding.UTF8.GetBytes(signedText)),
            purpose,
        };
        try
        {
            using var resp = await http.PostAsJsonAsync("/verify", payload, ct);
            if ((int)resp.StatusCode == 404 || (int)resp.StatusCode == 501)
                return Fail("Проверка ЭЦП ещё не подключена");
            var result = await resp.Content.ReadFromJsonAsync<EdsVerifyResult>(cancellationToken: ct);
            return result ?? Fail("Пустой ответ сервиса ЭЦП");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
        {
            log.LogError(ex, "EDS service error");
            return Fail("Сервис проверки ЭЦП недоступен");
        }
    }

    private static EdsVerifyResult Fail(string error) => new(false, null, null, null, null, error);
}
