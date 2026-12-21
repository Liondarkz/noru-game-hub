<p align="center"><img src="docs/images/abertura.svg" width="860" alt="Abertura animada do NORU"></p>

# NORU GAME HUB

**Português** · [English](README.en.md)

Todos os seus jogos, emuladores e a sua TV em um só lugar, no Windows 10 e 11.

## Como é o programa
![Tela inicial](docs/images/inicio.jpg)

<table>
<tr><td width="50%"><img src="docs/images/biblioteca.jpg" alt="Biblioteca"><br><sub>Biblioteca</sub></td><td width="50%"><img src="docs/images/jogo.jpg" alt="Página do jogo"><br><sub>Página do jogo</sub></td></tr>
<tr><td width="50%"><img src="docs/images/big-picture.jpg" alt="Big Picture, para controle e TV"><br><sub>Big Picture, para controle e TV</sub></td><td width="50%"><img src="docs/images/emuladores.jpg" alt="Emuladores"><br><sub>Emuladores</sub></td></tr>
</table>

## O que ele faz
- **Biblioteca única:** encontra os jogos instalados de Steam, Epic, GOG, Ubisoft, EA, Battle.net, Xbox, Riot e Rockstar. Jogos da Steam entram sozinhos ao terminar de instalar.
- **Jogar com um clique:** abre pelo launcher oficial de cada jogo e conta o tempo jogado.
- **Capas e informações:** baixa capas automaticamente (Steam e, se você quiser, SteamGridDB com a sua chave gratuita).
- **Emuladores:** organiza ROMs e abre no PCSX2, Cemu, Snes9x, bsnes ou RetroArch que você já tem.
- **Big Picture:** tela cheia para usar com controle na TV (F11).
- **Jogar na TV:** ajuda a configurar o streaming com Sunshine e Moonlight.
- **Atualizações:** avisa quando sai uma versão nova e, com o instalador, atualiza com um clique.

## Como usar
1. Baixe e abra o NORU. Ele encontra seus jogos instalados sozinho.
2. Passe o mouse em uma capa e clique no botão redondo para jogar.
3. Aperte **F11** para usar com controle, em tela cheia.

**[Guia completo](docs/GUIA.md)**: instalação, biblioteca, capas, emuladores, controle, TV, backup e problemas comuns.

## Baixar
Pegue a versão mais nova em [**Releases**](https://github.com/Liondarkz/noru-game-hub/releases/latest):

- **portatil.zip** — extraia a pasta e abra `NoruGameHub.exe`. Os dados ficam na pasta `Data`, ao lado.
- **instalador.exe** (mais simples) — instala para o seu usuário, sem pedir administrador. Os dados ficam em `%LOCALAPPDATA%\NORU`.

Não precisa instalar o .NET. Requer Windows 10 (2004) ou mais novo, 64 bits.

> **Aviso do Windows:** o NORU ainda não tem assinatura digital, então o SmartScreen pode mostrar "O Windows protegeu o computador". Se você baixou daqui, clique em **Mais informações → Executar assim mesmo**. O arquivo `SHA256SUMS.txt` de cada versão permite conferir o download.

## Bom saber
- Versão inicial (0.x): pode ter erros. Conte o que aconteceu em **Issues**. O log fica na pasta `logs` dos dados; confira se não há nada pessoal antes de anexar.
- O NORU só lê as pastas dos jogos: não apaga, move nem altera nada nelas, e não contorna DRM.
- Não vem com jogos, ROMs, BIOS, emuladores, Sunshine nem Moonlight.
- Testado de verdade com Steam, Riot, Xbox e PCSX2. As outras lojas, os outros emuladores e o streaming em TVs diferentes ainda precisam de mais testes.
- NORU não é afiliado a nenhuma das lojas ou programas citados. As marcas são dos seus donos.

## Para desenvolvedores
C# · .NET 10 · WPF · SQLite (EF Core). Requer o SDK do .NET 10.

```powershell
./scripts/run.ps1 -Sandbox   # abre com uma pasta de dados temporária
./scripts/test.ps1           # compila e roda todos os testes
./scripts/publish.ps1        # gera a versão portátil em artifacts/release
```

Veja [arquitetura](docs/ARCHITECTURE.md), [decisões](docs/DECISIONS.md) e [mudanças](docs/CHANGELOG.md).

## Licença
[GPL-3.0](LICENSE): você pode usar, estudar, mudar e compartilhar. Quem distribuir uma versão modificada precisa manter o código aberto sob a mesma licença.
