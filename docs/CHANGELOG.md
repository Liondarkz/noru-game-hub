# NORU GAME HUB — Changelog

Formato baseado em Keep a Changelog. Versões seguem SemVer a partir da primeira build.

## [Não lançado]

### 2026-12-26 — v0.13.0: controle na janela normal
- Adicionado: cursor próprio do controle em todas as páginas da janela normal, com contorno e dica dos botões. Não usa o foco do teclado, porque focar um jogo na biblioteca já abriria a página dele.
- Alterado: perguntas e avisos do NORU usam uma janela própria, que o controle consegue responder. "Não" continua sendo a resposta padrão.

### 2026-12-26 — v0.12.0: tudo pelo controle
- Adicionado: menu do NORU por cima de qualquer tela (Exibir + Menu por 1 segundo), com voltar, Big Picture, trocar de janela, controle como mouse e fechar o programa da frente. Fechar pede confirmação; forçar pede outra e nunca vale para o Windows nem para o Sunshine.
- Alterado: o atalho Exibir + Menu antes só trazia o Big Picture de volta. Com a opção desligada em Configurações → Controle, continua assim.
- Alterado: o atalho usa sempre esses dois botões, mesmo com o layout trocado, e não dispara junto com LB/RB (atalho do Moonlight).

### 2026-12-25 — v0.11.0: monitor igual à TV
- Adicionado: em Jogar na TV, configurar o Sunshine para passar o monitor à taxa pedida pela TV só durante a transmissão. Não muda resolução, HDR nem quais monitores estão ligados, e preserva o que o usuário já configurou. Pode ser desfeito no mesmo lugar.

### 2026-12-25 — v0.10.0: fundo animado
- Adicionado: fundo animado na janela principal e no Big Picture; pausa quando a janela não está na frente. Desligável em Configurações → Aparência; "Reduzir animações" deixa as luzes paradas.
- Adicionado: capas entram em sequência ao abrir uma página, "● Rodando" pisca três vezes ao aparecer, arte do jogo em foco no fundo do Big Picture.

### 2026-12-25 — v0.9.2: sugestões de jogos
- Adicionado: Minha Biblioteca sugere programas que parecem jogos e não estão na lista, a partir dos atalhos e dos jogos reconhecidos pelo Windows (somente leitura). Só entra com um clique; "Não é jogo" é lembrado.
- Alterado: a capa de um jogo adicionado à mão é procurada na hora, com o download automático ligado.

### 2026-12-21 — v0.9.1: atalhos, launchers próprios e bandeja
- Adicionado: "Adicionar jogo" lista os atalhos da área de trabalho e do menu Iniciar (somente leitura). Um mesmo launcher com argumentos diferentes pode virar jogos diferentes.
- Adicionado: executável do jogo para jogos que abrem por launcher; só ele conta tempo. Migração `GameBehindLauncher` (uma coluna nova, com backup automático).
- Adicionado: ficar na bandeja ao fechar e/ou ao minimizar (desligado por padrão).

### 2026-12-21 — v0.9.0: aviso de atualização
- Adicionado: o NORU consulta o GitHub no máximo uma vez por dia e mostra um botão no menu quando há versão nova, com as novidades. Na versão instalada, baixa, confere o SHA-256, instala e reabre com um clique; na portátil, abre a página de download. Desligável em Configurações → Atualizações.
- Corrigido: a configuração recomendada do Sunshine (só para AMD) era oferecida em qualquer PC; agora depende de o Sunshine ter detectado o encoder da AMD.
- Corrigido: botões colados no texto em Emuladores.

### 2026-12-21 — Guia completo em português e inglês
- Adicionado: guia de uso e configuração (`docs/GUIA.md`, `docs/GUIDE.en.md`), README em inglês e notas da versão nos dois idiomas.
- Adicionado: prints do programa e a abertura animada em loop no README e nos guias.

### 2026-12-21 — v0.8.0: primeira versão para outras pessoas
- Adicionado: versão portátil em um único executável (não precisa do .NET) e definição do instalador por usuário (`scripts/publish.ps1`, `installer/noru.iss`).
- Adicionado: ícone do NORU. Removido o texto "Fase N" da barra lateral.

### 2026-12-20 — Jogos da Steam entram sozinhos
- Adicionado: com o NORU aberto, um jogo da Steam entra na biblioteca segundos depois de terminar de instalar; desinstalar também é percebido (vira "Não encontrado", nada é apagado). Vale para mudanças feitas com o NORU fechado. Desligável em Configurações → Biblioteca.
- Corrigido: jogo encontrado no meio do download ficava "Aguardando confirmação" mesmo depois de instalado.
- Limitação: só Steam; as outras lojas continuam na busca ao iniciar ou manual. O Big Picture mostra o jogo novo ao ser reaberto.

### 2026-12-20 — Jogar pela biblioteca e aberturas que ficam esperando
- Adicionado: botão redondo "Jogar" no meio das capas da Biblioteca, Favoritos e Recentes; clicar fora dele abre a página do jogo.
- Adicionado: quando a Steam está esperando uma resposta (contrato, opção de abertura), o NORU diz isso; se a Steam informar que a abertura falhou, a espera termina na hora. Lido do log da Steam (somente leitura, formato não documentado: sem ele, vale o tempo limite de antes).
- Adicionado: "Parar de esperar" na barra lateral enquanto um jogo não aparece; não fecha nada.
- Corrigido: clicar em Jogar de novo era recusado enquanto o NORU esperava (até 3 min); agora, após 10 s sem sinal do jogo, pede a abertura outra vez. Jogo já aberto nunca é iniciado em duplicidade.
- Corrigido: o Big Picture mostrava "● Rodando" para jogos que ainda estavam só iniciando.

### 2026-12-20 — Melhorias de uso e aparência
- Adicionado: no Início, clicar na capa inicia o jogo (ou volta para ele, se já estiver aberto); a capa mostra "Jogar" ao passar o mouse e "● Rodando" durante o jogo. O título e o botão ⓘ abrem a página do jogo.
- Adicionado: animações leves — troca de página e capas que crescem ao passar o mouse.
- Adicionado: abertura com a logo do NORU, desativada por padrão (Configurações → Aparência; "Ver a abertura" mostra uma prévia). Qualquer tecla ou clique pula; não aparece ao abrir um jogo por atalho/TV nem no Big Picture.
- Alterado: o Início quebra os jogos em várias linhas (antes os que passavam da largura da janela ficavam inacessíveis) e esconde "Continuar jogando" quando vazio.
- Alterado: PCSX2 confirmado com um jogo real (God of War, relato do usuário e log).
- Corrigido: "● Rodando" ficava colado no botão "Voltar ao jogo".
- Corrigido: "Reduzir animações" era salvo mas não tinha efeito; agora desliga as animações da janela principal (o destaque de foco do Big Picture ainda não obedece à opção).
- Corrigido: nome da cor "Azul elétrico" aparecia com acento quebrado.

### 2026-12-20 — Fase 7: Big Picture (v0.7.0) — implementada; falta validação com o controle na TV
- Adicionado: modo Big Picture em tela cheia para TV e controle — Início (Rodando agora, Continuar jogando, Favoritos, Adicionados recentemente), Biblioteca, Favoritos, Recentes e Controle; capas grandes, foco com destaque e animação, relógio e indicação do controle.
- Adicionado: página do jogo no Big Picture (arte de fundo, tempo de jogo, descrição, Jogar/Voltar ao jogo, Favoritar).
- Adicionado: controle por XInput (Xbox, GameSir, 8BitDo e o controle virtual que o Sunshine cria para o Moonlight): D-pad e analógico com zona morta e repetição; A abrir · B voltar · X favoritar · Y detalhes · Menu · Exibir (tamanho das capas) · LB/RB seções. Teclado também funciona (setas, Enter, Esc).
- Adicionado: troca de botões na seção Controle ("aperte o botão…"; troca entre ações, nunca deixa uma ação sem botão), salva nas configurações; opção "Abrir o NORU no Big Picture".
- Adicionado: segurar Exibir + Menu por 1 s durante um jogo traz o Big Picture de volta; sair do Big Picture ou da página do jogo nunca fecha o jogo.
- Adicionado: botão "Big Picture (TV)" na barra lateral, atalho F11 e argumento `--bigpicture`.
- Corrigido: "Procurar ROMs" mostrava "0 jogo(s) novo(s)" quando os jogos já estavam na biblioteca, parecendo que nada foi achado; agora mostra o total encontrado ("2 jogo(s) encontrado(s), todos já estão na biblioteca") e avisa quando a pasta não tem nenhum arquivo de jogo (relato do usuário com PCSX2: God of War e Mortal Kombat Shaolin Monks).
- Alterado: o app "NORU" do Sunshine agora abre o Big Picture (`--bigpicture`); sincronizar de novo em "Jogar na TV" atualiza o app existente.

### 2026-12-20 — Fase 6: NORU TV (v0.6.0) — implementada; falta sessão real na TV
- Adicionado: página "Jogar na TV" — detecta o Sunshine (registro/pasta, serviço, processo, porta do painel; só leitura) e mostra os encoders que o próprio Sunshine detectou no log (aqui: H.264, HEVC e AV1 via AMF).
- Adicionado: conexão com a API local do Sunshine (usuário/senha do painel guardados com DPAPI; certificado aceito só para localhost e fixado na 1ª conexão).
- Adicionado: cadastro da TV (sistema, modelo, IP, cabo 100 Mbps/1 Gbps/Wi-Fi) com guia honesto do cliente Moonlight por sistema — LG webOS: Moonlight TV comunitário, fora da LG Content Store, instalação manual pelo Modo Desenvolvedor.
- Adicionado: pareamento por PIN (lista pedidos pendentes e aparelhos pareados).
- Adicionado: perfil NORU TV 1080p60 com taxa ajustável 10–50 Mbps e os valores a configurar no Moonlight; configuração AMF recomendada (amdvce, ultralowlatency, CBR, speed) aplicada só após confirmação, preservando o resto do sunshine.conf.
- Adicionado: sincronização de jogos (favoritos ou todos os instalados) como apps do Sunshine com `NoruGameHub.exe --launch {id} --tv`, mais o app "NORU"; apps criados pelo usuário nunca são alterados.
- Adicionado: botão "Jogar na TV" na página do jogo — confere Sunshine/encoder/Parsec/conexão, garante o app e testa a TV por ping.
- Adicionado: diagnóstico de rede (adaptador, velocidade, ping/perda/variação até a TV, mesma sub-rede, rede Pública, regras do firewall do Sunshine — só leitura) e painel com valores reais (uso do encoder de vídeo da GPU, rede, ping, eventos do log); FPS/decodificação ficam no overlay do Moonlight.
- Adicionado: "Iniciar Sunshine" (só por clique, com UAC do Windows).

### 2026-12-20 — Fase 5: Central de emuladores (v0.5.0)
- Adicionado: página Emuladores — detecta PCSX2 (PS2), Cemu (Wii U), Snes9x, bsnes e RetroArch (SNES; PS2 com núcleo) em pastas padrão, no registro de desinstalação (só leitura) e em pastas indicadas; também por "Adicionar emulador…".
- Adicionado: configuração por console — pastas de ROMs, argumentos editáveis com marcadores (`{rom}`, `{romDir}`, `{romName}`, `{romNoExt}`, `{emuDir}`, `{core}`), extensões e emulador padrão.
- Adicionado: varredura de ROMs somente leitura — `.cue/.bin` e `.m3u` viram um jogo, Wii U extraído usa o nome da pasta, nome limpo de tags No-Intro/Redump; ROMs removidas da biblioteca não voltam.
- Adicionado: ROMs são jogos normais da biblioteca (plataforma "Emulação") e usam o launcher da Fase 4 — tempo de jogo, sessões, bloqueio de duplicata, `--launch`.
- Adicionado: cartão "Emulação" na página do jogo (console, arquivo, emulador do jogo ou padrão do console).
- Adicionado: capas de ROMs pelos repositórios oficiais libretro-thumbnails (nome do arquivo), com SteamGridDB como reserva; jogos de console não são associados a jogos da Steam pelo nome.
- Corrigido: backup antes da migração falhava às vezes com "database is locked" (arquivo ocupado por um instante) — agora tenta de novo por alguns instantes.
- Corrigido: Riot Client (e qualquer executável com "Executar como administrador" marcado no Windows) falhava com "A operação solicitada requer elevação"; agora é aberto como num clique duplo e o próprio Windows mostra o UAC.
- Alterado: jogo já aberto (fora do NORU ou antes dele) mostra "● Rodando" e o botão "Contar tempo"; ao clicar, o NORU acompanha o jogo aberto e conta a partir dali, sem abrir outra cópia. Sessão em andamento mostra "Rodando desde HH:mm".
- Alterado: Riot, Battle.net, EA, Ubisoft e Epic têm 10 min para o jogo aparecer (login no launcher) antes de "não detectado".
- Alterado: jogo fora da Steam sem capa e sem chave do SteamGridDB explica que a chave resolve, em vez de "não identificado".
- Corrigido (testes): corrida no teste do rastreador de sessões que falhava sob carga.

### 2026-12-20 — Fase 4: Launcher universal (v0.4.0)
- Adicionado: botão Jogar — Steam (`steam://`), Epic/Ubisoft/GOG/EA/Battle.net por URI oficial, Xbox/Microsoft Store por ativação do Windows, Riot pelo Riot Client, jogos manuais pelo executável.
- Adicionado: detecção do jogo pela pasta de instalação (e pelo sinal da Steam), tempo de jogo real, contagem de sessões, última vez jogado, histórico de sessões na página do jogo.
- Adicionado: bloqueio de inicialização duplicada e "Voltar ao jogo"; indicador "Jogando:" no menu; "Continuar jogando" e tempo total no Início.
- Adicionado: opções de inicialização por jogo (argumentos, pasta de trabalho, executar como administrador), preservadas nas varreduras.
- Adicionado: `--launch {id} [--tv]` pela linha de comando (repassado à instância aberta).
- Adicionado: recuperação de sessões interrompidas (queda/energia) com o último tempo parcial; fechar o NORU não fecha o jogo.
- Corrigido: o auxiliar de ativação do Xbox (`gamelaunchhelper`) era contado como jogo enquanto o launcher real não abria.
- Corrigido: busca do SteamGridDB com resposta vazia virava erro em vez de "sem resultados".
- Corrigido: `ObjectDisposedException` ao fechar (ShellViewModel descartado duas vezes pelo contêiner).

### 2026-12-20 — Fase 3: Metadados e capas (v0.3.0)
- Adicionado: capas, fundos, logos e banners a partir do cache local do cliente Steam (sem download), Steam Store/CDN pública e SteamGridDB (opcional, com a chave do usuário guardada via DPAPI).
- Adicionado: descrição, desenvolvedora, distribuidora, data de lançamento e gêneros (Steam Store, em português).
- Adicionado: cache de imagens com SHA-256 e validação de conteúdo — nada é baixado duas vezes; arte padrão para jogos sem imagem.
- Adicionado: fila de downloads real (página Downloads), com espera em caso de limite de requisições; busca automática para jogos novos.
- Adicionado: página do jogo com fundo, informações e ações: buscar arte, capa/fundo do computador, capas alternativas (SteamGridDB), editar informações (protegidas contra sobrescrita), corrigir identificação.
- Adicionado: Configurações → Capas e metadados (download automático, identificação de jogos de outros launchers, chave do SteamGridDB com verificação).
- Adicionado: migração `Metadata` (aditiva: `SteamAppId`, `MetadataFetchedAt`, `MetadataStatus`).
- Corrigido: o NORU podia continuar em execução sem janela após fechar (encerramento `async void`); agora encerra de forma síncrona e com prazo, e o log de saída é gravado.

### 2026-12-20 — Fase 2: Biblioteca (v0.2.0)
- Adicionado: descoberta somente-leitura de jogos Steam (todas as bibliotecas), Epic, GOG, Ubisoft, Xbox/Microsoft Store, Riot, Rockstar e pastas escolhidas pelo usuário; EA App e Battle.net por heurística com confirmação.
- Adicionado: validador de executáveis, parser VDF próprio, motor de varredura com reconciliação incremental e histórico/relatórios.
- Adicionado: gestão da biblioteca (adicionar EXE, corrigir caminho, ocultar, favoritar, confirmar, remover só o registro, restaurar removidos, pastas de jogos), filtros e página do jogo.
- Adicionado: varredura ao iniciar e periódica opcional com intervalo mínimo; migração `LibraryScanner` com backup automático antes de migrar.
- Corrigido (durante a validação): tiles de jogo não encontravam o conversor `Vis` (só aparecia com jogos na biblioteca); o tratador global de erros podia reentrar e estourar a pilha — agora mostra um único diálogo por vez.
- Corrigido (durante a validação): seleção de listas seguia a cor de destaque do Windows; estilo próprio NORU.

### 2026-12-20 — Fase 1: Fundação (v0.1.0)
- Adicionado: solução .NET 10 com 11 projetos e 3 projetos de teste; versões centralizadas; build com warnings como erro.
- Adicionado: modelo de domínio completo e banco SQLite com migração `InitialCreate`, seeds de plataformas, consoles e perfil "NORU TV — LOW LATENCY 1080P60".
- Adicionado: pastas de dados (instalado `%LOCALAPPDATA%\NORU`, portátil `.\Data` via `portable.flag`, override `NORU_DATA_ROOT` para testes).
- Adicionado: logs Serilog em JSON rotativo com máscara de segredos; segredos via DPAPI; instância única com repasse de argumentos.
- Adicionado: interface WPF com tema escuro próprio, menu lateral, Início, Biblioteca, Favoritos, Recentes (dados reais), Configurações persistentes e painel Sistema.
- Corrigido (durante a validação): consulta da biblioteca usava operação não suportada pelo SQLite (APPLY); movida para `LibraryQueries` com teste.
- Corrigido (durante a validação): navegação agora reage à seleção (teclado/automação), não só ao clique do mouse; controles seguiam a cor de destaque do Windows.

### 2026-12-20 — Fase 0: Auditoria e planejamento
- Adicionado: arquitetura proposta (`docs/ARCHITECTURE.md`), decisões ADR-001 a ADR-014 (`docs/DECISIONS.md`), roadmap e riscos (`docs/ROADMAP.md`).
- Nenhum código, dependência ou programa instalado nesta fase.
