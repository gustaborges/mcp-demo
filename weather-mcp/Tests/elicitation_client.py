#!/usr/bin/env python3
"""Cliente MCP minimo para testar o elicitation do weather-mcp.

Sobe o servidor, chama search_location e, quando o servidor pergunta qual cidade
o usuario quer (elicitation/create), responde conforme os argumentos.

Uso:
  elicitation_client.py CIDADE [--action accept|decline|cancel] [--choice N] [--no-elicitation]
"""
import argparse
import json
import select
import subprocess
import sys

ap = argparse.ArgumentParser()
ap.add_argument("city")
ap.add_argument("--action", default="accept", choices=["accept", "decline", "cancel"])
ap.add_argument("--choice", type=int, default=0, help="indice da opcao escolhida (com --action accept)")
ap.add_argument("--no-elicitation", action="store_true", help="nao declara a capability (testa o plano B)")
ap.add_argument("--timeout", type=float, default=30)
args = ap.parse_args()

server = subprocess.Popen(
    ["dotnet", "run", "--no-build"],
    stdin=subprocess.PIPE, stdout=subprocess.PIPE, text=True, encoding="utf-8",
)


def send(msg):
    print(f"  cliente -> servidor: {json.dumps(msg, ensure_ascii=False)[:160]}")
    server.stdin.write(json.dumps(msg) + "\n")
    server.stdin.flush()


def read():
    ready, _, _ = select.select([server.stdout], [], [], args.timeout)
    if not ready:
        sys.exit("timeout esperando o servidor")
    line = server.stdout.readline()
    if not line:
        sys.exit("servidor encerrou")
    msg = json.loads(line)
    print(f"  servidor -> cliente: {json.dumps(msg, ensure_ascii=False)[:160]}")
    return msg


capabilities = {} if args.no_elicitation else {"elicitation": {"form": {}}}
print(f"== capabilities declaradas: {capabilities or '(nenhuma)'}")

send({"jsonrpc": "2.0", "id": 1, "method": "initialize", "params": {
    "protocolVersion": "2025-06-18", "capabilities": capabilities,
    "clientInfo": {"name": "elicitation-client", "version": "1"}}})
while read().get("id") != 1:
    pass
send({"jsonrpc": "2.0", "method": "notifications/initialized"})
send({"jsonrpc": "2.0", "id": 2, "method": "tools/call", "params": {
    "name": "search_location", "arguments": {"name": args.city}}})

while True:
    msg = read()
    if msg.get("method") == "elicitation/create":
        params = msg["params"]
        options = params["requestedSchema"]["properties"]["cidade"]["oneOf"]
        print("\n== O SERVIDOR PERGUNTOU AO USUARIO:")
        print(f"   {params['message']}")
        for i, opt in enumerate(options):
            print(f"   [{i}] {opt['title']}")
        if args.action == "accept":
            choice = options[args.choice]["const"]
            print(f"== usuario escolheu [{args.choice}] ({options[args.choice]['title']})\n")
            result = {"action": "accept", "content": {"cidade": choice}}
        else:
            print(f"== usuario respondeu: {args.action}\n")
            result = {"action": args.action}
        send({"jsonrpc": "2.0", "id": msg["id"], "result": result})
    elif msg.get("id") == 2:
        print("\n== RESULTADO FINAL DA TOOL:")
        for part in msg["result"]["content"]:
            print(part["text"])
        break

server.stdin.close()
server.wait(timeout=10)
