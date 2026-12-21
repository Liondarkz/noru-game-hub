# NORU GAME HUB — Registro de Decisões (ADR)

Status possíveis: **Proposta** (aguardando aprovação) · **Aceita** · **Substituída**.

---

## ADR-001 — Plataforma: .NET 10 LTS + WPF
**Status:** Aceita (2026-12-20) · **Data:** 2026-12-20
**Contexto:** a especificação pede ".NET LTS atual e suportado". Na máquina há runtimes 8, 9 e 10, mas nenhum SDK. O winget oferece SDK 10 (LTS) e 11 (STS, lançado em nov/2026).
**Decisão:** .NET 10 LTS (suporte até nov/2028), WPF, SDK fixado via `global.json` com `rollForward: latestFeature`.
**Alternativas:** .NET 11 (STS, só 18 meses de suporte — descartado pela regra "LTS"); WinUI 3 (empacotamento e ferramentas mais complexos, sem ganho para este caso).
**Consequência:** instalar `Microsoft.DotNet.SDK.10` via winget (requer autorização).

## ADR-002 — TFM Windows `net10.0-windows10.0.19041.0`
**Status:** Aceita (2026-12-20)
**Decisão:** projetos que tocam o Windows usam esse TFM para acessar `Windows.Management.Deployment` (jogos Xbox/Store) e `Windows.Gaming.Input` (controles) sem pacotes extras. Requer Windows 10 2004+ — compatível com o alvo (Win10/11).

## ADR-003 — MVVM com CommunityToolkit.Mvvm + Microsoft.Extensions.Hosting
**Status:** Aceita (2026-12-20)
**Decisão:** source generators do Toolkit reduzem código repetitivo; o Generic Host dá DI, configuração e `IHostedService` para scan agendado/backup automático.
**Alternativas:** Prism/ReactiveUI (mais pesados, curva maior).

## ADR-004 — SQLite + EF Core com migrações, backup antes de migrar
**Status:** Aceita (2026-12-20)
**Decisão:** EF Core Sqlite, migrações versionadas no repositório, WAL ativo, backup automático do `noru.db` antes de aplicar qualquer migração pendente.

## ADR-005 — Logs em arquivo (Serilog JSON) + eventos de diagnóstico no banco
**Status:** Aceita (2026-12-20)
**Contexto:** a spec lista "Logs" entre os dados do banco.
**Decisão:** log completo em arquivos JSON rotativos (robusto, não incha o banco, legível por ferramentas); só eventos relevantes vão para a tabela `DiagnosticEvents`, exibida e filtrável no painel de diagnóstico. Atende ao requisito com melhor desempenho.

## ADR-006 — Segredos via DPAPI (escopo do usuário)
**Status:** Aceita (2026-12-20)
**Decisão:** API key do SteamGridDB e credenciais do Sunshine criptografadas com DPAPI na tabela `Secrets`; nunca em texto puro, nunca em logs, nunca em backups exportados sem aviso (DPAPI não é portável entre máquinas — restaurar em outro PC pede as chaves de novo).

## ADR-007 — Scanner baseado em manifestos/registro, nunca varredura cega
**Status:** Aceita (2026-12-20)
**Decisão:** um provider por plataforma lendo fontes oficiais de instalação; pastas extras só se escolhidas pelo usuário; identidade = (plataforma, ExternalId); jogos ausentes viram `Missing`, nunca são apagados.

## ADR-008 — Separação Game × GameInstallation
**Status:** Aceita (2026-12-20)
**Decisão:** o "jogo" (metadados, capas, tempo, favorito) é separado de suas instalações (plataforma, caminho, exe). Permite mesmo jogo em várias lojas, mudança de pasta sem perder histórico e detecção de duplicatas.

## ADR-009 — Launch pela plataforma de origem + rastreio por pasta de instalação
**Status:** Aceita (2026-12-20)
**Decisão:** iniciar via URI/comando oficial de cada launcher; o tempo de jogo é medido observando processos cujo executável está na pasta de instalação, com sinais específicos (ex.: flag `Running` da Steam). Sem detecção → sessão `NotDetected`, nunca tempo inventado.

## ADR-010 — Streaming: Sunshine + Moonlight, integração via API REST local do Sunshine
**Status:** Aceita (2026-12-20)
**Decisão:** nenhum protocolo próprio. O NORU sincroniza jogos como apps do Sunshine apontando para `Noru.App.exe --launch {id} --tv` e cria o app "NORU Big Picture". Pareamento por PIN via API. Configuração AMF só com confirmação. Métricas de cliente não inventadas.
**Alternativa:** editar `apps.json` diretamente — descartada (fica em Program Files, exigiria admin e arrisca corromper o arquivo do Sunshine).

## ADR-011 — Tema visual próprio, sem biblioteca de UI pesada
**Status:** Aceita (2026-12-20)
**Decisão:** ResourceDictionaries próprios + `VirtualizingWrapPanel` para a grade. Garante identidade, leveza e controle sobre animações.

## ADR-012 — Instalador: Velopack (tentativa, decisão final na Fase 9)
**Status:** Aceita como direção provisória; decisão final na Fase 9
**Decisão provisória:** Velopack (MIT, via NuGet + ferramenta `vpk`): instalador por usuário sem admin, atualização delta, pacote portátil, sem instalar programas na máquina de build. Alternativa: Inno Setup (exigiria instalar o compilador). O instalador nunca instala Sunshine/Moonlight; só aponta as dependências e pede autorização.

## ADR-013 — Controle de versão com git local
**Status:** Aceita (2026-12-20)
**Decisão:** `git init` na Fase 1; commit ao fim de cada etapa validada. Serve de backup antes de alterações estruturais (regra 8 da spec). Nenhum push para servidor remoto sem pedido.

## ADR-014 — Central Package Management e build rigoroso
**Status:** Aceita (2026-12-20)
**Decisão:** `Directory.Packages.props` (versões em um lugar), `Directory.Build.props` com `Nullable=enable`, `TreatWarningsAsErrors=true` e analyzers do .NET, para não esconder erros.

## ADR-015 — TFM `net10.0-windows` nos projetos de dados
**Status:** Aceita (2026-12-20)
**Contexto:** a ferramenta `dotnet ef` falha ao carregar projetos com TFM `windows10.0.19041.0` (runtime pack do Windows SDK ausente no deps.json).
**Decisão:** Infrastructure, Database e Settings usam `net10.0-windows` (não precisam de WinRT). Os demais módulos mantêm `net10.0-windows10.0.19041.0` (ADR-002).

## ADR-016 — Datas como ticks UTC no SQLite
**Status:** Aceita (2026-12-20)
**Contexto:** o provedor SQLite do EF Core não ordena nem compara `DateTimeOffset`.
**Decisão:** conversor global `DateTimeOffset → long (UtcTicks)`; todas as datas são gravadas em UTC e são ordenáveis/indexáveis. Coberto por teste de integração.

## ADR-017 — Testes com xUnit v3 + Microsoft.Testing.Platform
**Status:** Aceita (2026-12-20)
**Contexto:** no SDK 10 o alvo VSTest não é mais suportado pelos pacotes atuais.
**Decisão:** `global.json` seleciona o runner Microsoft.Testing.Platform; executar com `dotnet test --solution NORU.sln` (ou `scripts/test.ps1`). Testes de UI usam a variável `NORU_DATA_ROOT` para nunca tocar nos dados reais do usuário.

## ADR-018 — Tema base Fluent (WPF) + estilos NORU por cima
**Status:** Aceita (2026-12-20)
**Decisão:** `ThemeMode = Dark` (Fluent do WPF, marcado como experimental — aviso WPF0001 suprimido no ponto de uso) dá base escura para controles padrão (ComboBox, ScrollBar, TextBox). Elementos de identidade (menu, cartões, botões, checkbox) usam estilos próprios, pois os controles Fluent seguem a cor de destaque do Windows.
**Risco:** a API pode mudar em versões futuras do WPF; o impacto é restrito ao `App.xaml.cs`.

## ADR-019 — Analisadores suprimidos (detalhe da ADR-014)
**Status:** Aceita (2026-12-20)
**Decisão:** suprimidos globalmente apenas avisos de estilo/ruído sem ganho para um app desktop (ex.: CA1848 LoggerMessage, CA2007 ConfigureAwait, CA1303 literais localizados); CA1822 suprimido só no projeto WPF (bindings exigem propriedades de instância); migrações geradas e projetos de teste têm exceções no `.editorconfig`. Todo o resto continua como erro.

## ADR-020 — Parser VDF/KeyValues próprio
**Status:** Aceita (2026-12-20)
**Decisão:** `libraryfolders.vdf` e `appmanifest_*.acf` são lidos por um parser mínimo interno (`VdfParser`, ~100 linhas, testado), em vez de um pacote de terceiros. Só precisamos do formato texto; evita dependência extra (regra "não instalar o desnecessário").

## ADR-021 — Remover jogo = remover só o registro (com lista de ignorados)
**Status:** Aceita (2026-12-20)
**Decisão:** "Remover da biblioteca" apaga apenas linhas do banco do NORU, sempre após confirmação explícita, e grava (plataforma, id externo) em `IgnoredInstallations` para a varredura não readicioná-lo. Nenhum arquivo é tocado. O usuário desfaz em Configurações → Biblioteca → "Restaurar jogos removidos".

## ADR-022 — Provedor incompleto nunca marca jogos como ausentes
**Status:** Aceita (2026-12-20)
**Decisão:** um jogo só vira "Não encontrado" se o provedor da sua plataforma terminou a leitura por completo. Biblioteca Steam em disco desconectado, pasta do usuário indisponível ou exceção num provedor → varredura "concluída com avisos", sem marcar nada. Jogos ausentes nunca são apagados: registro, tempo de jogo e capas são mantidos.

## ADR-023 — Identificação incerta fica fora da biblioteca até confirmação
**Status:** Aceita (2026-12-20)
**Decisão:** detecções com confiança < 0,6 (heurísticas de EA/Battle.net/pastas, instalações Steam parciais) entram como `NeedsConfirmation`: não aparecem na biblioteca nem no Início; um aviso leva ao filtro "Aguardando confirmação", onde o usuário confirma ou remove. EA App e Battle.net usam heurística (chaves de desinstalação do publisher + validação de EXE) porque não há manifesto documentado; **não validados com instalações reais** (nenhum dos dois está instalado nesta máquina).

## ADR-024 — Arte da Steam vem primeiro do cache local do cliente Steam
**Status:** Aceita (2026-12-20)
**Decisão:** para jogos Steam a arte é copiada (somente leitura) de `appcache\librarycache` antes de qualquer download. Funciona offline, evita tráfego e cobre apps novos cujas imagens na CDN usam caminhos com hash (as URLs previsíveis devolvem 404). A CDN pública e o SteamGridDB completam o que faltar.

## ADR-025 — Identificação automática só por título idêntico; o resto é escolha do usuário
**Status:** Aceita (2026-12-20)
**Decisão:** jogos de outros launchers só recebem um AppId Steam/id SGDB automaticamente quando o título normalizado é idêntico. Correspondências aproximadas (ex.: "Minecraft" ≠ "Minecraft Legends") ficam com a arte padrão e o botão "Corrigir identificação". Evita capas e descrições erradas.

## ADR-026 — Edições do usuário vencem atualizações automáticas
**Status:** Aceita (2026-12-20)
**Decisão:** editar informações liga `MetadataLocked` (o usuário pode desligar em "Voltar a atualizar automaticamente"); imagens escolhidas do computador ou da lista de alternativas são gravadas como `ImageSource.User` e nunca substituídas. A chave do SteamGridDB é opcional, validada antes de salvar e guardada via DPAPI.

## ADR-027 — Encerramento do app síncrono e com prazo
**Status:** Aceita (2026-12-20)
**Decisão:** `App.OnExit` para e descarta o host fora da thread de UI com prazo de 6 s (`Task.Run(...).Wait`). Antes era `async void` e a continuação nunca voltava (o dispatcher já estava encerrando): o log "exited" nunca era gravado e, com serviços `IAsyncDisposable` (fila de downloads), o processo ficava vivo sem janela. Encontrado na validação da Fase 3.

## ADR-028 — Tempo de jogo = processo do jogo visto, não processo iniciado
**Status:** Aceita (2026-12-20)
**Decisão:** o tempo conta da primeira detecção de um processo dentro da pasta de instalação (ou do `RunningAppID` da Steam) até a última vez em que foi visto; o processo iniciado pelo NORU só conta se ele próprio está na pasta do jogo. Launchers (Steam, Riot Client, Epic) e helpers ficam de fora. Sem detecção no tempo limite → sessão `NotDetected` com 0 s, nunca tempo inventado.
**Motivo:** URIs e launchers devolvem processos que não são o jogo; na validação, o `GameLaunchHelper.exe` do Xbox ficou ~40 s aberto antes de o Minecraft Launcher aparecer — e o Windows o reporta dentro da pasta `Content` do jogo. A primeira versão contou esse tempo (2 sessões erradas na sandbox); corrigido e coberto por teste.

## ADR-029 — O NORU nunca encerra jogos
**Status:** Aceita (2026-12-20)
**Decisão:** fechar o NORU grava a sessão como `AppClosed` com o tempo até ali e deixa o jogo aberto; sessões que ficaram `Running` por queda são fechadas no próximo início com o último parcial (gravado a cada 30 s). Não há botão "fechar jogo".

## ADR-031 — Jogos de emulador são instalações "emulated"
**Status:** Aceita (2026-12-20)
**Decisão:** cada ROM é um `Game` comum com uma `GameInstallation` na plataforma `emulated` cujo executável é o emulador e cujos argumentos já trazem a ROM. Biblioteca, favoritos, sessões, tempo de jogo, `--launch` e o futuro Big Picture tratam ROMs como qualquer jogo.
**Motivo:** reaproveitar o launcher validado na Fase 4 em vez de um segundo caminho de inicialização; o PID do emulador é confiável porque o executável está na `InstallPath`.

## ADR-032 — Perfis de emulador não são "verificados" sem teste real
**Status:** Aceita (2026-12-20)
**Decisão:** a sintaxe de linha de comando de cada perfil fica `Verified=false` até ser testada com a versão instalada do emulador; a tela mostra o aviso e os argumentos são editáveis por console.
**Motivo:** opções mudam entre versões (ex.: PCSX2 Qt × 1.6) e nenhum emulador estava instalado nesta máquina durante a Fase 5.

## ADR-033 — Nada de ROMs, BIOS, chaves ou núcleos baixados pelo NORU
**Status:** Aceita (2026-12-20)
**Decisão:** o NORU só usa emuladores, núcleos, BIOS e jogos que o usuário já tem. A única coisa buscada na internet para ROMs é a imagem da capa (libretro-thumbnails/SteamGridDB), pelo nome do arquivo — o arquivo do jogo nunca sai da máquina.

## ADR-034 — Jogos chegam ao Moonlight como apps "detached" do Sunshine
Cada jogo é um app do Sunshine cujo comando é `"NoruGameHub.exe" --launch {id} --tv`; a instância em execução recebe o pedido e abre o jogo pelo launcher da Fase 4 (modo TV). Apps do NORU são reconhecidos pelo caminho do executável; os do usuário nunca são alterados. Sunshine reordena os apps ao salvar, então os índices são relidos a cada escrita.

## ADR-035 — Configuração do Sunshine só com confirmação e preservando o resto
`POST /api/config` regrava o sunshine.conf inteiro: o NORU lê o arquivo, acrescenta só as chaves de encoder recomendadas e envia tudo. Sem leitura do arquivo, nada é enviado.

## ADR-036 — Certificado do Sunshine: só localhost, fixado na 1ª conexão
O certificado autoassinado é aceito apenas para endereços de loopback; a impressão digital fica nas configurações e uma troca posterior é recusada até o usuário "Esquecer conexão".

## ADR-037 — Big Picture navega por foco do WPF e lê o controle por XInput
A janela usa a navegação direcional do próprio WPF (`MoveFocus`) a partir de ações vindas do controle ou do teclado, sem layout próprio de grade. O controle é lido por XInput (`xinput1_4.dll`, até 4 controles somados), que cobre controles Xbox/compatíveis e o controle virtual Xbox 360 criado pelo Sunshine para o Moonlight; Windows.Gaming.Input ficou de fora por não acrescentar nada a esses casos. O módulo não referencia Biblioteca nem Launcher: o App implementa `IBigPictureHost`. Com outra janela em primeiro plano (o jogo), o Big Picture ignora o controle, exceto Exibir+Menu segurados por 1 s, que trazem a janela de volta sem fechar o jogo.

## ADR-030 — Só esquemas de launcher conhecidos são abertos por URI
**Status:** Aceita (2026-12-20)
**Decisão:** `LaunchPlanner` aceita apenas `steam`, `com.epicgames.launcher`, `uplay`, `goggalaxy`, `origin2`, `battlenet` e `shell:AppsFolder\{AUMID}`. Outros esquemas vindos do banco são recusados, para que um registro adulterado não vire execução arbitrária via shell. Executáveis são iniciados diretamente; elevação só com a opção marcada pelo usuário (UAC do próprio Windows).

## ADR-038 — Atualização pelo próprio instalador, só com clique
O NORU lê a release mais nova do GitHub e, na versão instalada, baixa o instalador, compara com o `SHA256SUMS.txt` da mesma release e o executa. O endereço é fixado na compilação e só arquivos do repositório oficial são aceitos. O SHA-256 protege contra download corrompido, não contra uma conta do GitHub invadida: isso exigiria assinatura digital. Portátil e builds de desenvolvimento apenas abrem a página.
