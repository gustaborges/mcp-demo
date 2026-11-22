using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using System.ComponentModel;
using System.Globalization;
using System.Text.Json;

namespace QuickstartWeatherServer.Tools;

[McpServerToolType]
public static class WeatherTools
{
    private const string GeocodingUrl = "https://geocoding-api.open-meteo.com/v1/search";
    private const string ForecastUrl = "https://api.open-meteo.com/v1/forecast";

    // Max allowed by the geocoding API. The country filter is applied by the API *before* this limit,
    // so a big value is what lets the municipality seat survive when a name has many homonyms.
    private const int GeocodingCount = 100;
    private const int MaxCandidates = 10;
    private const double DominanceFactor = 10;

    // GeoNames feature codes: capital and administrative seats are what people usually mean by "a city".
    private static readonly HashSet<string> SeatCodes = ["PPLC", "PPLA", "PPLA2", "PPLA3"];

    private sealed record Place(JsonElement Raw, bool IsSeat, double Population);

    [McpServerTool, Description("Search for a city by name and get its coordinates (latitude/longitude). Use this before GetForecast or GetCurrentWeather when the user gives a city name. If several cities share the name, pass the state to disambiguate.")]
    public static async Task<string> SearchLocation(
        McpServer server,
        HttpClient client,
        [Description("City name, e.g. 'São Paulo' or 'Curitiba'.")] string name,
        [Description("Optional ISO 3166-1 alpha-2 country code to filter results. Defaults to 'BR'.")] string countryCode = "BR",
        [Description("Optional state name or abbreviation (e.g. 'SP', 'Paraná') to disambiguate homonymous cities.")] string? state = null)
    {
        // The API accepts "city, state" (the qualifier must match admin1 exactly or be its abbreviation).
        var query = string.IsNullOrWhiteSpace(state) ? name : $"{name}, {state.Trim()}";
        var url = $"{GeocodingUrl}?name={Uri.EscapeDataString(query)}&count={GeocodingCount}&language=pt&format=json";
        if (!string.IsNullOrWhiteSpace(countryCode))
        {
            url += $"&countryCode={Uri.EscapeDataString(countryCode.Trim().ToUpperInvariant())}";
        }
        using var doc = await client.ReadJsonDocumentAsync(url);

        if (!doc.RootElement.TryGetProperty("results", out var results))
        {
            return $"No location found for '{name}'.";
        }

        // The API has no feature-code filter and does not document its ordering, so rank here:
        // populated places only (drops airports etc.), most populous first, seats winning ties.
        // GeoNames flags real municipalities as plain PPL too (and often lacks population),
        // so neither signal is trusted alone.
        var matches = results.EnumerateArray()
            .Where(r => GetString(r, "feature_code")?.StartsWith("PPL", StringComparison.Ordinal) == true)
            .Select(r => new Place(r, SeatCodes.Contains(GetString(r, "feature_code")!), GetPopulation(r)))
            .OrderByDescending(p => p.Population)
            .ThenByDescending(p => p.IsSeat)
            .ToList();

        if (matches.Count == 0)
        {
            return $"No location found for '{name}'.";
        }

        if (matches.Count == 1 || IsDominant(matches))
        {
            return FormatLocation(matches[0]);
        }

        // Genuinely ambiguous: only the best candidates are worth showing
        // (seats or places with known population, if there are several; otherwise everything).
        var notable = matches.Where(IsNotable).ToList();
        var candidates = (notable.Count > 1 ? notable : matches).Take(MaxCandidates).ToList();

        // Ask the user which city they meant (elicitation).
        // Plan B: if the client does not support elicitation, or the request fails,
        // fall through and return the candidates so the model can decide / ask.
        if (server.ClientCapabilities?.Elicitation is not null)
        {
            try
            {
                var chosen = await AskUserWhichCityAsync(server, name, candidates);
                if (chosen is not null)
                {
                    return FormatLocation(chosen);
                }
            }
            catch (Exception ex) when (ex is McpException or InvalidOperationException)
            {
                Console.Error.WriteLine($"Elicitation failed, returning candidates: {ex.Message}");
            }
        }

        var list = string.Join("\n---\n", candidates.Select(FormatLocation));
        return matches.Count > candidates.Count
            ? $"{list}\n---\n({matches.Count - candidates.Count} less relevant matches omitted; pass 'state' to narrow the search.)"
            : list;
    }

    private static bool IsNotable(Place p) => p.IsSeat || p.Population > 0;

    // The top result wins outright when it is notable and no other notable place competes with it
    // (e.g. São Paulo capital: 12M inhabitants vs. villages with no data). Competitors with unknown
    // population (a seat without data) can't be ruled out, so they keep the result ambiguous.
    private static bool IsDominant(List<Place> ranked)
    {
        var top = ranked[0];
        if (!IsNotable(top))
        {
            return false;
        }

        var competitors = ranked.Skip(1).Where(IsNotable).ToList();
        return competitors.Count == 0
            || (top.Population > 0 && competitors.All(c => c.Population > 0 && top.Population >= DominanceFactor * c.Population));
    }

    // Returns the chosen city, or null when the user declined/cancelled/answered invalidly (caller falls back to the list).
    private static async Task<Place?> AskUserWhichCityAsync(McpServer server, string name, List<Place> candidates)
    {
        var request = new ElicitRequestParams
        {
            Message = $"Encontrei {candidates.Count} cidades chamadas '{name}'. Qual delas você quer?",
            RequestedSchema = new ElicitRequestParams.RequestSchema
            {
                Properties =
                {
                    ["cidade"] = new ElicitRequestParams.TitledSingleSelectEnumSchema
                    {
                        Title = "Cidade",
                        OneOf = candidates.Select((p, i) => new ElicitRequestParams.EnumSchemaOption
                        {
                            Const = i.ToString(CultureInfo.InvariantCulture),
                            Title = DescribeCandidate(p)
                        }).ToList(),
                    }
                },
                Required = ["cidade"],
            },
        };

        var result = await server.ElicitAsync(request);

        if (result.IsAccepted
            && result.Content is not null
            && result.Content.TryGetValue("cidade", out var value)
            && int.TryParse(value.GetString(), CultureInfo.InvariantCulture, out var index)
            && index >= 0 && index < candidates.Count)
        {
            return candidates[index];
        }

        return null; // "decline", "cancel" or an invalid answer
    }

    // Municipality and population tell apart homonyms; coordinates are the last resort.
    private static string DescribeCandidate(Place p)
    {
        var r = p.Raw;
        var where = string.Join(", ", new[] { GetString(r, "admin2"), GetString(r, "admin1") }.Where(x => !string.IsNullOrEmpty(x)));
        var population = p.Population > 0 ? $", {p.Population.ToString("N0", CultureInfo.GetCultureInfo("pt-BR"))} hab." : "";
        return $"{GetString(r, "name")} - {where}{population} " +
               $"({r.GetProperty("latitude").GetDouble().ToString("0.00", CultureInfo.InvariantCulture)}, " +
               $"{r.GetProperty("longitude").GetDouble().ToString("0.00", CultureInfo.InvariantCulture)})";
    }

    private static string FormatLocation(Place p)
    {
        var r = p.Raw;
        var lines = new List<string>
        {
            $"{GetString(r, "name")} - {GetString(r, "admin1")}, {GetString(r, "country")}",
            $"Type: {(p.IsSeat ? "Municipality seat" : "Populated place (municipality, district, village or neighborhood)")}",
        };
        if (GetString(r, "admin2") is { Length: > 0 } municipality)
        {
            lines.Add($"Municipality: {municipality}");
        }
        if (p.Population > 0)
        {
            lines.Add($"Population: {p.Population.ToString("0", CultureInfo.InvariantCulture)}");
        }
        lines.Add($"Latitude: {r.GetProperty("latitude").GetDouble().ToString(CultureInfo.InvariantCulture)}");
        lines.Add($"Longitude: {r.GetProperty("longitude").GetDouble().ToString(CultureInfo.InvariantCulture)}");
        return string.Join("\n", lines);
    }

    private static double GetPopulation(JsonElement r) =>
        r.TryGetProperty("population", out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : 0;

    [McpServerTool, Description("Get the current weather conditions for a location.")]
    public static async Task<string> GetCurrentWeather(
        HttpClient client,
        [Description("Latitude of the location.")] double latitude,
        [Description("Longitude of the location.")] double longitude)
    {
        var url = $"{ForecastUrl}?latitude={Coord(latitude)}&longitude={Coord(longitude)}" +
                  "&current=temperature_2m,apparent_temperature,relative_humidity_2m,precipitation,weather_code,wind_speed_10m,wind_direction_10m" +
                  "&timezone=auto";
        using var doc = await client.ReadJsonDocumentAsync(url);
        var current = doc.RootElement.GetProperty("current");

        return $"""
                Time: {current.GetProperty("time").GetString()} ({doc.RootElement.GetProperty("timezone").GetString()})
                Condition: {DescribeWeatherCode(current.GetProperty("weather_code").GetInt32())}
                Temperature: {current.GetProperty("temperature_2m").GetDouble():0.#}°C (feels like {current.GetProperty("apparent_temperature").GetDouble():0.#}°C)
                Humidity: {current.GetProperty("relative_humidity_2m").GetDouble():0.#}%
                Precipitation: {current.GetProperty("precipitation").GetDouble():0.#} mm
                Wind: {current.GetProperty("wind_speed_10m").GetDouble():0.#} km/h from {current.GetProperty("wind_direction_10m").GetDouble():0}°
                """;
    }

    [McpServerTool, Description("Get the 7-day weather forecast for a location.")]
    public static async Task<string> GetForecast(
        HttpClient client,
        [Description("Latitude of the location.")] double latitude,
        [Description("Longitude of the location.")] double longitude)
    {
        var url = $"{ForecastUrl}?latitude={Coord(latitude)}&longitude={Coord(longitude)}" +
                  "&daily=weather_code,temperature_2m_max,temperature_2m_min,precipitation_sum,precipitation_probability_max,wind_speed_10m_max" +
                  "&forecast_days=7&timezone=auto";
        using var doc = await client.ReadJsonDocumentAsync(url);
        var daily = doc.RootElement.GetProperty("daily");

        var dates = daily.GetProperty("time").EnumerateArray().Select(e => e.GetString()).ToList();

        return string.Join("\n---\n", dates.Select((date, i) => $"""
                {date}
                Condition: {DescribeWeatherCode(daily.GetProperty("weather_code")[i].GetInt32())}
                Temperature: {Num(daily, "temperature_2m_min", i)}°C to {Num(daily, "temperature_2m_max", i)}°C
                Precipitation: {Num(daily, "precipitation_sum", i)} mm (chance up to {Num(daily, "precipitation_probability_max", i)}%)
                Max wind: {Num(daily, "wind_speed_10m_max", i)} km/h
                """));
    }

    private static string Coord(double value) => value.ToString(CultureInfo.InvariantCulture);

    private static string? GetString(JsonElement element, string property) =>
        element.TryGetProperty(property, out var value) ? value.GetString() : null;

    // Open-Meteo returns null for values it has no data for (e.g. precipitation probability).
    private static string Num(JsonElement daily, string property, int index)
    {
        var value = daily.GetProperty(property)[index];
        return value.ValueKind == JsonValueKind.Number
            ? value.GetDouble().ToString("0.#", CultureInfo.InvariantCulture)
            : "n/a";
    }

    // WMO weather interpretation codes used by Open-Meteo.
    private static string DescribeWeatherCode(int code) => code switch
    {
        0 => "Clear sky",
        1 => "Mainly clear",
        2 => "Partly cloudy",
        3 => "Overcast",
        45 or 48 => "Fog",
        51 or 53 or 55 => "Drizzle",
        56 or 57 => "Freezing drizzle",
        61 => "Light rain",
        63 => "Moderate rain",
        65 => "Heavy rain",
        66 or 67 => "Freezing rain",
        71 or 73 or 75 => "Snowfall",
        77 => "Snow grains",
        80 or 81 or 82 => "Rain showers",
        85 or 86 => "Snow showers",
        95 => "Thunderstorm",
        96 or 99 => "Thunderstorm with hail",
        _ => $"Unknown (code {code})"
    };
}
