# weather-mcp

A small [Model Context Protocol](https://modelcontextprotocol.io) server in C# that gives Claude Code weather abilities. It uses the free [Open-Meteo](https://open-meteo.com) APIs, so it needs no API key. It runs locally over stdio.

It shows four MCP features in one project:

| MCP feature | What this server exposes |
|---|---|
| **Tools** | `search_location`, `get_current_weather`, `get_forecast` |
| **Resources** | `clima://capitais` (static) and `clima://previsao/{latitude}/{longitude}` (template) |
| **Prompts** | `devo-levar-guarda-chuva`, a "should I take an umbrella?" bulletin |
| **Elicitation** | The server asks you to pick a city when a name is ambiguous (for example "Santa Cruz") |

## Requirements

- [.NET 10 SDK](https://dotnet.microsoft.com/download) (`net10.0`)
- [Claude Code](https://claude.com/claude-code)
- Internet access, because the server calls Open-Meteo
- `make` and `python3`, only for the local test targets

## Setup with Claude Code

### 1. Build

```bash
dotnet build
```

### 2. Register the server

From any directory, point Claude Code at the project (use an absolute path):

```bash
claude mcp add weather -- dotnet run --project /absolute/path/to/weather-mcp/weather-mcp.csproj --no-build
```

`--no-build` keeps `dotnet run` from writing build output to stdout. stdout is the MCP channel, so any extra output there breaks the protocol. Run `dotnet build` again after you change the code.

By default this registers the server for the current project only (local scope). Add `--scope user` to make it available everywhere. Add `--scope project` to write it to a shared `.mcp.json`.

### 3. Verify

```bash
claude mcp list
# weather: dotnet run --project ... - ✔ Connected
```

Inside Claude Code, `/mcp` also lists the server and everything it exposes. Restart Claude Code, or reconnect from `/mcp`, after you rebuild.

### Unregister

```bash
claude mcp remove weather
```

If the server was registered in more than one scope, name the one to remove: `claude mcp remove weather --scope local` (or `user` / `project`). Run `claude mcp list` to confirm it's gone. In a session that's already open, reconnect from `/mcp` or restart Claude Code so the tools disappear.

## Capabilities and how to try them

Type these directly into Claude Code.

### Tools

Claude decides when to call these. Ask in natural language.

| Tool | What it does | Prompt to test it |
|---|---|---|
| `search_location` | Finds a city's coordinates. Defaults to Brazil (`countryCode=BR`) and takes an optional `state` to disambiguate. | `Use the weather tool to find the coordinates of Curitiba.` |
| `get_current_weather` | Temperature, feels-like, humidity, precipitation, wind, and the condition for a lat/lon. | `What's the weather right now in Recife?` |
| `get_forecast` | 7-day forecast: condition, min/max temperature, rain volume and chance, max wind. | `Give me the 7-day forecast for Porto Alegre.` |

A name-only request such as "weather in Recife" makes Claude chain `search_location` and then `get_current_weather`. You'll see each call in the transcript.

To test with `state`: `Find Santa Cruz in Rio Grande do Norte.`

### Elicitation (the server asks you a question)

If a city name has several plausible matches, `search_location` doesn't guess. It sends an interactive question through Claude Code with a list of candidates (municipality, state, population, coordinates).

```text
What's the weather in Santa Cruz?
```

- **Pick an option:** the tool continues with that city.
- **Decline or cancel:** the server falls back to returning the candidate list, and Claude can ask you in chat.
- **Clients without elicitation support:** the same fallback applies (see `make test-sem-elicitation` below).

Unambiguous names such as "São Paulo" or "Curitiba" are resolved directly, with no question.

### Resources

Resources are context you attach yourself, instead of waiting for Claude to call a tool.

| URI | Content | How to test |
|---|---|---|
| `clima://capitais` | A table of the 27 Brazilian state capitals with latitude and longitude. | Type `@` in Claude Code, pick `weather:capitais-brasil` from the list, then ask: `Which capitals are in the northeast? What's the weather in the one furthest south?` |
| `clima://previsao/{latitude}/{longitude}` | The 7-day forecast as a readable resource (a resource template). | `Read the resource clima://previsao/-25.43/-49.27 and summarize it.` |

Whether a resource template shows up in the `@` menu depends on the client version. If it doesn't, ask Claude to read the URI by name as above.

### Prompts (slash commands)

MCP prompts appear in Claude Code as `/mcp__<server>__<prompt>`.

```text
/mcp__weather__devo-levar-guarda-chuva Recife
/mcp__weather__devo-levar-guarda-chuva Curitiba amanhã
/mcp__weather__devo-levar-guarda-chuva Manaus 2026-12-01
```

Arguments:

- `cidade` is required.
- `dia` is optional and can be `hoje` (the default), `amanhã`, or a `AAAA-MM-DD` date.

The prompt instructs Claude to:

1. call `search_location` (asking you if the city is ambiguous),
2. call `get_forecast` and find the requested day,
3. pick a verdict from the rain probability and volume (🌞 *deixe em casa* → 🌂 *na mochila* → ☂️ *leve com você* → ⛈️ *leve e calce as botas*),
4. answer in a fixed "Boletim do Guarda-Chuva" format, in Brazilian Portuguese, using only numbers returned by the tools.

It exercises tools, elicitation and prompts together, so it's the best end-to-end check.

## Testing without Claude (local harness)

The `Makefile` talks to the server directly over JSON-RPC, with no AI involved. Output goes to `Tests/`.

```bash
make test                                      # initialize, tools/list, search + current + forecast for Curitiba -> Tests/output.txt
make test CITY="Recife" LAT=-8.05 LON=-34.88   # another city
make test-ambiguo                              # raw search_location for "Santa Cruz" (shows the candidate list)
make test-ambiguo AMBIGUA="Bom Jesus"

make test-elicitation                          # simulated client accepts the first option
make test-elicitation ESCOLHA=3                # ...picks the 4th option
make test-elicitation ACTION=decline           # ...declines the question
make test-sem-elicitation                      # client without the elicitation capability (fallback path)

make clean                                     # remove generated output files
```

`Tests/elicitation_client.py` is a minimal MCP client that starts the server, answers the server's `elicitation/create` request, and prints the exchange.

## Project layout

```text
Program.cs                    Host setup: stdio transport, auto-discovers tools/resources/prompts, shared HttpClient
Tools/WeatherTools.cs         The 3 tools + city ranking/disambiguation + elicitation
Resources/WeatherResources.cs Capitals table and forecast resource template
Prompts/WeatherPrompts.cs     "Devo levar guarda-chuva?" prompt
Extensions/HttpClientExtensions.cs  JSON GET helper
Makefile, Tests/              Local test harness
```

## How city search works

Open-Meteo's geocoder returns many homonyms (there are dozens of "Santa Cruz" in Brazil), so `search_location` ranks results itself:

1. Keep only populated places (`PPL*`), which drops airports and similar.
2. Sort by population, then by whether the place is a municipality seat or capital.
3. If the top result is clearly dominant (at least 10× the population of any competitor), return it directly.
4. Otherwise it's ambiguous. Ask the user through elicitation, and fall back to a candidate list if that isn't possible.

## Troubleshooting

- **Server shows ✘ in `claude mcp list`:** run `dotnet build` first. The registered command uses `--no-build`, so it needs existing binaries.
- **Changes don't show up:** rebuild, then reconnect with `/mcp` or restart Claude Code.
- **Garbled JSON or protocol errors:** don't write to stdout in server code. Use `Console.Error` for logs.
- **Remove the server:** see [Unregister](#unregister).
