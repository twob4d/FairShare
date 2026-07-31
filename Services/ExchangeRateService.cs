using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace FairShare.Services;

// Fetches live rates and converts amounts between supported currencies.
public sealed class ExchangeRateService
{
    private readonly HttpClient _httpClient;
    private readonly Dictionary<string, decimal> _rates = new(StringComparer.OrdinalIgnoreCase);

    public ExchangeRateService(HttpClient httpClient)
    {
        _httpClient = httpClient;
        UseFallbackRates("ZAR");
    }

    public string BaseCurrency { get; private set; } = "ZAR";
    public DateTimeOffset? LastUpdated { get; private set; }
    public bool IsLive { get; private set; }
    public IReadOnlyDictionary<string, decimal> Rates => _rates;

    public async Task<RateRefreshResult> RefreshAsync(
        string baseCurrency,
        string? apiKey,
        CancellationToken cancellationToken = default)
    {
        baseCurrency = baseCurrency.Trim().ToUpperInvariant();
        // Keep the application usable when no live API key is configured.
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            UseFallbackRates(baseCurrency);
            return new(false, "Add your ExchangeRate-API key in Settings to use live rates.");
        }

        try
        {
            var endpoint = $"https://v6.exchangerate-api.com/v6/{Uri.EscapeDataString(apiKey.Trim())}/latest/{Uri.EscapeDataString(baseCurrency)}";
            using var response = await _httpClient.GetAsync(endpoint, cancellationToken);
            response.EnsureSuccessStatusCode();
            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            var payload = await JsonSerializer.DeserializeAsync<ExchangeRateResponse>(stream, cancellationToken: cancellationToken);

            if (payload?.Result != "success" || payload.ConversionRates is null)
            {
                return new(false, FriendlyError(payload?.ErrorType));
            }

            _rates.Clear();
            foreach (var rate in payload.ConversionRates)
            {
                _rates[rate.Key] = rate.Value;
            }

            BaseCurrency = payload.BaseCode ?? baseCurrency;
            LastUpdated = payload.LastUpdateUnix is long timestamp
                ? DateTimeOffset.FromUnixTimeSeconds(timestamp)
                : DateTimeOffset.UtcNow;
            IsLive = true;
            return new(true, $"Live rates updated {LastUpdated:dd MMM, HH:mm}.");
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or JsonException)
        {
            return new(false, "Could not refresh live rates. Existing rates are still available.");
        }
    }

    public decimal Convert(decimal amount, string fromCurrency, string toCurrency)
    {
        // No calculation is needed when both currency codes match.
        if (fromCurrency.Equals(toCurrency, StringComparison.OrdinalIgnoreCase))
        {
            return amount;
        }

        if (!_rates.TryGetValue(fromCurrency, out var fromRate) ||
            !_rates.TryGetValue(toCurrency, out var toRate) ||
            fromRate == 0)
        {
            return amount;
        }

        return decimal.Round(amount / fromRate * toRate, 2);
    }

    private void UseFallbackRates(string baseCurrency)
    {
        // These approximate rates support offline demonstrations only.
        var zarRates = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase)
        {
            ["ZAR"] = 1m,
            ["USD"] = 0.055m,
            ["EUR"] = 0.047m,
            ["GBP"] = 0.041m,
            ["AUD"] = 0.084m,
            ["CAD"] = 0.075m,
            ["JPY"] = 8.55m
        };

        var baseInZar = 1m / zarRates.GetValueOrDefault(baseCurrency, 1m);
        _rates.Clear();
        foreach (var rate in zarRates)
        {
            _rates[rate.Key] = rate.Value * baseInZar;
        }

        BaseCurrency = baseCurrency;
        LastUpdated = null;
        IsLive = false;
    }

    private static string FriendlyError(string? errorType) => errorType switch
    {
        "invalid-key" => "The API key is invalid. Check it in Settings.",
        "inactive-account" => "Confirm your ExchangeRate-API account before refreshing.",
        "quota-reached" => "The API quota has been reached. Existing rates are still available.",
        "unsupported-code" => "This base currency is not supported by the rate service.",
        _ => "The rate service returned an unexpected response."
    };

    private sealed class ExchangeRateResponse
    {
        [JsonPropertyName("result")]
        public string? Result { get; init; }

        [JsonPropertyName("error-type")]
        public string? ErrorType { get; init; }

        [JsonPropertyName("base_code")]
        public string? BaseCode { get; init; }

        [JsonPropertyName("time_last_update_unix")]
        public long? LastUpdateUnix { get; init; }

        [JsonPropertyName("conversion_rates")]
        public Dictionary<string, decimal>? ConversionRates { get; init; }
    }
}

public sealed record RateRefreshResult(bool Success, string Message);
