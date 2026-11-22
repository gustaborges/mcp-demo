using ModelContextProtocol.Server;
using System.ComponentModel;
using System.Globalization;
using System.Text;
using QuickstartWeatherServer.Tools;

namespace QuickstartWeatherServer.Resources;

[McpServerResourceType]
public static class WeatherResources
{
    private static readonly (string Name, string Uf, double Lat, double Lon)[] Capitals =
    [
        ("Rio Branco", "AC", -9.97, -67.81), ("Maceió", "AL", -9.67, -35.74),
        ("Macapá", "AP", 0.03, -51.07), ("Manaus", "AM", -3.12, -60.02),
        ("Salvador", "BA", -12.97, -38.51), ("Fortaleza", "CE", -3.73, -38.52),
        ("Brasília", "DF", -15.79, -47.88), ("Vitória", "ES", -20.32, -40.34),
        ("Goiânia", "GO", -16.68, -49.25), ("São Luís", "MA", -2.53, -44.30),
        ("Cuiabá", "MT", -15.60, -56.10), ("Campo Grande", "MS", -20.47, -54.62),
        ("Belo Horizonte", "MG", -19.92, -43.94), ("Belém", "PA", -1.46, -48.50),
        ("João Pessoa", "PB", -7.12, -34.86), ("Curitiba", "PR", -25.43, -49.27),
        ("Recife", "PE", -8.05, -34.88), ("Teresina", "PI", -5.09, -42.80),
        ("Rio de Janeiro", "RJ", -22.91, -43.17), ("Natal", "RN", -5.79, -35.21),
        ("Porto Alegre", "RS", -30.03, -51.23), ("Porto Velho", "RO", -8.76, -63.90),
        ("Boa Vista", "RR", 2.82, -60.67), ("Florianópolis", "SC", -27.60, -48.55),
        ("São Paulo", "SP", -23.55, -46.63), ("Aracaju", "SE", -10.91, -37.07),
        ("Palmas", "TO", -10.18, -48.33),
    ];

    // Static resource: fixed content the user can attach to the conversation.
    [McpServerResource(UriTemplate = "clima://capitais", Name = "capitais-brasil", MimeType = "text/plain")]
    [Description("Brazilian state capitals with latitude/longitude, ready to use with get_forecast and get_current_weather.")]
    public static string Capitais()
    {
        var sb = new StringBuilder("Capital | UF | Latitude | Longitude\n");
        foreach (var (name, uf, lat, lon) in Capitals)
        {
            sb.AppendLine(string.Create(CultureInfo.InvariantCulture, $"{name} | {uf} | {lat} | {lon}"));
        }
        return sb.ToString();
    }

    // Resource template: the URI carries parameters, the content is generated on read.
    [McpServerResource(UriTemplate = "clima://previsao/{latitude}/{longitude}", Name = "previsao-por-coordenada", MimeType = "text/plain")]
    [Description("7-day forecast for the given coordinates, exposed as a readable resource.")]
    public static Task<string> PrevisaoPorCoordenada(HttpClient client, string latitude, string longitude) =>
        WeatherTools.GetForecast(
            client,
            double.Parse(latitude, CultureInfo.InvariantCulture),
            double.Parse(longitude, CultureInfo.InvariantCulture));
}
