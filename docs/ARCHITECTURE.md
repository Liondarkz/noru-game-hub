# NORU GAME HUB — Arquitetura

Versão do documento: 0.1 (Fase 0 — proposta para aprovação)

## 1. Visão geral

Aplicativo desktop nativo WPF sobre **.NET 10 (LTS, suporte até nov/2028)**, padrão **MVVM**, persistência em **SQLite via EF Core** com migrações, logs estruturados com **Serilog**, composição por **Microsoft.Extensions.Hosting** (DI, configuração, serviços em segundo plano).

TFM de todos os projetos que tocam o Windows: `net10.0-windows10.0.19041.0` (necessário para `Windows.Management.Deployment` — jogos Xbox/Store — e `Windows.Gaming.Input` — controles). Projetos puros (Core) usam `net10.0`.

```
                        ┌──────────────────────────┐
                        │        Noru.App          │  WPF host, composição (DI), shell,
                        │  (exe, composition root) │  navegação, views da biblioteca
                        └────────────┬─────────────┘
                                     │
          ┌──────────────┬───────────┼────────────┬──────────────┬──────────────┐
          ▼              ▼           ▼            ▼              ▼              ▼
   Noru.BigPicture  Noru.GameScanner Noru.Launcher Noru.Emulators Noru.Metadata Noru.Streaming
   (views TV +      (providers por   (estratégias  (perfis de     (SteamGridDB,  (Sunshine API,
    input controle)  plataforma)      de launch,    emuladores,    Steam Store,   diagnóstico de
                                      tracker de    ROMs)          cache imagens) rede, perfis TV)
                                      processos)
          └──────────────┴───────────┬┴────────────┴──────────────┴──────────────┘
                                     ▼
                  Noru.Settings  ──► Noru.Infrastructure (logs, HTTP, caminhos, DPAPI,
                                     │                    processos, sistema de arquivos)
                                     ▼
                              Noru.Database (EF Core DbContext, migrações, repositórios)
                                     ▼
                              Noru.Core (entidades, enums, interfaces, regras de domínio —
                                         sem dependência de UI, banco ou Windows)
```

Regra de dependência: setas só apontam para baixo. Módulos de funcionalidade não se referenciam entre si; conversam por interfaces definidas em `Noru.Core` e resolvidas no composition root (`Noru.App`). Isso permite testar cada módulo isoladamente.

## 2. Estrutura de pastas

Mantida a estrutura sugerida, com um ajuste: `Noru.Settings` fica como projeto próprio (serviço de configurações + segredos), mas as *telas* de configurações ficam em `Noru.App`. `Noru.BigPicture` é uma biblioteca WPF com suas próprias views, reutilizando os ViewModels de domínio.

```
NORU-GAME-HUB/
├── src/
│   ├── Noru.App/               WPF exe: App.xaml, Shell, Views/, ViewModels/, Themes/, Converters/
│   ├── Noru.Core/              Domain/ (entidades), Abstractions/ (interfaces), Enums, Results
│   ├── Noru.Infrastructure/    Logging, Http, Paths (AppData/portable), Security (DPAPI),
│   │                           Processes (ProcessInspector), FileSystem (PE validation)
│   ├── Noru.Database/          NoruDbContext, Configurations/, Migrations/, Repositories/,
│   │                           Backup/ (backup, validação, restauração)
│   ├── Noru.GameScanner/       Providers/Steam, Epic, Gog, Ubisoft, Ea, BattleNet, Xbox, Riot,
│   │                           Rockstar, Manual; ExecutableValidator; Deduplication; ScanEngine
│   ├── Noru.Launcher/          Strategies/ (por plataforma), GameSessionTracker, PlaytimeRecorder
│   ├── Noru.Emulators/         Profiles/ (JSON embutidos), ArgumentBuilder, RomScanner, Consoles seed
│   ├── Noru.Metadata/          SteamGridDb/, SteamStore/, LibretroThumbnails/, ImageCache, Matcher
│   ├── Noru.Streaming/         Sunshine/ (detector, API client, log parser, app sync),
│   │                           Network/ (diagnóstico), Devices/ (compatibilidade TV), Profiles/
│   ├── Noru.BigPicture/        Views TV, FocusNavigation, Input/ (Windows.Gaming.Input + XInput)
│   └── Noru.Settings/          SettingsService, SecretStore, modelos de configuração tipados
├── tests/
│   ├── Noru.UnitTests/         parsers (VDF/ACF/Epic/Riot), validador de EXE, ArgumentBuilder,
│   │                           dedupe, regras de bitrate/codec
│   ├── Noru.IntegrationTests/  banco SQLite temporário, migrações, backup/restore, scanner
│   │                           contra fixtures em disco, cliente Sunshine contra servidor fake
│   └── Noru.UI.Tests/          FlaUI (UIA3): smoke test de inicialização e navegação
├── docs/                       documentação de projeto (ver PROJECT_MASTER.md)
├── assets/                     ícones, logo, fontes licenciadas, arte padrão
├── scripts/                    build.ps1, test.ps1, publish.ps1, backup-dev.ps1
├── installer/                  configuração do instalador (Fase 9)
├── README.md
├── AGENTS.md
├── Directory.Build.props       versões, nullable, warnings-as-errors, analyzers
├── Directory.Packages.props    Central Package Management (versões fixadas num só lugar)
├── global.json                 fixa a versão do SDK
└── NORU.sln (ou NORU.slnx)
```

## 3. Dependências propostas

Versões exatas serão fixadas na Fase 1 em `Directory.Packages.props`, após instalar o SDK e consultar o NuGet (não invento números de versão aqui).

| Pacote | Uso | Licença |
|---|---|---|
| CommunityToolkit.Mvvm | ObservableObject, RelayCommand, source generators | MIT |
| Microsoft.Extensions.Hosting | DI, configuração, IHostedService (varredura agendada, backup) | MIT |
| Microsoft.EntityFrameworkCore.Sqlite (+ .Design, ferramenta local `dotnet-ef`) | ORM e migrações | MIT |
| Serilog (+ Extensions.Hosting, Sinks.File, Formatting.Compact) | logs estruturados em JSON com rotação | Apache-2.0 |
| Microsoft.Extensions.Http.Resilience | retry/timeout/rate-limit para APIs (SteamGridDB, Steam) | MIT |
| ValveKeyValue | leitura de `libraryfolders.vdf` / `appmanifest_*.acf` (Steam) | MIT |
| VirtualizingWrapPanel | grade de capas virtualizada (milhares de jogos sem travar) | MIT |
| System.Security.Cryptography.ProtectedData | DPAPI para chaves de API e credenciais do Sunshine | MIT |
| YamlDotNet | leitura dos `product_settings.yaml` da Riot | MIT |
| xunit.v3, Shouldly, NSubstitute | testes | Apache/BSD |
| FlaUI.UIA3 | testes de UI | MIT |
| Velopack (Fase 9) | instalador, atualização, versão portátil | MIT |

APIs do Windows usadas sem pacote extra (via TFM Windows): `Windows.Management.Deployment.PackageManager` (Xbox/Store), `Windows.Gaming.Input` (controles; XInput como fallback por P/Invoke), `System.Net.NetworkInformation` (adaptadores, ping).

Nada de bibliotecas de UI de terceiros pesadas: o tema visual é próprio (ResourceDictionaries), garantindo identidade e leveza.

## 4. Dados do aplicativo

| Modo | Local |
|---|---|
| Instalado | `%LOCALAPPDATA%\NORU\` → `noru.db`, `cache\images\`, `logs\`, `backups\` |
| Portátil | arquivo `portable.flag` ao lado do exe → tudo em `.\Data\` |

A pasta de dados nunca fica dentro da pasta do programa instalado, para sobreviver a atualizações e desinstalação (o desinstalador pergunta se deve manter os dados).

## 5. Banco de dados (SQLite + EF Core)

Configuração: modo WAL, `foreign_keys=ON`, índices nas colunas de busca/ordenação, migrações aplicadas na inicialização **somente após backup automático** do arquivo `noru.db` quando houver migração pendente.

### 5.1 Tabelas

| Tabela | Campos principais | Observações |
|---|---|---|
| **Platforms** | Id, Key (`steam`, `epic`, `gog`, `ubisoft`, `ea`, `battlenet`, `xbox`, `riot`, `rockstar`, `manual`, `emulated`), Name, Kind | seed via migração |
| **Games** | Id (GUID estável), Title, SortTitle, OriginalTitle, Description, Developer, Publisher, ReleaseDate, IsFavorite, IsHidden, InstallState, PlaytimeSeconds, PlayCount, LastPlayedAt, AddedAt, UpdatedAt, ConsoleId?, MetadataLocked, SteamGridDbId? | entidade lógica do jogo, independente de onde está instalado |
| **GameInstallations** | Id, GameId, PlatformId, ExternalId (AppId Steam, AppName Epic, AUMID Xbox, id Ubisoft…), InstallPath, ExecutablePath, WorkingDirectory, Arguments, RunAsAdmin, LaunchUri, Status (Present/Missing/Moved/Unconfirmed), Confidence, FirstSeenAt, LastSeenAt, LastScanRunId | índice único (PlatformId, ExternalId). Um jogo pode ter várias instalações (ex.: Steam e Epic) |
| **Genres / GameGenres** | Id, Name / GameId, GenreId | N:N |
| **GameImages** | Id, GameId, Kind (Cover/Banner/Background/Logo/Icon), Source (SteamGridDB/SteamCDN/Libretro/User), SourceUrl, LocalPath, Sha256, Width, Height, IsSelected, FetchedAt | evita download repetido (URL + hash) |
| **PlaySessions** | Id, GameId, InstallationId, StartedAt, EndedAt, DurationSeconds, Mode (Local/TV), EndReason (Exited/NotDetected/AppClosed) | base para tempo de jogo e histórico |
| **LibraryFolders** | Id, Path, Kind (PcGames/Roms), Recursive, Enabled | locais escolhidos pelo usuário |
| **ScanRuns** | Id, Trigger (Manual/Scheduled/Startup), StartedAt, FinishedAt, Status, Found, Added, Updated, Moved, Missing, Errors | histórico de varreduras |
| **ScanRunItems** | Id, ScanRunId, InstallationId?, Action (Added/Updated/Moved/Missing/NeedsConfirmation/Error), Detail | relatório detalhado por varredura |
| **Consoles** | Id, Key, Manufacturer, Name, DefaultExtensions | seed com as categorias da spec |
| **Emulators** | Id, Name, ExecutablePath, ProfileKey, Version?, Notes | emulador instalado pelo usuário |
| **EmulatorConsoleConfigs** | Id, EmulatorId, ConsoleId, ArgumentsTemplate, Extensions, RomDirectories, BiosPath?, IsDefault | vários emuladores por console; um padrão |
| **Roms** | Id, GameId, ConsoleId, FilePath, FileSize, Crc32?, EmulatorConfigOverrideId? | só referência ao arquivo; nunca apaga/move a ROM |
| **ControllerMappings** | Id, DeviceId, Scope (BigPicture/Emulator), MappingJson | |
| **StreamingDevices** | Id, Name, Manufacturer, Model, Os, OsVersion, IpAddress, MaxWidth, MaxHeight, SupportedFps, H264, Hevc, Av1, MoonlightClient, ControllerType, EthernetMbps, CompatibilityStatus, LastCheckedAt | assistente de compatibilidade |
| **StreamingProfiles** | Id, Name, Width, Height, Fps, BitrateKbps, MinBitrateKbps, MaxBitrateKbps, CodecPreference, FallbackCodec, Encoder, AudioChannels, IsDefault | seed: "NORU TV — LOW LATENCY 1080P60" |
| **SunshineAppLinks** | GameId, SunshineAppName, SyncedAt, LastSyncHash | rastreia o que o NORU cadastrou no Sunshine |
| **Settings** | Key, ValueJson, UpdatedAt | configurações tipadas serializadas |
| **Secrets** | Key, ProtectedValue (DPAPI, escopo do usuário) | API key SteamGridDB, credenciais Sunshine. Nunca logado |
| **DiagnosticEvents** | Id, Timestamp, Level, Category, Message, GameId?, DataJson | eventos relevantes consultáveis na UI |

Sobre "Logs" no banco: o fluxo completo de logs vai para **arquivos JSON rotativos** (Serilog), que é o padrão robusto e não incha o banco; somente eventos de diagnóstico relevantes (falhas de scan, launch, metadados, streaming) vão para `DiagnosticEvents`, para exibição e filtragem no painel. Exportação de diagnóstico = zip dos logs + eventos + info de ambiente (com segredos removidos).

### 5.2 Backup
- Manual e automático (configurável), usando a API de backup online do SQLite (cópia consistente com o app aberto).
- Formato: `.noru-backup` = zip com `noru.db`, `manifest.json` (versão do app, versão da migração, hash) e, opcionalmente, o cache de imagens selecionadas manualmente.
- Restauração: abre o backup em pasta temporária, verifica hash, `PRAGMA integrity_check`, compatibilidade de migração; só então faz backup do banco atual e substitui.
- Exportação/importação da biblioteca em JSON (sem segredos).

## 6. Descoberta de jogos (Noru.GameScanner)

Interface (implementada na Fase 2): `IGameLibraryProvider { PlatformKey; ScanAsync(ScanRequest, ct) → ProviderScanResult(LauncherDetected, Complete, Games, Notes) }`. `Complete = false` (disco desconectado, falha de leitura, exceção) impede que os jogos daquela plataforma sejam marcados como não encontrados. O `ScanEngine` executa os providers em paralelo, reconcilia com o banco e grava `ScanRun` + itens. **Nenhum provider escreve em arquivos de outros launchers.**

| Plataforma | Detecção (somente leitura) | Identificador externo |
|---|---|---|
| Steam | `HKCU\Software\Valve\Steam\SteamPath` → `steamapps\libraryfolders.vdf` (todas as bibliotecas, todos os discos) → `appmanifest_*.acf` (appid, name, installdir, StateFlags). Ignora ferramentas/redistribuíveis (ex.: Steamworks Common Redistributables) e instalações incompletas. | AppId |
| Epic | `C:\ProgramData\Epic\EpicGamesLauncher\Data\Manifests\*.item` (JSON: DisplayName, AppName, CatalogNamespace, CatalogItemId, InstallLocation, LaunchExecutable, bIsIncompleteInstall); cruzado com `LauncherInstalled.dat`. Tolera pasta ausente (caso desta máquina hoje). | AppName |
| GOG | `HKLM\SOFTWARE\WOW6432Node\GOG.com\Games\{id}` (gameName, path, exe) | gameID |
| Ubisoft | `HKLM\SOFTWARE\WOW6432Node\Ubisoft\Launcher\Installs\{id}\InstallDir` + nome via chave de desinstalação `Uplay Install {id}` | id Ubisoft |
| EA App | chaves de desinstalação do publisher Electronic Arts + manifestos do EA Desktop quando presentes | *best-effort*; validação depende de jogos instalados |
| Battle.net | chaves de desinstalação do publisher Blizzard + `Battle.net.config`/product db quando legíveis | código do produto |
| Xbox / Store | `PackageManager.FindPackagesForUser("")` filtrado por pacotes de jogo (presença de `MicrosoftGame.config`, pastas `XboxGames` em todos os discos). Exclui apps comuns. | AUMID (`PackageFamilyName!AppId`) |
| Riot | `C:\ProgramData\Riot Games\RiotClientInstalls.json` + `Metadata\{produto}.{patchline}\*.product_settings.yaml` | produto + patchline |
| Rockstar | `HKLM\SOFTWARE\WOW6432Node\Rockstar Games\{jogo}\InstallFolder` | chave do jogo |
| Manual / pastas do usuário | só nas pastas escolhidas em `LibraryFolders`, nunca o disco inteiro | hash do caminho normalizado + fingerprint do EXE |

**Validação de executáveis** (`ExecutableValidator`): cabeçalho PE válido, subsistema GUI, exclusão por padrões (`unins*`, `setup`, `vcredist`, `dxsetup`, `UnityCrashHandler*`, `CrashReport*`, `*Launcher*Helper*`, `EasyAntiCheat_Setup` etc.), pontuação por similaridade com o nome da pasta, `FileVersionInfo` (ProductName/CompanyName), tamanho. Abaixo do limiar de confiança → status `Unconfirmed` e pedido de confirmação ao usuário.

**Reconciliação**: chave de identidade = (plataforma, ExternalId). Mesma chave com caminho diferente → `Moved` (atualiza caminho, registra no relatório). Chave não encontrada numa varredura completa da plataforma → `Missing` (não apaga nada; o registro continua com tempo de jogo e capas). Duplicatas entre plataformas (mesmo título normalizado) → *sugestão* de agrupar instalações num mesmo `Game`; agrupamento automático só com evidência forte.

**Atualização incremental** (como implementado): cada varredura relê as fontes (barato: ~0,3 s nesta máquina) e aplica ao banco **somente as diferenças** (novo, atualizado, movido, não encontrado, reencontrado), registradas em `ScanRunItems`. Varreduras automáticas: ao iniciar e periódica opcional (verificação a cada 30 min), ambas respeitando o intervalo mínimo configurável (padrão 6 h); varreduras nunca se sobrepõem. Comparação por `LastWriteTime` e `FileSystemWatcher` ficaram fora (não necessários no volume atual; reavaliar se a varredura ficar lenta).

**Implementação (Fase 2)**: `Noru.GameScanner` contém `Common/` (VdfParser próprio, ExecutableValidator, leitor de registro somente-leitura, normalizadores), `Providers/` (Steam, Epic, GOG, Ubisoft, EA, Battle.net, Xbox, Riot, Rockstar, pastas do usuário), `Engine/` (ScanEngine + Reconciler) e `Library/LibraryManager` (adicionar EXE, corrigir caminho, ocultar, favoritar, confirmar, remover só o registro, pastas). Removidos pelo usuário vão para `IgnoredInstallations` e não voltam nas varreduras até "Restaurar jogos removidos". Mesma pasta vista por duas plataformas (ex.: Rockstar apontando para a pasta Steam) vira um único `Game` com duas instalações; mesmo título normalizado em pastas diferentes é apenas sinalizado como "possível duplicata".

## 7. Metadados e capas (Noru.Metadata)

| Fonte | Uso | Requisito |
|---|---|---|
| SteamGridDB API v2 | capas 600×900 (grids), banners, heroes (fundo), logos, ícones; busca por AppId Steam ou por nome | API key do usuário (guardada via DPAPI); respeitar limites e termos |
| Steam Store (`appdetails`) + CDN da Steam | descrição, desenvolvedora, publicadora, data, gêneros; arte oficial para jogos Steam | público, com limitação de taxa (fila + backoff) |
| libretro-thumbnails | capas de jogos de console por nome No-Intro/Redump | público |
| Usuário | seleção/substituição manual de qualquer arte e campo | — |

Cache em `cache\images\{gameId}\{kind}_{sha256-curto}.{ext}`; registro em `GameImages` com URL e hash → nunca baixa de novo o que já existe. Decodificação WPF no tamanho de exibição (`DecodePixelWidth`), carregamento assíncrono e virtualizado. Jogo sem arte → **arte padrão gerada em tempo real** (gradiente da identidade NORU + título tipografado + ícone da plataforma), nunca espaço vazio. Campos editados manualmente ficam travados (`MetadataLocked`) contra sobrescrita automática. Fontes adicionais (IGDB, ScreenScraper) ficam como extensão futura, pois exigem contas/OAuth do usuário.

**Implementado na Fase 3:**
- `Sources/SteamLocalArt` — lê (somente leitura) `Steam\appcache\librarycache\{appid}` incluindo as subpastas com hash dos apps novos; prefere variantes `_brazilian`. Ordem por tipo: capa `library_600x900` → CDN → `library_capsule` (300×450, último recurso); fundo `library_hero`; logo `logo`; banner `header`/`library_header`. Copiado para o cache do NORU — sem rede.
- `Sources/SteamStoreClient` — `appdetails` (idioma configurável, padrão `brazilian`; datas localizadas e HTML limpos; marcas invisíveis de direção removidas), `storesearch` e URLs previsíveis da CDN (`shared.steamstatic.com`; apps novos usam caminhos com hash e dão 404 — por isso o cache local vem primeiro). Intervalo mínimo de 1,5 s entre requisições à loja.
- `Sources/SteamGridDbClient` — grids/heroes/logos por AppId Steam ou id SGDB e busca. Chave só no cabeçalho `Authorization: Bearer`, lida do `ISecretStore` (DPAPI), nunca logada. Usado apenas se o usuário informou a chave.
- Identificação: jogos Steam usam o AppId da instalação; outros jogos são casados com o catálogo Steam **somente por título normalizado idêntico** (ex.: Minecraft Dungeons → 1672970); senão SGDB por título idêntico (com chave); senão arte padrão e "Corrigir identificação" manual.
- `Cache/ImageCache` — valida assinatura JPEG/PNG/WebP e limite de 15 MB, lê dimensões do cabeçalho, grava atomicamente (`.tmp` + move) em `{kind}_{sha16}.{ext}`. URLs já baixadas (mesma `SourceUrl`) e conteúdo idêntico (mesmo SHA-256) são reaproveitados.
- `Engine/MetadataService` — preenche só o que falta (ou substitui imagens automáticas quando a identidade é corrigida). Imagens escolhidas pelo usuário (`ImageSource.User`) e campos com `MetadataLocked` nunca são sobrescritos. Falha de rede sem nenhum resultado → `MetadataFetchedAt` fica nulo e o jogo é tentado de novo no próximo início; jogo sem fonte → marcado como buscado com status explicativo (não fica tentando a cada início).
- `Engine/DownloadManager` — fila em memória, um jogo por vez, sem duplicar pendentes; HTTP 429 → espera `Retry-After` e tenta até 3 vezes. A página Downloads mostra o estado real da sessão. Ao iniciar e após cada varredura entram na fila apenas jogos nunca buscados (se "Baixar automaticamente" estiver ligado).
- UI: capas nos tiles (decodificadas na largura exibida, `OnLoad`, congeladas; arte padrão por baixo), página do jogo com fundo hero, descrição, desenvolvedora/distribuidora/data/gêneros, "Buscar capas e informações", capa/fundo do computador, capas alternativas (SGDB), editar informações, corrigir identificação e "voltar a atualizar automaticamente".
- libretro-thumbnails fica para a Fase 5 (não há jogos emulados ainda).

## 8. Launcher universal (Noru.Launcher)

`IGameLaunchStrategy` por plataforma:

| Plataforma | Método de inicialização |
|---|---|
| Steam | `steam://rungameid/{appid}`; estado de execução via `HKCU\Software\Valve\Steam\Apps\{appid}\Running` |
| Epic | `com.epicgames.launcher://apps/{namespace}%3A{catalogItemId}%3A{appName}?action=launch&silent=true` |
| GOG | executável do jogo (DRM-free) ou comando suportado do Galaxy quando instalado |
| Ubisoft | `uplay://launch/{id}/0` |
| EA | URI/comando suportado pelo EA App (*best-effort*, validar com jogo real) |
| Battle.net | `Battle.net.exe --exec="launch {código}"` |
| Xbox/Store | ativação do AUMID via `IApplicationActivationManager` (mecanismo oficial do Windows) |
| Riot | `RiotClientServices.exe --launch-product={produto} --launch-patchline={patchline}` |
| Rockstar | executável de entrada do jogo (que passa pelo launcher oficial) |
| Manual | executável, argumentos, diretório de trabalho, "executar como administrador" (só se marcado pelo usuário, via `runas`) |

**GameSessionTracker**: não assume que o processo iniciado é o jogo. Após o launch, observa (polling leve, 2 s) processos cujo caminho de imagem está dentro da pasta de instalação (excluindo helpers conhecidos do launcher), mais sinais específicos (flag `Running` da Steam). A sessão termina após período de carência sem processo do jogo; se nada aparecer em tempo limite configurável, registra `NotDetected` em vez de inventar tempo de jogo. Antes de iniciar, verifica se o jogo já está rodando (impede duplicata) e oferece "voltar ao jogo". Fechar a janela do NORU ou sair do Big Picture **não encerra** jogos.

**Instância única**: mutex + named pipe. Uma segunda execução (`Noru.App.exe --launch {gameId} [--tv]`) repassa o pedido à instância aberta — usado pelo Sunshine.

Fora de escopo, por regra: contornar DRM, autenticação, anti-cheat ou licenciamento.

**Implementado na Fase 4:**
- `LaunchPlanner` — escolhe como iniciar a partir da instalação: `shell:AppsFolder\{AUMID}` → ativação oficial (`IApplicationActivationManager`); URI só de esquemas de launcher conhecidos (`steam`, `com.epicgames.launcher`, `uplay`, `goggalaxy`, `origin2`, `battlenet`) — qualquer outro (`file:`, `http:`…) é recusado; senão `.exe` com argumentos e pasta de trabalho (padrão: pasta do executável). Riot usa o `RiotClientServices.exe` detectado na Fase 2 com `--launch-product/--launch-patchline`.
- `Platform/WindowsProcesses` — `ProcessStartInfo` (elevação `runas` só se o usuário marcou; UAC negado vira mensagem "cancelada"), enumeração de processos com `QueryFullProcessImageNameW` (acesso limitado, sem privilégios), `RunningAppID` da Steam e "voltar ao jogo" (`ShowWindow`/`SetForegroundWindow`).
- `Sessions/GameProcessMatcher` — processo é do jogo se a imagem está dentro da pasta de instalação (comparação por segmento: `Stardew Valley Expanded` não casa com `Stardew Valley`), excluindo helpers (crash handlers, desinstaladores, redistribuíveis, `gamelaunchhelper` do Xbox). O PID iniciado só é confiável quando é um `.exe` dentro da pasta do jogo ou um app da Store sem pasta conhecida.
- `Sessions/GameSessionTracker` — `LaunchAsync` bloqueia duplicatas (sessão ativa ou jogo já aberto fora do NORU → "já está em execução"), grava `PlaySession` (`Running`), monitora a cada 2 s, conta tempo **da detecção até a última vez visto**, encerra após `ExitGraceSeconds` (15 s) sem o jogo, grava parcial a cada 30 s. Sem detecção em `StartTimeoutSeconds` (180 s) → `NotDetected`, 0 s. Ao fechar o NORU → `AppClosed` com o tempo até ali; o jogo continua aberto. No início do NORU, sessões órfãs (queda/energia) viram `AppClosed` com o último parcial.
- `Sessions/LaunchOptionsService` — argumentos, pasta de trabalho e administrador para instalações por executável; marca `UserEdited` (a varredura preserva).
- `LaunchCommand` — `--launch {gameId} [--tv]` na primeira instância ou repassado pela segunda (base para o Sunshine na Fase 6); `--tv` grava `PlayMode.Tv`.
- UI: "▶ Jogar" / "Iniciando…" / "Voltar ao jogo", tempo total, nº de sessões, última vez, histórico de sessões com o motivo do fim, "Opções de inicialização…", indicador "Jogando:/Iniciando:" no rodapé do menu; Início com "Continuar jogando" e tempo total atualizados ao fim de cada sessão.
- `LauncherSettings` (`launcher`): `StartTimeoutSeconds`/`ExitGraceSeconds` guardados nas configurações; ainda sem tela de edição (padrões 180 s/15 s).

## 9. Central de emuladores (Noru.Emulators)

- `Consoles` pré-cadastrados com todas as categorias da especificação (categoria ≠ garantia de compatibilidade).
- **Perfis de integração** em JSON (embutidos + personalizados pelo usuário): `{ key, displayName, exeHints, consoles, argumentsTemplate, extensions, notes, verified }`. Tokens: `{rom}`, `{romDir}`, `{romName}`, `{romNoExt}`, `{core}`, `{emuDir}`, `{bios}`.
- Perfis iniciais previstos (sintaxe a **confirmar com cada versão instalada** antes de marcar `verified=true`): RetroArch (`-L cores\{core}.dll "{rom}"`), Dolphin (`-b -e "{rom}"`), PCSX2 (`-batch -fullscreen -- "{rom}"`), DuckStation (`-batch -fullscreen "{rom}"`), PPSSPP, RPCS3 (`--no-gui "{rom}"`), Cemu (`-g "{rom}" -f`), xemu, Xenia, Flycast, MAME, melonDS, Azahar (3DS), Vita3K, emuladores de Switch compatíveis instalados pelo usuário.
- `ArgumentBuilder` usa `ProcessStartInfo.ArgumentList` quando o perfil permite (sem problemas de aspas) e valida que o arquivo existe e a extensão é aceita.
- `RomScanner` lê só os diretórios configurados, por extensão, trata `.cue/.bin`, `.m3u` multi-disco e arquivos compactados conforme o perfil aceitar.
- Metadados: nome a partir do arquivo (limpeza de tags No-Intro), capa via libretro-thumbnails / SteamGridDB, edição manual.
- **Nunca** baixar, distribuir ou embutir ROMs, BIOS ou chaves. Remover um registro nunca apaga o arquivo.

**Implementado na Fase 5:**
- `Profiles/EmulatorProfile` — perfis embutidos (sem JSON por enquanto): PCSX2 (`-batch -fullscreen -- {rom}`), Cemu (`-f -g {rom}`), Snes9x (`{rom}`), bsnes (`--fullscreen {rom}`), RetroArch (`-f -L {emuDir}\cores\{core}.dll {rom}`, núcleos SNES e PS2 procurados em `cores\`). Todos `Verified=false` até um teste com a versão instalada; a tela avisa.
- `Profiles/ArgumentTemplate` — valida (exige `{rom}`, aspas fechadas, só marcadores conhecidos), quebra o modelo em argumentos e substitui marcador por argumento; a linha de comando final é montada com as regras de `CommandLineToArgvW`, então caminhos com espaço, parênteses ou aspas chegam inteiros ao emulador.
- `Roms/RomScanner` — enumera só as pastas configuradas (profundidade 6, sem ocultos/sistema/links), por extensão; `.cue`/`.m3u` escondem as faixas/discos que referenciam; título pelo nome do arquivo sem tags (mantém "Disc N"); Wii U extraído (`<Jogo>\code\*.rpx`) usa a pasta do jogo.
- `Detection/EmulatorDetector` — pastas padrão (Program Files, AppData, LocalAppData\Programs, raiz do sistema), registro de desinstalação (HKLM/HKCU, só leitura) e pastas do usuário (profundidade 3); versão pelo `FileVersionInfo`.
- `EmulatorService` — cadastro (verifica cabeçalho `MZ`; executável desconhecido → lista de perfis), configurações por console (primeiro emulador vira padrão), pastas de ROMs (raiz de unidade recusada), varredura, escolha por jogo, remoção (promove outro padrão; nunca apaga arquivos). Uma ROM vira `Game` + `Rom` + `GameInstallation` na plataforma `emulated` com `ExternalId = rom:<caminho normalizado>`, `ExecutablePath`/`InstallPath`/`WorkingDirectory` do emulador e `Arguments` expandidos — o `GameSessionTracker` da Fase 4 inicia e mede sem código novo. A ressincronização reescreve isso ao trocar emulador/argumentos (exceto se o usuário editou as opções) e marca `Missing` se a ROM ou o emulador sumirem.
- Metadados: `LibretroThumbnails` monta a URL de `Named_Boxarts` nos repositórios oficiais `libretro-thumbnails` no GitHub (o servidor `thumbnails.libretro.com` respondeu com índice vazio em 2026-12-20); capa da libretro tem prioridade, SteamGridDB é reserva; ROMs não passam pelo casamento por nome com a Steam. Wii U não tem conjunto público.

## 10. NORU TV — Sunshine + Moonlight + AMD AMF

```
 Smart TV / dispositivo HDMI                         PC (Windows 11, RX 9060 XT)
┌──────────────────────┐   Ethernet / LAN   ┌──────────────────────────────────────────┐
│ Moonlight (cliente)  │◄──────────────────►│ Sunshine (serviço)  ── AMF (HEVC/H.264)   │
│  - decodifica vídeo  │  vídeo/áudio/input │   ▲ API REST https://localhost:47990      │
│  - envia controle    │                    │   │ (credenciais do usuário, DPAPI)       │
└──────────────────────┘                    │ NORU.Streaming                           │
                                            │   - detecta/valida Sunshine e encoder    │
                                            │   - sincroniza apps (jogos → Sunshine)   │
                                            │   - pareamento via PIN                   │
                                            │   - diagnóstico de rede + perfis         │
                                            └──────────────────────────────────────────┘
```

**Sunshine (PC)**
- Detecção: chave de desinstalação/registro, serviço do Windows, porta 47990/TCP e 47984–48010.
- Integração via API REST local do Sunshine (listar/criar apps, ler configuração, clientes pareados, enviar PIN). O usuário informa as credenciais do Web UI uma vez; ficam criptografadas com DPAPI. Certificado autoassinado aceito **somente** para `localhost`, com fixação na primeira conexão.
- Encoder: verifica no log do Sunshine o resultado real da detecção de encoders (H.264/HEVC/AV1 via AMF). Configuração recomendada (aplicada **só com confirmação**): `encoder=amdvce`, uso "ultra low latency", controle de taxa CBR, qualidade "speed".
- Iniciar/parar o serviço: exige elevação → só por ação explícita do usuário, com aviso.
- Nenhuma alteração de segurança (portas, UPnP, origem do Web UI, firewall) sem autorização explícita.

**Integração com jogos** — cada jogo sincronizado vira um app do Sunshine cujo comando "detached" é `Noru.App.exe --launch {gameId} --tv`. Assim o jogo é iniciado pelo método correto da plataforma e o tempo de jogo é registrado. Também é criado o app **"NORU Big Picture"**, que abre a interface de TV — a experiência desejada fica: *TV → Moonlight → PC → "NORU Big Picture" → escolher jogo com o controle → jogar*.

**Limites honestos do Moonlight**: o NORU **não consegue** abrir ou controlar o Moonlight na TV. O botão "JOGAR NA TV" verifica Sunshine/rede/dispositivo, garante o app cadastrado, e orienta o usuário a selecioná-lo no Moonlight. O pareamento é real: o Moonlight exibe um PIN na TV e o usuário o digita no NORU, que o envia ao Sunshine.

**Perfil padrão "NORU TV — LOW LATENCY 1080P60"**: 1920×1080, 60 FPS, 30 Mbps (ajustável 10–50), HEVC preferencial → H.264 fallback, AMF, estéreo. Observação: resolução/FPS/bitrate/codec são **escolhidos no cliente Moonlight**; o NORU registra o perfil, mostra os valores a configurar na TV e ajusta o lado do servidor (encoder). Codec final = interseção entre o que o Sunshine reporta e o que o dispositivo cadastrado suporta.

**Diagnóstico de rede**: IP local, adaptador, velocidade negociada (hoje: Realtek GbE, 1 Gbps), ping/latência/perda até o IP da TV (série de pings com estatística), mesma sub-rede, presença de regras de firewall do Sunshine (somente leitura). Análise de porta 100 Mbps da TV: 30 Mbps ≈ 30% do enlace → suficiente; 50 Mbps funciona com folga menor; recomendação ≤ 40 Mbps em porta de 100 Mbps. Wi-Fi sinalizado como risco.

**Painel de desempenho** — cada valor é rotulado como *real*, *derivado* ou *indisponível*:
- Reais no PC: latência/perda de ping até a TV, velocidade do enlace, utilização do motor de *Video Encode* da GPU (contadores de desempenho do Windows), eventos de sessão/codec/resolução registrados no log do Sunshine.
- Disponíveis apenas no cliente: FPS recebido, latência de decodificação, perda de quadros → exibidos como "veja o overlay de estatísticas do Moonlight", nunca inventados.

**Compatibilidade da TV** (assistente — a verificar na Fase 6 conforme lojas/modelos atuais):
| Sistema | Situação esperada |
|---|---|
| Android TV / Google TV | cliente Moonlight oficial na Play Store → recomendado |
| LG webOS | cliente comunitário (Moonlight TV); disponibilidade varia por modelo/região → "verificar" |
| Samsung Tizen | só porte comunitário com modo desenvolvedor/sideload → NORU não instala; "avançado / não recomendado" |
| Outros (Roku, Vidaa, etc.) | sem cliente → recomendar dispositivo HDMI: Google TV Streamer/Chromecast com Google TV, NVIDIA Shield TV, Fire TV 4K, Apple TV 4K (com porta Ethernet ou adaptador) |

## 11. Big Picture (Noru.BigPicture)

Janela em tela cheia separada, com navegação por foco (sem mouse), carrosséis horizontais e grade vertical, tipografia para distância de 3 m, animações por `Storyboard` com aceleração por GPU. Entrada: `Windows.Gaming.Input.Gamepad` (Xbox/XInput e controles reconhecidos pelo Windows) com fallback XInput, analógico com *deadzone* e repetição, mapeamento configurável. Ações: A confirmar · B voltar · X favoritar · Y detalhes/opções · Start menu · Select/View alternar visão · LB/RB troca de seção. Retornar ao Big Picture nunca encerra o jogo em execução.

## 12. Interface principal

Tema escuro próprio (preto/grafite, destaque azul-violeta), cantos arredondados, foco em capas. Menu lateral: Início · Minha Biblioteca · Emuladores · Favoritos · Recentemente jogados · Jogar na TV · Gerenciador de downloads (fila de downloads de arte/metadados) · Configurações. Biblioteca com grade virtualizada e lista, busca, ordenação, filtros (plataforma, gênero, instalados, não encontrados, ocultos, favoritos). Página do jogo com fundo (hero), capa, metadados, tempo de jogo, JOGAR / JOGAR NA TV / FAVORITAR / editar.

**Regra "sem telas falsas"**: cada tela só entra na navegação quando seus dados vêm do banco real; seções de fases futuras aparecem como "disponível na Fase N", sem dados simulados.

## 13. Segurança e estabilidade

- Exceções: handlers globais (`DispatcherUnhandledException`, `TaskScheduler.UnobservedTaskException`, `AppDomain`) → log + mensagem amigável, sem fechar o app quando recuperável.
- Toda E/S (scan, rede, banco, imagens) é assíncrona e cancelável; UI nunca bloqueia.
- Segredos só via DPAPI; *destructuring policy* do Serilog mascara chaves/senhas/tokens; exportação de diagnóstico passa por filtro de segredos.
- Caminhos validados e normalizados; arquivos inexistentes tratados como estado, não como erro fatal.
- Operações destrutivas (remover registro, restaurar backup, limpar cache) pedem confirmação; nunca há exclusão em massa de arquivos do usuário; remover jogo/ROM da biblioteca nunca toca no disco.
- O app roda sem privilégios administrativos; elevação apenas pontual e explícita (ex.: "executar como administrador" de um jogo, iniciar serviço Sunshine).

## 14. Desempenho

Inicialização: mostra a biblioteca a partir do banco imediatamente; scan e metadados rodam em segundo plano depois. Grade virtualizada, imagens decodificadas no tamanho exibido e cache LRU em memória, consultas com projeção (`AsNoTracking`, `Select`), compiled models do EF se necessário, scan incremental por carimbo de tempo. Meta inicial (a validar com medição real na Fase 8): abrir em < 2 s com 1.000 jogos e < 250 MB de RAM.

## 15. Estratégia de testes

- **Unitários**: parsers (VDF/ACF, Epic `.item`, Riot YAML, GOG/Ubisoft via registro abstraído), validador de EXE, reconciliação (Added/Moved/Missing), dedupe, ArgumentBuilder de emuladores, seleção de codec/bitrate, redaction de segredos.
- **Integração**: SQLite em arquivo temporário (migrações do zero e incrementais, backup/restore com arquivo corrompido), scanner contra árvores de fixture em disco, cliente Sunshine contra servidor HTTP fake, cache de imagens com servidor fake.
- **UI**: FlaUI smoke (abre, navega pelas seções, abre página de jogo).
- **Reais / manuais** (registrados no TEST_REPORT): varredura nesta máquina (Steam 13 manifests em 2 discos, Riot, Xbox, Ubisoft/Rockstar), launch real de jogos, sessão real Moonlight → TV.
