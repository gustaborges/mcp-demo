# Testa o weather-mcp localmente (sem IA) e grava as respostas em um arquivo.
#
# Uso:
#   make test                              # usa os valores padrao (Curitiba)
#   make test CITY="Recife" LAT=-8.05 LON=-34.88
#   make test OUTPUT=resultado.txt
#   make test-ambiguo                      # cidade com varios homonimos
#   make test-ambiguo AMBIGUA="Bom Jesus"
#   make test-elicitation                  # cliente simulado ESCOLHE uma cidade
#   make test-elicitation ACTION=decline   # cliente simulado recusa
#   make test-elicitation ESCOLHA=3        # escolhe a 4a opcao
#   make test-sem-elicitation              # cliente sem a capability (plano B)

CITY   ?= Curitiba
LAT    ?= -25.43
LON    ?= -49.27
OUTPUT ?= Tests/output.txt
WAIT   ?= 6
AMBIGUA ?= Santa Cruz
OUTPUT_AMBIGUO ?= Tests/ambiguo.txt
ACTION ?= accept
ESCOLHA ?= 0

.PHONY: build test test-ambiguo test-elicitation test-sem-elicitation clean

build:
	dotnet build

test: build
	@( \
	  echo '{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2024-11-05","capabilities":{},"clientInfo":{"name":"make","version":"1"}}}'; \
	  echo '{"jsonrpc":"2.0","method":"notifications/initialized"}'; \
	  echo '{"jsonrpc":"2.0","id":2,"method":"tools/list"}'; \
	  echo '{"jsonrpc":"2.0","id":3,"method":"tools/call","params":{"name":"search_location","arguments":{"name":"$(CITY)"}}}'; \
	  echo '{"jsonrpc":"2.0","id":4,"method":"tools/call","params":{"name":"get_current_weather","arguments":{"latitude":$(LAT),"longitude":$(LON)}}}'; \
	  echo '{"jsonrpc":"2.0","id":5,"method":"tools/call","params":{"name":"get_forecast","arguments":{"latitude":$(LAT),"longitude":$(LON)}}}'; \
	  sleep $(WAIT); \
	) | dotnet run --no-build > $(OUTPUT)
	@echo "Respostas gravadas em $(OUTPUT)"

# Busca uma cidade com varios homonimos para ver o que o servidor devolve
# quando nao ha como decidir sozinho qual o usuario quis dizer.
test-ambiguo: build
	@( \
	  echo '{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2024-11-05","capabilities":{},"clientInfo":{"name":"make","version":"1"}}}'; \
	  echo '{"jsonrpc":"2.0","method":"notifications/initialized"}'; \
	  echo '{"jsonrpc":"2.0","id":2,"method":"tools/call","params":{"name":"search_location","arguments":{"name":"$(AMBIGUA)"}}}'; \
	  sleep $(WAIT); \
	) | dotnet run --no-build > $(OUTPUT_AMBIGUO)
	@echo "Busca por '$(AMBIGUA)' gravada em $(OUTPUT_AMBIGUO)"
	@echo "--- Resposta da tool search_location ---"
	@grep '"id":2,' $(OUTPUT_AMBIGUO) | python3 -c "import sys,json; print(json.loads(sys.stdin.read())['result']['content'][0]['text'])"

# Cliente simulado que declara a capability de elicitation e responde a pergunta do servidor.
test-elicitation: build
	@python3 Tests/elicitation_client.py "$(AMBIGUA)" --action $(ACTION) --choice $(ESCOLHA)

# Mesmo teste, mas o cliente NAO declara elicitation: o servidor cai no plano B (lista completa).
test-sem-elicitation: build
	@python3 Tests/elicitation_client.py "$(AMBIGUA)" --no-elicitation

clean:
	rm -f $(OUTPUT) $(OUTPUT_AMBIGUO)
