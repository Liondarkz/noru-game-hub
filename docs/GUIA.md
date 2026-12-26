# Guia do NORU GAME HUB

**Português** · [English](GUIDE.en.md)

Como o NORU funciona e como configurar cada parte.

1. [Instalar](#1-instalar)
2. [Primeira abertura](#2-primeira-abertura)
3. [Colocar jogos na biblioteca](#3-colocar-jogos-na-biblioteca)
4. [Jogar e contar o tempo](#4-jogar-e-contar-o-tempo)
5. [Capas e informações](#5-capas-e-informações)
6. [Emuladores e ROMs](#6-emuladores-e-roms)
7. [Big Picture: controle e TV](#7-big-picture-controle-e-tv)
8. [Jogar na TV pela rede](#8-jogar-na-tv-pela-rede)
9. [Configurações](#9-configurações)
10. [Seus dados, backup e atualização](#10-seus-dados-backup-e-atualização)
11. [Privacidade](#11-privacidade)
12. [Problemas comuns](#12-problemas-comuns)

## 1. Instalar

Precisa de Windows 10 (versão 2004) ou mais novo, 64 bits. Não precisa instalar o .NET.

Baixe em [Releases](https://github.com/Liondarkz/noru-game-hub/releases/latest):

| Arquivo | Como usar | Onde ficam os dados |
|---|---|---|
| `...-instalador.exe` | Abra e siga os passos. Não pede administrador e cria o atalho no menu Iniciar. | `%LOCALAPPDATA%\NORU` |
| `...-portatil.zip` | Extraia a pasta inteira e abra `NoruGameHub.exe`. | Pasta `Data`, ao lado do programa |

**"O Windows protegeu o computador":** aparece porque o NORU ainda não tem assinatura digital. Se você baixou desta página, clique em **Mais informações → Executar assim mesmo**.

Para conferir o download, compare o resultado deste comando com o `SHA256SUMS.txt` da mesma versão:

```powershell
Get-FileHash .\NORU-GAME-HUB-0.13.0-instalador.exe
```

## 2. Primeira abertura

![Tela inicial](images/inicio.jpg)

Ao abrir, o NORU procura sozinho os jogos já instalados e baixa as capas. Você não precisa entrar em nenhuma conta.

Menu da esquerda:

| Página | Para que serve |
|---|---|
| **Início** | Continuar jogando e adicionados recentemente |
| **Minha Biblioteca** | Todos os jogos, com busca e filtros |
| **Emuladores** | Emuladores e pastas de ROMs |
| **Favoritos** / **Recentemente jogados** | Atalhos para parte da biblioteca |
| **Jogar na TV** | Streaming com Sunshine e Moonlight |
| **Downloads** | Fila de capas e informações |
| **Configurações** | Aparência, buscas, capas e logs |
| **Big Picture (TV)** | Tela cheia para controle (F11) |

## 3. Colocar jogos na biblioteca

![Biblioteca](images/biblioteca.jpg)

**Jogos das lojas.** O NORU encontra os jogos instalados de Steam, Epic, GOG, Ubisoft, EA, Battle.net, Xbox, Riot e Rockstar.

- Ele procura ao abrir, se a última busca automática tiver mais de 6 horas. Para procurar na hora: **Minha Biblioteca → Procurar jogos**.
- Com o NORU aberto, um jogo da **Steam** aparece segundos depois de terminar de instalar. Nas outras lojas, use **Procurar jogos**.
- Jogos que você possui mas não instalou não aparecem.

**Sugestões.** Em **Minha Biblioteca**, o NORU mostra os programas que parecem jogos e ainda não estão na lista, a partir dos seus atalhos e dos jogos que o próprio Windows já reconheceu. Clique em **Adicionar** ou em **Não é jogo** (ele não sugere mais). **Agora não** esconde a lista até você abrir o NORU de novo. Nada entra sem o seu clique.

**Um jogo avulso.** **Minha Biblioteca → Adicionar jogo** mostra os atalhos da área de trabalho e do menu Iniciar: ache o jogo e clique em **Adicionar**. Se ele não estiver na lista, use **Escolher outro arquivo…** e aponte o `.exe`.

**Jogo com launcher próprio** (como Genshin Impact). Adicione do mesmo jeito: o NORU abre o launcher, e você clica em Jogar nele. Para o tempo contar só com o jogo aberto, vá na página do jogo → **Instalações → Opções de inicialização…** e escolha o executável do jogo. Sem isso, o tempo do launcher aberto também conta.

**Uma pasta com vários jogos avulsos.** **Configurações → Biblioteca → Adicionar pasta…**. Cada subpasta vira um jogo. O NORU nunca varre o disco inteiro.

**"Confirmar" na capa.** O NORU não teve certeza de que aquilo é um jogo. Abra a página dele e clique em **É um jogo**, ou remova.

**Remover.** Na página do jogo, **Remover da biblioteca…**. Isso só tira da lista: nada é apagado do disco. Para trazer de volta: **Configurações → Restaurar jogos removidos**.

## 4. Jogar e contar o tempo

![Página do jogo](images/jogo.jpg)

- Passe o mouse na capa e clique no **botão redondo** do meio para jogar.
- Em **Minha Biblioteca**, clicar fora do botão abre a página do jogo. No **Início**, clicar na capa já joga; o título e o **ⓘ** abrem a página.

O jogo abre pelo launcher oficial da loja, que precisa estar instalado e com a sua conta conectada. O NORU então procura o processo do jogo:

| O que aparece | O que significa |
|---|---|
| **Iniciando** | O NORU pediu a abertura e está esperando o jogo aparecer |
| **● Rodando** | O jogo foi visto aberto e o tempo está contando |
| **Voltar ao jogo** | Traz o jogo aberto para a frente, sem abrir outro |
| **Contar tempo** | O jogo já estava aberto por fora; clique para contar a partir de agora |
| **Parar de esperar** | Desiste de esperar. Não fecha nada |

Fechar o NORU não fecha o jogo.

**Argumentos, pasta de trabalho ou administrador:** página do jogo → **Instalações → Opções de inicialização…**. Só vale para jogos que o NORU abre direto pelo `.exe`; nos das lojas, configure no launcher.

## 5. Capas e informações

O NORU usa primeiro as imagens que a Steam já tem no seu PC, depois a loja pública da Steam. Não precisa de conta.

Para jogos de fora da Steam, uma chave gratuita do **SteamGridDB** ajuda bastante:

1. Crie uma conta em [steamgriddb.com](https://www.steamgriddb.com).
2. Abra [Preferências → API](https://www.steamgriddb.com/profile/preferences/api) e gere a chave.
3. No NORU: **Configurações → Capas e metadados**, cole a chave e clique em **Verificar e salvar**.
4. Em **Downloads**, clique em **Buscar arte que falta**.

Não mostre a sua chave a ninguém. O NORU a guarda criptografada pelo Windows.

**Capa errada?** Na página do jogo, use **Corrigir identificação** e escolha o jogo certo, **Capas alternativas (SteamGridDB)** ou **Capa do computador…**.

## 6. Emuladores e ROMs

![Emuladores](images/emuladores.jpg)

O NORU organiza e abre; ele **não traz** emuladores, ROMs, BIOS nem chaves. Use cópias dos jogos e consoles que são seus.

| Console | Emulador | Arquivos aceitos |
|---|---|---|
| PlayStation 2 | [PCSX2](https://pcsx2.net) | `.iso` `.chd` `.cso` `.bin` `.zso` `.gz` `.elf` |
| Wii U | [Cemu](https://cemu.info) | `.wua` `.wud` `.wux` `.rpx` `.elf` |
| Super Nintendo | [Snes9x](https://www.snes9x.com), [bsnes](https://github.com/bsnes-emu/bsnes) | `.sfc` `.smc` `.zip` `.7z` |
| Super Nintendo e PS2 | [RetroArch](https://www.retroarch.com), com o núcleo instalado nele | Os do console (no PS2, só `.iso` `.chd` `.cso` `.bin`) |

Passo a passo:

1. Instale o emulador pelo site oficial e abra-o uma vez para configurar vídeo, controle e, no PCSX2, a BIOS.
2. No NORU: **Emuladores → Procurar emuladores**. Se não encontrar, use **Adicionar emulador…** e escolha o `.exe`.
3. No cartão do emulador, clique em **Adicionar pasta de ROMs…**.
4. Clique em **Procurar ROMs**. Os jogos entram na biblioteca como os outros, com capa e tempo de jogo.

**Mais de um emulador para o mesmo console:** escolha com **Tornar padrão**. Para mudar só em um jogo, abra a página dele → **Emulação → Usar neste jogo**.

**Argumentos:** já vêm prontos. Se precisar mudar, `{rom}` é o arquivo do jogo e `{emuDir}` é a pasta do emulador. O PCSX2, por exemplo, usa `-batch -fullscreen -- {rom}`.

Só o PCSX2 foi confirmado com um jogo real. Se outro emulador não abrir o jogo, ajuste os argumentos e conte em Issues.

## 7. Big Picture: controle e TV

![Big Picture, para controle e TV](images/big-picture.jpg)

Abra com **F11** ou pelo botão **Big Picture (TV)**. Funciona com controles compatíveis com XInput (Xbox e similares).

| Ação | Controle | Teclado |
|---|---|---|
| Navegar | Direcional ou analógico esquerdo | Setas |
| Abrir | A | Enter |
| Voltar | B | Esc |
| Favoritar | X | F |
| Detalhes | Y | I |
| Menu | Menu (Start) | M |
| Tamanho das capas | Exibir (Select) | V |
| Trocar de seção | LB / RB | Q / E |
| Menu do NORU por cima de qualquer tela | Segure Exibir + Menu (Select + Start) por 1 segundo | — |

Para trocar botões, vá à seção **Controle**, escolha a ação e aperte o botão novo.

**Controle de PlayStation:** o NORU não o lê diretamente. É preciso um programa que o faça aparecer como controle de Xbox.

**Abrir sempre em tela cheia:** na seção **Controle**, mude **Abrir o NORU no Big Picture** para Sim.

Jogos instalados com o Big Picture aberto aparecem quando você o abre de novo.

### Controle na janela normal

O controle também funciona fora do Big Picture, enquanto a janela do NORU está na frente. O primeiro toque só mostra o contorno do item selecionado.

| Ação | Controle |
|---|---|
| Navegar | Direcional ou analógico esquerdo |
| Escolher | A |
| Voltar; na página principal, ir para o menu lateral | B |
| Página do jogo | Y |
| Trocar de seção | LB / RB |
| Abrir o Big Picture | Menu (Start) |

Para escrever em um campo ou escolher arquivos nas janelas do Windows, use um teclado ou o modo mouse abaixo.

### Resolver problemas sem sair do sofá

**Menu do NORU:** segure **Exibir + Menu** por 1 segundo, em qualquer jogo ou tela. Por ele você volta ao jogo, vai para o Big Picture, troca de janela, usa o controle como mouse ou fecha um jogo travado. O NORU sempre pergunta antes de fechar e só força o fechamento se você escolher. Ele precisa estar aberto; pode ser na bandeja. Para desligar: **Configurações → Controle**.

**Mouse do Moonlight (na TV):** funciona mesmo com o NORU fechado. Ligue uma vez, antes de transmitir: **Moonlight → Settings → Input → Virtual mouse**.

| Durante a transmissão, no Moonlight TV | Controle |
|---|---|
| Ligar ou desligar o mouse | LB + clique no analógico direito, e solte |
| Mover / clicar / botão direito | Analógico direito / LT / RT |
| Menu do Moonlight (teclado, desconectar, encerrar o jogo) | LB + RB + Exibir + Menu, e solte |

O mouse do NORU não age sobre programas abertos como administrador, porque o Windows bloqueia. Nesses casos use o do Moonlight.

## 8. Jogar na TV pela rede

O PC roda o jogo, o **Sunshine** transmite e o **Moonlight** mostra na TV. O NORU ajuda a configurar, mas os dois programas são separados e você mesmo instala.

> Esta parte é a mais nova e ainda precisa de testes em TVs diferentes.

**Antes:** PC e TV na mesma rede, de preferência os dois no **cabo**. Wi-Fi é a causa mais comum de atraso e travadas.

### No PC

1. Instale o [Sunshine](https://github.com/LizardByte/Sunshine).
2. Abra `https://localhost:47990`. O navegador avisa sobre o certificado porque ele é do seu próprio PC; pode continuar. Crie um usuário e uma senha.
3. No NORU, abra **Jogar na TV** e digite esse usuário e senha em **Conexão do NORU com o Sunshine → Conectar**.

### Na TV

| TV | Como ter o Moonlight |
|---|---|
| Android TV / Google TV | "Moonlight Game Streaming" na Play Store |
| LG (webOS) | [Moonlight TV](https://github.com/mariotaku/moonlight-tv), da comunidade, com instalação manual (abaixo) |
| Samsung (Tizen) | Só há versão da comunidade; um aparelho HDMI é mais simples |
| Outras | Use um aparelho HDMI, como Google TV Streamer, NVIDIA Shield ou Apple TV 4K |

Na LG:

1. Crie uma conta LG Developer, instale o app **Developer Mode** na TV e ative o modo desenvolvedor.
2. No PC, instale o [webOS Dev Manager](https://github.com/webosbrew/dev-manager-desktop) e adicione a TV com o IP e a senha que o app mostra.
3. Baixe o `.ipk` do Moonlight TV e instale pelo Dev Manager.
4. O modo desenvolvedor expira. Renove no app, senão o Moonlight some da TV.

### Ligar os dois

1. Em **Sua TV**, preencha sistema, IP e tipo de conexão, e clique em **Salvar TV**.
2. Abra o Moonlight na TV e escolha o PC. Digite o PIN no NORU, em **Parear a TV → Enviar PIN**.
3. Em **Jogos no Moonlight**, escolha **Favoritos** ou **Todos os jogos instalados** e clique em **Sincronizar com o Sunshine**. O app "NORU" abre o Big Picture.
4. No Moonlight, use 1080p, 60 FPS, codec HEVC (ou H.264, se a TV não aceitar) e 30 Mbps. Em porta de 100 Mbps, não passe de 40.
5. Use **Diagnosticar rede** para conferir. No cabo, o normal é menos de 2 ms e nenhuma perda.

**Monitor acima de 60 Hz?** Em **Jogar na TV → 4. Perfil**, clique em **Igualar o monitor à TV…**. Durante a transmissão, o Sunshine passa o monitor para a taxa pedida pela TV e, ao desconectar, volta à de antes. Depois de aplicar, reinicie o Sunshine. O botão só aparece quando há o que ajustar.

> **"Aplicar configuração recomendada…" só aparece com placa de vídeo AMD.** Com NVIDIA ou Intel não há o que configurar: o Sunshine já escolhe o encoder sozinho. Se você aplicou essa configuração na versão 0.8.0 sem ter uma AMD, volte o *encoder* para automático no painel do Sunshine.

Se você mudar o NORU de pasta, ou trocar a versão portátil pela instalada, sincronize de novo.

## 9. Configurações

![Configurações](images/configuracoes.jpg)

Depois de mudar, clique em **Salvar configurações** no fim da página.

| Opção | Padrão |
|---|---|
| Procurar jogos novos ao iniciar o NORU | Ligada |
| Adicionar jogos da Steam assim que terminarem de instalar | Ligada |
| Procurar periodicamente enquanto o NORU estiver aberto | Desligada |
| Intervalo mínimo entre varreduras automáticas | 6 horas |
| Baixar capas e informações automaticamente | Ligada |
| Procurar jogos de outros launchers no catálogo da Steam | Ligada |
| Mostrar a abertura com a logo | Desligada |
| Fundo animado (para quando o NORU não está na frente) | Ligada |
| Reduzir animações | Desligada |
| Avisar quando sair uma versão nova do NORU | Ligada |
| Ao fechar a janela, deixar o NORU na bandeja | Desligada |
| Ao minimizar, mandar o NORU para a bandeja | Desligada |

**Bandeja:** é a área perto do relógio. Clique no ícone do NORU para voltar; com o botão direito, você abre o Big Picture ou escolhe **Sair**. O Windows pode guardar o ícone atrás da setinha **^**.

## 10. Seus dados, backup e atualização

**Onde ficam:** **Configurações → Abrir pasta de dados**.

**Backup:** feche o NORU e copie a pasta de dados inteira. A chave do SteamGridDB e a senha do Sunshine são criptografadas para o seu usuário do Windows; em outro PC, digite-as de novo.

**Atualizar:** quando sai uma versão nova, aparece um botão no fim do menu, como **Versão 0.13.0 disponível**. Clique nele para ver as novidades. Seus jogos e seu tempo de jogo são mantidos.

- **Instalador:** clique em **Atualizar agora**. O NORU baixa o arquivo, confere se ele é igual ao publicado, fecha, instala e abre de novo.
- **Portátil:** clique em **Abrir página de download**, extraia a versão nova e, com o NORU fechado, copie a sua pasta `Data` antiga para dentro dela.

Nada é instalado sem você clicar, e o aviso não aparece durante um jogo. **Agora não** esconde o aviso até você abrir o NORU de novo. Para procurar na hora ou desligar o aviso, use **Configurações → Atualizações**.

**Vindo da 0.8.0:** ela ainda não tem o aviso. Baixe a versão nova em Releases uma vez: feche o NORU e execute o instalador por cima, ou copie a pasta `Data` na portátil.

**Desinstalar:** pelo Windows, em Aplicativos instalados. Sua biblioteca continua em `%LOCALAPPDATA%\NORU`; apague essa pasta se não quiser mais. Seus jogos não são tocados.

## 11. Privacidade

- O NORU não tem conta, anúncios nem coleta de dados. A biblioteca fica no seu PC.
- Para buscar capas e descrições, ele consulta a Steam, o SteamGridDB (se você pôs uma chave) e as capas do libretro no GitHub. Esses serviços recebem o nome ou o código do jogo, e o seu IP, como em qualquer site.
- Uma vez por dia, ele pergunta ao GitHub se há uma versão nova. Nada seu é enviado; o GitHub só recebe o seu IP. Dá para desligar em **Configurações → Atualizações**.
- Para não buscar capas sozinho, desligue **Baixar capas e informações automaticamente**.
- Senhas e chaves nunca vão para os logs.

## 12. Problemas comuns

| Problema | O que fazer |
|---|---|
| Um jogo não apareceu | Confira se está instalado e use **Procurar jogos**. Veja **Relatórios**. Se não resolver, use **Adicionar jogo** |
| Fica em "Iniciando" | Olhe o launcher: pode haver contrato, atualização ou login esperando. Depois clique em Jogar de novo |
| O jogo abre mas o tempo não conta | Página do jogo → **Corrigir caminho…** e escolha o `.exe` do jogo |
| "Não encontrado" | O jogo foi desinstalado ou o disco está desconectado |
| Sem capa | Use **Buscar capas e informações** na página do jogo ou configure o SteamGridDB |
| ROM não apareceu | Confira a pasta e a extensão no cartão do emulador e use **Procurar ROMs** |
| O controle não funciona | Confira se ele está no modo Xbox/XInput |
| A TV não acha o PC | Veja se estão na mesma rede e se o Sunshine está aberto; use **Diagnosticar rede** |
| Imagem travando na TV | Use cabo e diminua a taxa de bits no Moonlight |

Não resolveu? Abra uma [Issue](https://github.com/Liondarkz/noru-game-hub/issues) dizendo a versão do NORU, o que você fez e o que aconteceu. Se anexar o log (**Configurações → Abrir pasta de logs**), confira antes se não há nada pessoal nele: ele contém nomes de pastas do seu PC.
