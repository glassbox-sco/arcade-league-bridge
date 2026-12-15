using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ArcadeLeagueBridge;

internal sealed class BridgeApiClient : IDisposable
{
    private static readonly HttpClient SharedHttp = new(new SocketsHttpHandler
    {
        AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate,
        PooledConnectionLifetime = TimeSpan.FromMinutes(10)
    })
    {
        Timeout = TimeSpan.FromSeconds(90)
    };

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly HttpClient _http;
    private readonly bool _ownsClient;

    public BridgeApiClient(HttpClient? httpClient = null)
    {
        _http = httpClient ?? SharedHttp;
        _ownsClient = httpClient is not null;
    }

    public async Task<PairStartResult> StartPairingAsync(string deviceName, CancellationToken cancellationToken = default)
    {
        var result = await SendJsonAsync<PairStartResult>("pair_start", new { deviceName }, null, cancellationToken);
        if (string.IsNullOrWhiteSpace(result.DeviceToken) || string.IsNullOrWhiteSpace(result.PairingCode))
            throw new InvalidDataException("The Arcade League API returned an incomplete pairing response.");
        return result;
    }

    public Task<PairStatusResult> GetPairingStatusAsync(string deviceToken, CancellationToken cancellationToken = default)
        => SendJsonAsync<PairStatusResult>("pair_status", new Dictionary<string, object?>(), deviceToken, cancellationToken);

    public Task<ChallengeListResult> GetLiveChallengesAsync(string deviceToken, CancellationToken cancellationToken = default)
        => SendJsonAsync<ChallengeListResult>("challenges_list", new Dictionary<string, object?>(), deviceToken, cancellationToken);

    /// <summary>
    /// Reads this machine's new-challenge alert switch, or saves it when <paramref name="challengeAlerts"/>
    /// is given. Older servers without the action answer with an error.
    /// </summary>
    public Task<CompanionSettingsResult> CompanionSettingsAsync(string deviceToken, bool? challengeAlerts, CancellationToken cancellationToken = default)
    {
        var body = new Dictionary<string, object?>();
        if (challengeAlerts.HasValue) body["challengeAlerts"] = challengeAlerts.Value;
        return SendJsonAsync<CompanionSettingsResult>("companion_settings", body, deviceToken, cancellationToken);
    }

    public async Task<ProofUploadResult> UploadProofAsync(
        string deviceToken,
        string challengeType,
        string screenshotPath,
        CancellationToken cancellationToken = default)
    {
        if (!File.Exists(screenshotPath))
            throw new FileNotFoundException("The screenshot file could not be found.", screenshotPath);

        if (!BridgeChallenge.IsSupportedType(challengeType))
            throw new InvalidDataException("The selected Challenge type is not supported.");

        var extension = Path.GetExtension(screenshotPath).ToLowerInvariant();
        var contentType = extension switch
        {
            ".jpg" or ".jpeg" => "image/jpeg",
            ".png" => "image/png",
            ".webp" => "image/webp",
            ".gif" => "image/gif",
            _ => throw new InvalidDataException("Only JPG, PNG, WebP and GIF screenshots are supported.")
        };

        var fileInfo = new FileInfo(screenshotPath);
        if (fileInfo.Length <= 0 || fileInfo.Length > 15L * 1024 * 1024)
            throw new InvalidDataException("Screenshot must be greater than zero and no larger than 15 MB.");

        var url = $"{BridgeApiConfiguration.FunctionUrl}?action=proof_upload&challengeType={Uri.EscapeDataString(challengeType)}";
        using var request = new HttpRequestMessage(HttpMethod.Post, url);
        AddPublicApiKey(request);
        request.Headers.TryAddWithoutValidation("x-arcade-bridge-token", deviceToken);
        var stream = new FileStream(screenshotPath, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true);
        request.Content = new StreamContent(stream);
        request.Content.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        request.Content.Headers.ContentLength = fileInfo.Length;

        using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        EnsureSuccess(response, body);

        var result = JsonSerializer.Deserialize<ProofUploadResult>(body, JsonOptions)
            ?? throw new InvalidDataException("The API returned an empty screenshot upload response.");
        if (string.IsNullOrWhiteSpace(result.ProofPath))
            throw new InvalidDataException("The API did not return a screenshot reference.");
        if (!string.Equals(result.ChallengeType, challengeType, StringComparison.Ordinal))
            throw new InvalidDataException("The API returned an evidence reference for a different Challenge type.");
        return result;
    }

    public Task<ScoreSubmitResult> SubmitScoreAsync(
        string deviceToken,
        BridgeChallenge challenge,
        string resultValue,
        string proofPath,
        Guid idempotencyKey,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(challenge);
        return SendJsonAsync<ScoreSubmitResult>("score_submit", new
        {
            challengeType = challenge.ChallengeType,
            challengeId = challenge.ChallengeIdOrId,
            result = resultValue,
            proofPath,
            idempotencyKey = idempotencyKey.ToString("D")
        }, deviceToken, cancellationToken);
    }

    public async Task RemoveUnusedProofAsync(string deviceToken, string proofPath, CancellationToken cancellationToken = default)
    {
        _ = await SendJsonAsync<JsonElement>("proof_remove", new { proofPath }, deviceToken, cancellationToken);
    }

    private async Task<T> SendJsonAsync<T>(string action, object body, string? deviceToken, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.SerializeToElement(body, JsonOptions);
        var requestBody = new Dictionary<string, JsonElement>
        {
            ["action"] = JsonSerializer.SerializeToElement(action)
        };
        foreach (var property in payload.EnumerateObject())
            requestBody[property.Name] = property.Value;

        using var request = new HttpRequestMessage(HttpMethod.Post, BridgeApiConfiguration.FunctionUrl);
        AddPublicApiKey(request);
        if (!string.IsNullOrWhiteSpace(deviceToken))
            request.Headers.TryAddWithoutValidation("x-arcade-bridge-token", deviceToken);
        request.Content = JsonContent.Create(requestBody, options: JsonOptions);

        using var response = await _http.SendAsync(request, cancellationToken);
        var responseBody = await response.Content.ReadAsStringAsync(cancellationToken);
        EnsureSuccess(response, responseBody);
        return JsonSerializer.Deserialize<T>(responseBody, JsonOptions)
            ?? throw new InvalidDataException("The Arcade League API returned an empty response.");
    }

    private static void AddPublicApiKey(HttpRequestMessage request)
    {
        // Publishable key is public by design. The privileged secret key remains server-side.
        request.Headers.TryAddWithoutValidation("apikey", BridgeApiConfiguration.PublishableKey);
    }

    private static void EnsureSuccess(HttpResponseMessage response, string body)
    {
        if (response.IsSuccessStatusCode) return;

        var message = $"Arcade League API returned {(int)response.StatusCode} ({response.ReasonPhrase}).";
        try
        {
            using var document = JsonDocument.Parse(body);
            if (document.RootElement.TryGetProperty("error", out var error) && error.ValueKind == JsonValueKind.String)
                message = error.GetString() ?? message;
        }
        catch (JsonException) { /* Keep the HTTP status message. */ }

        throw new HttpRequestException(message, null, response.StatusCode);
    }

    public void Dispose()
    {
        if (_ownsClient) _http.Dispose();
    }
}

internal sealed class PairStartResult
{
    [JsonPropertyName("pairingCode")] public string PairingCode { get; set; } = "";
    [JsonPropertyName("deviceToken")] public string DeviceToken { get; set; } = "";
    [JsonPropertyName("expiresAt")] public DateTimeOffset ExpiresAt { get; set; }
    [JsonPropertyName("pollIntervalSeconds")] public int PollIntervalSeconds { get; set; } = 3;
}

internal sealed class PairStatusResult
{
    [JsonPropertyName("status")] public string Status { get; set; } = "";
    [JsonPropertyName("deviceId")] public string? DeviceId { get; set; }
    [JsonPropertyName("deviceName")] public string? DeviceName { get; set; }
    [JsonPropertyName("playerUsername")] public string? PlayerUsername { get; set; }
    [JsonPropertyName("expiresAt")] public DateTimeOffset? ExpiresAt { get; set; }
}

internal sealed class ChallengeListResult
{
    [JsonPropertyName("challenges")] public List<BridgeChallenge> Challenges { get; set; } = [];
    [JsonPropertyName("challengeTypes")] public List<string> ChallengeTypes { get; set; } = [];
    [JsonPropertyName("playerUsername")] public string? PlayerUsername { get; set; }
    [JsonPropertyName("serverTime")] public DateTimeOffset? ServerTime { get; set; }
    /// <summary>This machine's new-challenge alert switch (null from servers before 2026-12-15).</summary>
    [JsonPropertyName("challengeAlerts")] public bool? ChallengeAlerts { get; set; }
    [JsonPropertyName("challengeSetKey")] public string? ChallengeSetKey { get; set; }
    /// <summary>When the soonest live challenge ends: a good moment to look again.</summary>
    [JsonPropertyName("nextChangeAt")] public DateTimeOffset? NextChangeAt { get; set; }
}

internal sealed class CompanionSettingsResult
{
    [JsonPropertyName("ok")] public bool Ok { get; set; }
    [JsonPropertyName("challengeAlerts")] public bool ChallengeAlerts { get; set; } = true;
    [JsonPropertyName("challengeAlertsSettingAvailable")] public bool ChallengeAlertsSettingAvailable { get; set; } = true;
}

internal sealed class BridgeChallenge
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("challengeId")] public string ChallengeId { get; set; } = "";
    [JsonPropertyName("challengeType")] public string ChallengeType { get; set; } = "";
    [JsonPropertyName("category")] public string Category { get; set; } = "";
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("gameName")] public string GameName { get; set; } = "";
    [JsonPropertyName("format")] public string Format { get; set; } = "High Score";
    [JsonPropertyName("resultKind")] public string ResultKind { get; set; } = "score";
    [JsonPropertyName("rankingDirection")] public string RankingDirection { get; set; } = "higher";
    [JsonPropertyName("decimalPlaces")] public int DecimalPlaces { get; set; }
    [JsonPropertyName("startsAt")] public DateTimeOffset? StartsAt { get; set; }
    [JsonPropertyName("endsAt")] public DateTimeOffset? EndsAt { get; set; }
    [JsonPropertyName("rules")] public string? Rules { get; set; }
    [JsonPropertyName("seasonName")] public string? SeasonName { get; set; }
    [JsonPropertyName("weekNumber")] public int? WeekNumber { get; set; }
    [JsonPropertyName("startingPoint")] public string? StartingPoint { get; set; }
    [JsonPropertyName("specificLevel")] public string? SpecificLevel { get; set; }
    [JsonPropertyName("personalBestAvailable")] public bool? PersonalBestAvailable { get; set; }
    [JsonPropertyName("personalBest")] public decimal? PersonalBest { get; set; }
    /// <summary>MAME ROM short name (games.mame_rom_name), when the Bridge API provides it.</summary>
    [JsonPropertyName("romName")] public string? RomName { get; set; }
    /// <summary>Optional list of accepted ROM names (for example a parent and allowed clones).</summary>
    [JsonPropertyName("romNames")] public List<string>? RomNames { get; set; }

    [JsonIgnore]
    public IReadOnlyList<string> AllRomNames =>
        (RomNames ?? [])
            .Append(RomName ?? string.Empty)
            .Select(rom => rom.Trim().ToLowerInvariant())
            .Where(rom => rom.Length > 0)
            .Distinct()
            .ToList();

    /// <summary>Set by Bridge when this Challenge matches the detected game.</summary>
    [JsonIgnore] public bool IsDetected { get; set; }

    [JsonIgnore]
    public string GameTitle => string.IsNullOrWhiteSpace(GameName) ? Name : GameName;

    [JsonIgnore]
    public string CategoryLabel => (string.IsNullOrWhiteSpace(Category) ? ChallengeType switch
    {
        "arcade" => "Arcade",
        "racing" => "Racing",
        "shoot_em_ups" => "Shoot 'em Ups",
        "light_gun" => "Light Gun",
        _ => "Challenge"
    } : Category).ToUpperInvariant();

    [JsonIgnore]
    public string CardSubtitle
    {
        get
        {
            var parts = new List<string>();
            if (!string.IsNullOrWhiteSpace(Name) && !string.Equals(Name, GameTitle, StringComparison.OrdinalIgnoreCase)) parts.Add(Name);
            parts.Add(DisplayFormat);
            if (EndsAt.HasValue) parts.Add($"Ends {EndsAt.Value.ToLocalTime():ddd d MMM HH:mm}");
            return string.Join("  ·  ", parts);
        }
    }

    /// <summary>Category colours follow the Arcade League website accents.</summary>
    [JsonIgnore]
    public Avalonia.Media.IBrush AccentBrush => Avalonia.Media.Brush.Parse(ChallengeType switch
    {
        "racing" => "#FFD24B",
        "shoot_em_ups" => "#FF48BC",
        "light_gun" => "#55F39B",
        _ => "#27CFFF"
    });

    [JsonIgnore]
    public string SelectionKey => $"{ChallengeType}:{ChallengeIdOrId}";

    [JsonIgnore]
    public string ChallengeIdOrId => !string.IsNullOrWhiteSpace(ChallengeId) ? ChallengeId : Id;

    [JsonIgnore]
    public int EffectiveDecimalPlaces => DecimalPlaces > 0 ? DecimalPlaces
        : (ChallengeType == "arcade" && string.Equals(Format, "Lowest Time", StringComparison.OrdinalIgnoreCase) ? 2 : 0);

    [JsonIgnore]
    public string EffectiveRankingDirection =>
        ChallengeType == "arcade" && string.Equals(Format, "Lowest Time", StringComparison.OrdinalIgnoreCase)
            ? "lower"
            : RankingDirection;

    [JsonIgnore]
    public string DisplayFormat => Format switch
    {
        "fastest_time" => "Fastest Completion Time",
        "high_score" => "High Score",
        _ => Format
    };

    [JsonIgnore]
    public string DisplayLabel
    {
        get
        {
            var category = string.IsNullOrWhiteSpace(Category) ? "Challenge" : Category;
            var game = string.IsNullOrWhiteSpace(GameName) ? Name : GameName;
            var title = !string.IsNullOrWhiteSpace(Name) && !string.Equals(Name, game, StringComparison.OrdinalIgnoreCase)
                ? $" — {Name}"
                : "";
            return $"[{category}] {game}{title} · {DisplayFormat}";
        }
    }

    public bool IsTimeResult => string.Equals(ResultKind, "time", StringComparison.OrdinalIgnoreCase);

    public static bool IsSupportedType(string type)
        => type is "arcade" or "racing" or "shoot_em_ups" or "light_gun";
}

internal sealed class ProofUploadResult
{
    [JsonPropertyName("proofPath")] public string ProofPath { get; set; } = "";
    [JsonPropertyName("challengeType")] public string ChallengeType { get; set; } = "";
    [JsonPropertyName("sizeBytes")] public long SizeBytes { get; set; }
    [JsonPropertyName("contentType")] public string ContentType { get; set; } = "";
}

internal sealed class ScoreSubmitResult
{
    [JsonPropertyName("ok")] public bool Ok { get; set; }
    [JsonPropertyName("challengeType")] public string ChallengeType { get; set; } = "";
    [JsonPropertyName("resultId")] public string ResultId { get; set; } = "";
    [JsonPropertyName("improved")] public bool Improved { get; set; } = true;
    [JsonPropertyName("published")] public bool Published { get; set; }
    [JsonPropertyName("status")] public string Status { get; set; } = "";
    [JsonPropertyName("gameHighScoreSubmitted")] public bool GameHighScoreSubmitted { get; set; }
    [JsonPropertyName("replayed")] public bool Replayed { get; set; }
    [JsonPropertyName("message")] public string Message { get; set; } = "";
}
