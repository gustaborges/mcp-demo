using ModelContextProtocol.Server;
using System.ComponentModel;
using System.Globalization;

namespace QuickstartWeatherServer.Prompts;

[McpServerPromptType]
public static class WeatherPrompts
{
    [McpServerPrompt(Name = "devo-levar-guarda-chuva"),
     Description("Diz se vale a pena levar guarda-chuva em uma cidade brasileira, num formato de boletim.")]
    public static string DevoLevarGuardaChuva(
        [Description("Nome da cidade, ex.: 'Recife'.")] string cidade,
        [Description("Dia da consulta: 'hoje', 'amanhã' ou uma data AAAA-MM-DD. Padrão: hoje.")] string dia = "hoje")
    {
        // Built at prompts/get time, so the model always knows what "hoje" means.
        var hoje = DateTime.Now.ToString("yyyy-MM-dd (dddd)", new CultureInfo("pt-BR"));

        return $"""
            Hoje é {hoje}. O usuário quer saber se deve levar guarda-chuva em "{cidade}" para: {dia}.

            PASSOS
            1. Chame search_location para "{cidade}" (país BR). Se houver mais de uma cidade
               plausível, pergunte ao usuário qual ele quer antes de continuar.
            2. Chame get_forecast com as coordenadas e localize o dia pedido na lista.
            3. Decida o veredito pela probabilidade de chuva (P) e pelo volume previsto (V, em mm):
               - P < 20% e V < 1 mm      -> 🌞 "DEIXE EM CASA"
               - P 20-49% ou V 1-4 mm    -> 🌂 "NA MOCHILA, POR VIA DAS DÚVIDAS"
               - P 50-79% ou V 5-14 mm   -> ☂️ "LEVE COM VOCÊ"
               - P >= 80% ou V >= 15 mm  -> ⛈️ "LEVE E CALCE AS BOTAS"
               Se os critérios divergirem, vale o veredito mais severo.

            FORMATO DA RESPOSTA (siga exatamente, sem acrescentar seções e sem introdução):

            ☂️ BOLETIM DO GUARDA-CHUVA ☂️
            📍 <Cidade - UF> · 📅 <data por extenso>

            VEREDITO: <o veredito escolhido, em maiúsculas, com o emoji>

            Pluviômetro: [<10 blocos, usando █ para cheio e ░ para vazio, proporcionais à probabilidade de chuva>] <P>%
            Volume previsto: <V> mm · Vento máximo: <vento> km/h · Temperatura: <mín>°C a <máx>°C

            💬 Em uma frase: <justificativa curta e bem-humorada, ligando os números ao veredito>

            🔮 Amanhã: <um emoji do tempo e uma frase de até 8 palavras sobre o dia seguinte>

            — Seu serviço guarda-chuvista de plantão ☂️

            Responda em português do Brasil. Não invente números: use apenas os retornados pelas tools.
            """;
    }
}
