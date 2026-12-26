# NORU GAME HUB guide

[Português](GUIA.md) · **English**

How NORU works and how to set up each part.

> **The app itself is only in Portuguese for now.** This guide gives each button's name exactly as you see it on screen, followed by its meaning in English.

1. [Install](#1-install)
2. [First launch](#2-first-launch)
3. [Add games to your library](#3-add-games-to-your-library)
4. [Play and track time](#4-play-and-track-time)
5. [Covers and game details](#5-covers-and-game-details)
6. [Emulators and ROMs](#6-emulators-and-roms)
7. [Big Picture: controller and TV](#7-big-picture-controller-and-tv)
8. [Play on your TV over the network](#8-play-on-your-tv-over-the-network)
9. [Settings](#9-settings)
10. [Your data, backups and updates](#10-your-data-backups-and-updates)
11. [Privacy](#11-privacy)
12. [Troubleshooting](#12-troubleshooting)

## 1. Install

You need Windows 10 (version 2004) or later, 64-bit. You don't need to install .NET.

Download from [Releases](https://github.com/Liondarkz/noru-game-hub/releases/latest):

| File | How to use it | Where your data goes |
|---|---|---|
| `...-instalador.exe` (installer) | Open it and follow the steps. It doesn't ask for administrator rights and adds a Start menu shortcut. | `%LOCALAPPDATA%\NORU` |
| `...-portatil.zip` (portable) | Extract the whole folder and open `NoruGameHub.exe`. | The `Data` folder next to the program |

**"Windows protected your PC":** this appears because NORU isn't digitally signed yet. If you downloaded it from this page, click **More info → Run anyway**.

To check your download, compare the result of this command with `SHA256SUMS.txt` from the same release:

```powershell
Get-FileHash .\NORU-GAME-HUB-0.13.0-instalador.exe
```

## 2. First launch

![Home screen](images/inicio.jpg)

When it opens, NORU finds your installed games by itself and downloads their covers. You don't need to sign in to anything.

The menu on the left:

| Page | What it's for |
|---|---|
| **Início** (Home) | Continue playing and recently added |
| **Minha Biblioteca** (My Library) | All your games, with search and filters |
| **Emuladores** (Emulators) | Emulators and ROM folders |
| **Favoritos** (Favorites) / **Recentemente jogados** (Recently played) | Shortcuts to part of your library |
| **Jogar na TV** (Play on TV) | Streaming with Sunshine and Moonlight |
| **Downloads** | Queue of covers and game details |
| **Configurações** (Settings) | Appearance, scanning, covers and logs |
| **Big Picture (TV)** | Full screen for controllers (F11) |

## 3. Add games to your library

![Library](images/biblioteca.jpg)

**Store games.** NORU finds installed games from Steam, Epic, GOG, Ubisoft, EA, Battle.net, Xbox, Riot and Rockstar.

- It scans when it opens, if the last automatic scan was more than 6 hours ago. To scan right away: **Minha Biblioteca → Procurar jogos** (Find games).
- While NORU is open, a **Steam** game shows up seconds after it finishes installing. For other stores, use **Procurar jogos**.
- Games you own but haven't installed don't appear.

**Suggestions.** In **Minha Biblioteca** (My library), NORU shows programs that look like games and aren't on the list yet, based on your shortcuts and on the games Windows itself has recognized. Click **Adicionar** (Add) or **Não é jogo** (Not a game; it won't be suggested again). **Agora não** (Not now) hides the list until you open NORU again. Nothing is added without your click.

**A single standalone game.** **Minha Biblioteca → Adicionar jogo** (My library → Add game) lists the shortcuts on your desktop and Start menu: find the game and click **Adicionar** (Add). If it isn't there, use **Escolher outro arquivo…** (Choose another file) and pick the `.exe`.

**A game with its own launcher** (such as Genshin Impact). Add it the same way: NORU opens the launcher and you press Play there. To count time only while the game is open, go to the game's page → **Instalações → Opções de inicialização…** (Installations → Launch options) and choose the game's executable. Otherwise, time with the launcher open counts too.

**A folder of standalone games.** **Configurações → Biblioteca → Adicionar pasta…** (Add folder). Each subfolder becomes a game. NORU never scans your whole disk.

**"Confirmar" (Confirm) on a cover.** NORU wasn't sure this is a game. Open its page and click **É um jogo** (It's a game), or remove it.

**Remove.** On the game's page, **Remover da biblioteca…** (Remove from library). This only takes it off the list: nothing is deleted from your disk. To bring it back: **Configurações → Restaurar jogos removidos** (Restore removed games).

## 4. Play and track time

![Game page](images/jogo.jpg)

- Hover over a cover and click the **round button** in the middle to play.
- In **Minha Biblioteca**, clicking outside the button opens the game's page. In **Início**, clicking the cover plays the game; the title and **ⓘ** open its page.

Games open through the store's official launcher, which must be installed and signed in. NORU then looks for the game's process:

| What you see | What it means |
|---|---|
| **Iniciando** (Starting) | NORU asked for the game and is waiting for it to appear |
| **● Rodando** (Running) | The game was seen open and time is being counted |
| **Voltar ao jogo** (Back to game) | Brings the open game to the front without starting another copy |
| **Contar tempo** (Track time) | The game was already open; click to count from now on |
| **Parar de esperar** (Stop waiting) | Stops waiting. It doesn't close anything |

Closing NORU doesn't close your game.

**Arguments, working folder or administrator:** game page → **Instalações → Opções de inicialização…** (Installations → Launch options). Only for games NORU opens directly from their `.exe`; for store games, set these in the launcher.

## 5. Covers and game details

NORU first uses images Steam already keeps on your PC, then the public Steam store. No account needed.

For games outside Steam, a free **SteamGridDB** key helps a lot:

1. Create an account at [steamgriddb.com](https://www.steamgriddb.com).
2. Open [Preferences → API](https://www.steamgriddb.com/profile/preferences/api) and generate a key.
3. In NORU: **Configurações → Capas e metadados** (Covers and metadata), paste the key and click **Verificar e salvar** (Verify and save).
4. In **Downloads**, click **Buscar arte que falta** (Get missing art).

Don't show your key to anyone. NORU stores it encrypted by Windows.

**Wrong cover?** On the game's page, use **Corrigir identificação** (Fix match) and pick the right game, **Capas alternativas (SteamGridDB)** (Alternative covers) or **Capa do computador…** (Cover from your computer).

Game descriptions are downloaded in Brazilian Portuguese.

## 6. Emulators and ROMs

![Emulators](images/emuladores.jpg)

NORU organizes and launches; it does **not** include emulators, ROMs, BIOS files or keys. Use copies of games and consoles you own.

| Console | Emulator | Accepted files |
|---|---|---|
| PlayStation 2 | [PCSX2](https://pcsx2.net) | `.iso` `.chd` `.cso` `.bin` `.zso` `.gz` `.elf` |
| Wii U | [Cemu](https://cemu.info) | `.wua` `.wud` `.wux` `.rpx` `.elf` |
| Super Nintendo | [Snes9x](https://www.snes9x.com), [bsnes](https://github.com/bsnes-emu/bsnes) | `.sfc` `.smc` `.zip` `.7z` |
| Super Nintendo and PS2 | [RetroArch](https://www.retroarch.com), with the core installed in it | The console's (for PS2, only `.iso` `.chd` `.cso` `.bin`) |

Step by step:

1. Install the emulator from its official site and open it once to set up video, controller and, for PCSX2, the BIOS.
2. In NORU: **Emuladores → Procurar emuladores** (Find emulators). If it isn't found, use **Adicionar emulador…** (Add emulator) and choose its `.exe`.
3. On the emulator's card, click **Adicionar pasta de ROMs…** (Add ROM folder).
4. Click **Procurar ROMs** (Find ROMs). The games join your library like any other, with covers and play time.

**More than one emulator for a console:** choose with **Tornar padrão** (Make default). To change it for one game only, open its page → **Emulação → Usar neste jogo** (Emulation → Use for this game).

**Arguments:** they come ready to use. If you need to change them, `{rom}` is the game file and `{emuDir}` is the emulator's folder. PCSX2, for example, uses `-batch -fullscreen -- {rom}`.

Only PCSX2 has been confirmed with a real game. If another emulator doesn't open your game, adjust the arguments and tell us in Issues.

## 7. Big Picture: controller and TV

![Big Picture, for controllers and TV](images/big-picture.jpg)

Open it with **F11** or the **Big Picture (TV)** button. It works with XInput controllers (Xbox and similar).

| Action | Controller | Keyboard |
|---|---|---|
| Move | D-pad or left stick | Arrow keys |
| Open | A | Enter |
| Back | B | Esc |
| Favorite | X | F |
| Details | Y | I |
| Menu | Menu (Start) | M |
| Cover size | View (Select) | V |
| Change section | LB / RB | Q / E |
| NORU's menu over any screen | Hold View + Menu (Select + Start) for 1 second | — |

To change buttons, go to the **Controle** (Controller) section, choose an action and press the new button.

**PlayStation controllers:** NORU can't read them directly. You need a program that makes them appear as an Xbox controller.

**Always start in full screen:** in the **Controle** section, set **Abrir o NORU no Big Picture** (Open NORU in Big Picture) to Sim (Yes).

Games installed while Big Picture is open appear the next time you open it.

### Controller in the normal window

The controller also works outside Big Picture while NORU's window is in front. The first press only shows the outline of the selected item.

| Action | Controller |
|---|---|
| Move | D-pad or left stick |
| Choose | A |
| Go back; on a main page, go to the side menu | B |
| Game page | Y |
| Change section | LB / RB |
| Open Big Picture | Menu (Start) |

To type in a field or pick files in Windows' own dialogs, use a keyboard or the mouse mode below.

### Fix problems from the sofa

**NORU's menu:** hold **View + Menu** for 1 second, in any game or screen. From there you can return to the game, go to Big Picture, switch windows, use the controller as a mouse or close a frozen game. NORU always asks before closing anything and only forces it if you choose to. NORU must be running; the tray is fine. To turn it off: **Configurações → Controle** (Settings → Controller).

**Moonlight's mouse (on the TV):** works even when NORU is closed. Turn it on once, before streaming: **Moonlight → Settings → Input → Virtual mouse**.

| While streaming, in Moonlight TV | Controller |
|---|---|
| Turn the mouse on or off | LB + right stick click, then release |
| Move / click / right-click | Right stick / LT / RT |
| Moonlight's menu (keyboard, disconnect, quit game) | LB + RB + View + Menu, then release |

NORU's mouse has no effect on programs running as administrator, because Windows blocks it. Use Moonlight's there.

## 8. Play on your TV over the network

Your PC runs the game, **Sunshine** streams it and **Moonlight** shows it on the TV. NORU helps you set it up, but both are separate programs that you install yourself.

> This is the newest part and still needs testing on different TVs.

**Before you start:** the PC and TV must be on the same network, ideally both **wired**. Wi-Fi is the most common cause of lag and stutter.

### On the PC

1. Install [Sunshine](https://github.com/LizardByte/Sunshine).
2. Open `https://localhost:47990`. Your browser warns about the certificate because it comes from your own PC; you can continue. Create a username and password.
3. In NORU, open **Jogar na TV** and enter them under **Conexão do NORU com o Sunshine → Conectar** (NORU's connection to Sunshine → Connect).

### On the TV

| TV | How to get Moonlight |
|---|---|
| Android TV / Google TV | "Moonlight Game Streaming" on the Play Store |
| LG (webOS) | [Moonlight TV](https://github.com/mariotaku/moonlight-tv), a community app installed manually (below) |
| Samsung (Tizen) | Community version only; an HDMI device is easier |
| Others | Use an HDMI device such as Google TV Streamer, NVIDIA Shield or Apple TV 4K |

On LG:

1. Create an LG Developer account, install the **Developer Mode** app on the TV and turn developer mode on.
2. On the PC, install [webOS Dev Manager](https://github.com/webosbrew/dev-manager-desktop) and add the TV using the IP and passphrase shown in the app.
3. Download the Moonlight TV `.ipk` and install it with Dev Manager.
4. Developer mode expires. Renew it in the app, or Moonlight disappears from the TV.

### Connect them

1. Under **Sua TV** (Your TV), fill in the system, IP and connection type, then click **Salvar TV** (Save TV).
2. Open Moonlight on the TV and choose your PC. Enter the PIN in NORU under **Parear a TV → Enviar PIN** (Pair the TV → Send PIN).
3. Under **Jogos no Moonlight** (Games in Moonlight), choose **Favoritos** (Favorites) or **Todos os jogos instalados** (All installed games) and click **Sincronizar com o Sunshine** (Sync with Sunshine). The "NORU" app opens Big Picture.
4. In Moonlight, use 1080p, 60 FPS, HEVC (or H.264 if your TV doesn't support it) and 30 Mbps. On a 100 Mbps port, stay at 40 or below.
5. Use **Diagnosticar rede** (Diagnose network) to check. On a wired network, under 2 ms with no loss is normal.

**Monitor above 60 Hz?** In **Jogar na TV → 4. Perfil** (Play on TV → 4. Profile), click **Igualar o monitor à TV…** (Match the monitor to the TV). While streaming, Sunshine switches the monitor to the rate the TV asked for, and puts it back when the TV disconnects. Restart Sunshine after applying it. The button only shows up when there is something to adjust.

> **"Aplicar configuração recomendada…" (Apply recommended settings) only appears with an AMD graphics card.** With NVIDIA or Intel there is nothing to set up: Sunshine already picks the encoder by itself. If you applied it in version 0.8.0 without an AMD card, set the *encoder* back to automatic in Sunshine's web panel.

If you move NORU to another folder, or switch from portable to installed, sync again.

## 9. Settings

![Settings](images/configuracoes.jpg)

After changing something, click **Salvar configurações** (Save settings) at the bottom of the page.

| Option | Meaning | Default |
|---|---|---|
| Procurar jogos novos ao iniciar o NORU | Look for new games when NORU starts | On |
| Adicionar jogos da Steam assim que terminarem de instalar | Add Steam games as soon as they finish installing | On |
| Procurar periodicamente enquanto o NORU estiver aberto | Scan from time to time while NORU is open | Off |
| Intervalo mínimo entre varreduras automáticas | Minimum time between automatic scans | 6 hours |
| Baixar capas e informações automaticamente | Download covers and details automatically | On |
| Procurar jogos de outros launchers no catálogo da Steam | Look up other launchers' games in the Steam catalog | On |
| Mostrar a abertura com a logo | Show the logo intro | Off |
| Fundo animado | Animated background (stops while NORU isn't in front) | On |
| Reduzir animações | Reduce animations | Off |
| Avisar quando sair uma versão nova do NORU | Tell me when a new NORU version comes out | On |
| Ao fechar a janela, deixar o NORU na bandeja | Keep NORU in the tray when the window is closed | Off |
| Ao minimizar, mandar o NORU para a bandeja | Send NORU to the tray when minimized | Off |

**Tray:** the area next to the clock. Click the NORU icon to come back; right-click it to open Big Picture or choose **Sair** (Exit). Windows may keep the icon behind the **^** arrow.

## 10. Your data, backups and updates

**Where it is:** **Configurações → Abrir pasta de dados** (Open data folder).

**Backup:** close NORU and copy the whole data folder. Your SteamGridDB key and Sunshine password are encrypted for your Windows user; on another PC, enter them again.

**Update:** when a new version comes out, a button such as **Versão 0.13.0 disponível** (Version 0.13.0 available) appears at the bottom of the menu. Click it to see what's new. Your games and play time are kept.

- **Installer:** click **Atualizar agora** (Update now). NORU downloads the file, checks that it matches the published one, closes, installs it and opens again.
- **Portable:** click **Abrir página de download** (Open download page), extract the new version and, with NORU closed, copy your old `Data` folder into it.

Nothing is installed without your click, and the notice doesn't appear during a game. **Agora não** (Not now) hides it until you open NORU again. To check right away or turn the notice off, use **Configurações → Atualizações** (Settings → Updates).

**Coming from 0.8.0:** it doesn't have the notice yet. Download the new version from Releases once: close NORU and run the installer over it, or copy the `Data` folder for the portable version.

**Uninstall:** from Windows, under Installed apps. Your library stays in `%LOCALAPPDATA%\NORU`; delete that folder if you no longer want it. Your games aren't touched.

## 11. Privacy

- NORU has no accounts, ads or data collection. Your library stays on your PC.
- To get covers and descriptions, it contacts Steam, SteamGridDB (if you added a key) and libretro's covers on GitHub. These services receive the game's name or ID, and your IP address, like any website.
- Once a day, it asks GitHub whether there is a new version. None of your data is sent; GitHub only receives your IP address. You can turn this off in **Configurações → Atualizações** (Settings → Updates).
- To stop automatic cover lookups, turn off **Baixar capas e informações automaticamente**.
- Passwords and keys never go into the logs.

## 12. Troubleshooting

| Problem | What to do |
|---|---|
| A game didn't appear | Check that it's installed and use **Procurar jogos**. See **Relatórios** (Reports). If that fails, use **Adicionar jogo** |
| Stuck on "Iniciando" | Look at the launcher: an agreement, update or sign-in may be waiting. Then press play again |
| The game opens but time isn't counted | Game page → **Corrigir caminho…** (Fix path) and choose the game's `.exe` |
| "Não encontrado" (Not found) | The game was uninstalled or its drive is disconnected |
| No cover | Use **Buscar capas e informações** (Get covers and details) on the game's page, or set up SteamGridDB |
| A ROM didn't appear | Check the folder and extension on the emulator's card, then use **Procurar ROMs** |
| The controller doesn't work | Check that it's in Xbox/XInput mode |
| The TV can't find the PC | Check that they're on the same network and Sunshine is running; use **Diagnosticar rede** |
| The picture stutters on the TV | Use a cable and lower the bitrate in Moonlight |

Still stuck? Open an [Issue](https://github.com/Liondarkz/noru-game-hub/issues) with your NORU version, what you did and what happened. If you attach the log (**Configurações → Abrir pasta de logs**), check it for personal information first: it contains folder names from your PC.
