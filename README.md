<p align="center"><img src="docs/logo-512.png" alt="Preflight" width="128"></p>

<h1 align="center">Preflight</h1>

<p align="center">Três monitores, HOTAS, head tracking e volantes, prontos antes de cada jogo.</p>

<p align="center"><a href="docs/README.en.md">English</a></p>

**Download:** https://github.com/hubertdungen/preflight/releases

**Código:** https://github.com/hubertdungen/preflight

O Preflight é um launcher para Windows. Escolhes o jogo e carregas em Play.
Ele põe os monitores laterais no modo certo, escreve a resolução larga no
ficheiro de configuração do jogo, arranca o OpenTrack e espalha a janela pelos
três ecrãs. Quando sais, repõe tudo como estava.

<p align="center"><img src="docs/media/preflight-tour.webp" alt="Preflight em 40 segundos: biblioteca, verificação do PC, problemas conhecidos e ecrã de lançamento" width="860"></p>

<p align="center"><sub>Vídeo em MP4: <a href="https://github.com/hubertdungen/preflight/releases/latest">página do release</a></sub></p>

## O que faz

- **Triple screen sem NVIDIA Surround.** Uma janela de 7680×1440 sobre três
  monitores, mesmo com laterais 1080p (através de DSR/DLDSR). Os laterais só
  mudam de modo enquanto jogas.
- **Head tracking.** Arranca o OpenTrack com o jogo e o perfil certo
  (TrackIR/freetrack, UDP ou mouse-look).
- **Guia de configuração.** Em cada jogo e no menu ⋯: PS Eye, seleção da
  câmara, FPS medidos, exposição, iluminação, calibração e curvas. Explica
  como testar cada etapa, sem alterar os perfis nem instalar drivers.
- **Pedais + joystick (opcional).** Nas páginas de voo/espaço, *Pedals + stick…*
  combina um comando principal absoluto com correções finas, temporárias ou
  relativas. Tem cartões por comando, deteção de eixos e pré-visualização.
  Desligado por defeito, por jogo. A saída analógica requer **vJoy x64 já
  instalado**; o Preflight não instala esse driver. A pré-visualização funciona
  sem ele. A saída vJoy e o comportamento em voo continuam **experimentais,
  por validar em cada jogo**. Liga apenas o eixo virtual ao leme no jogo e
  limpa as duas atribuições físicas de leme, mantendo os restantes controlos.
- **Sugerir um jogo.** Menu ⋯ › *Suggest a game…*: nome, motivo, funcionalidades
  e link. Abre um rascunho no GitHub para rever e enviar; não publica nem anexa
  diagnósticos automaticamente.
- **Controlos plug and play.** Deteta volantes, pedais, shifters, HOTAS,
  FarmStick, button boxes e comandos assim que os ligas. Diz logo se o jogo os
  suporta, se o Preflight os torna compatíveis ou se o Steam Input é a melhor
  opção.
- **Volantes.** Passos por marca (MOZA, Logitech, Thrustmaster, Fanatec e
  outras) para cada jogo. Guarda e repõe a configuração do volante e os
  bindings.
- **Joystick → teclas (opcional).** No SnowRunner e no RoadCraft, que não leem
  joysticks, o stick, o throttle ou a button box funcionam como teclas e rato
  (câmara, guincho, grua), a partir de um mapa de teclas que podes editar.
- **Força de centragem no volante (opcional).** No Arma 3 e nos veículos de
  terra do Elite Dangerous, Star Citizen e War Thunder, que não mandam força
  ao volante, o Preflight segura uma mola e um amortecimento leves. Ainda não
  testada num volante real.
- **Problemas conhecidos.** Os bugs mais reportados de cada jogo, com links
  para as fontes (Steam, fóruns oficiais, fabricantes). Cada um diz se o
  Preflight corrige (✓), corrige em parte, se se resolve em alguns passos ou
  se ainda não há solução. Primeiro aparecem os que afetam o que tens ligado.
- **Esconder joysticks.** Com o HidHide, esconde dos jogos os controladores
  que os confundem.
- **Ecrã de lançamento.** Mostra cada passo enquanto o jogo arranca e tem um
  botão para parar e repor tudo.
- **Backups.** Antes de mudar um ficheiro de um jogo, guarda uma cópia em
  `%LOCALAPPDATA%\Preflight\backups`.

<p align="center"><img src="docs/screenshots/known-issues.png" alt="Página do SnowRunner com a verificação do PC e os problemas conhecidos" width="860"></p>

<p align="center"><img src="docs/screenshots/launch.png" alt="Ecrã de lançamento do SnowRunner com os passos" width="860"></p>

## Jogos

| Jogo | Triple screen | Head tracking | Notas |
|---|---|---|---|
| War Thunder | ✓ [War Thunder Triple Screen](https://github.com/hubertdungen/war-thunder-triple-screen) | TrackIR | Compatível com o BattlEye: só o ficheiro de configuração e APIs normais de janelas |
| X4: Foundations | ✓ [X4 Triple Screen](https://github.com/hubertdungen/x4-triple-screen) | TrackIR | |
| Star Citizen | ✓ [Star Citizen Triple Screen](https://github.com/hubertdungen/star-citizen-triple-screen) | TrackIR | Compatível com o Easy Anti-Cheat: não toca no processo do jogo |
| Shadows of Doubt | ✓ [DoubtSpan](https://github.com/hubertdungen/doubtspan) | | |
| SpaceBourne 2 | ✓ [SB2 HOTAS](https://github.com/hubertdungen/SpaceBourne2-HOTAS) | UDP | HOTAS/HOSAS e head tracking através da bridge |
| Elite Dangerous | experimental | TrackIR | HOTAS nativo |
| SnowRunner | experimental, imagem completa | mouse-look (experimental) | Volantes. Um pequeno ajudante (`version.dll`) faz o jogo ver a fila inteira como um só monitor, só durante a sessão. O MSAA passa a TAA na sessão. Joystick → teclas opcional |
| RoadCraft | experimental | mouse-look (experimental) | Volantes. Joystick → teclas opcional |
| Arma 3 | experimental | TrackIR | Compatível com o BattlEye. Força de centragem no volante opcional |
| Assetto Corsa | experimental, vista triple do próprio jogo | TrackIR | Volantes. Cada corrida lançada do launcher fica espalhada até fechares o launcher. Ainda não testado num jogo real |
| Wreckfest | experimental, uma vista larga | mod da comunidade (UDP), instalado pelo Preflight | Volantes: o Preflight junta a base ao `customWheels.json` antes de cada arranque (o MOZA R5 precisa disso para ter force feedback). O ajudante `version.dll` faz o jogo ver a fila como um só monitor. Sem anti-cheat. Ainda não testado num jogo real |
| Wreckfest 2 | experimental (acesso antecipado), o ajudante `version.dll` | mod da comunidade (UDP), instalado pelo Preflight | Volantes com force feedback nativo; o MOZA configura-se à mão uma vez. O jogo tem um menu Triple Screen escondido que pode aparecer com a largura da fila. Desde o Content Update 10 os servidores verificam clientes modificados: experimenta o triple offline primeiro. Ainda não testado num jogo real |
| DiRT Rally 2.0 | experimental, uma vista larga, HUD no centro | TrackIR | Volantes: o Preflight junta a base ao `device_defines.xml` antes de cada arranque (sem isso não há force feedback). Tem VAC: o Preflight não põe nenhum DLL, só edita ficheiros de definições e move a janela. Ainda não testado num jogo real |
| Euro Truck Simulator 2 | experimental | TrackIR | Volantes. Ainda não testado num jogo real |
| American Truck Simulator | experimental | TrackIR | Volantes. Ainda não testado num jogo real |
| DCS World | experimental | TrackIR | Configuração de 3 monitores com os menus no centro. Ainda não testado num jogo real |
| Microsoft Flight Simulator 2020 | multi-janela do próprio jogo | TrackIR | Guarda e repõe o teu layout multi-janela. Ainda não testado num jogo real |
| Microsoft Flight Simulator 2024 | multi-janela do próprio jogo | TrackIR | Igual ao 2020. Ainda não testado num jogo real |

**Experimental** quer dizer que o Preflight escreve a resolução larga no
ficheiro do jogo e espalha a janela sem bordas pelos três ecrãs, sem uma
ferramenta dedicada.

Outros jogos do Steam: menu ⋯ › *Add your own game (games.json)*. Ficam com
Play e um triple screen experimental.

**Desempenho em triple screen:** o jogo desenha a fila inteira, por exemplo
7680×1440, cerca de 3× os pixels de um monitor 1440p. O Preflight diz-te isto
antes de o jogo arrancar. O que pesa mais é o anti-aliasing: MSAA e
supersampling crescem com a largura, e TAA ou FXAA são leves. Baixa-o primeiro,
e depois as sombras e a distância de visão.

## Joystick para gruas e braços mecânicos

No SnowRunner e RoadCraft, a opção é individual por jogo e desligada por defeito.
Em **Joystick crane controls…**, escolhe um comando e usa **Detect** junto de cada
ação: prime um botão, move um eixo (incluindo torção/yaw) ou o POV. Clica no campo
da tecla e prime a tecla usada no jogo. Também podes acrescentar ações próprias.

As sugestões da garra do SnowRunner incluem agarrar/largar, estabilizadores e
controlos do modo de grua; confirma as teclas no HUD da máquina. Ações novas não
recebem um botão físico automaticamente. São comandos de teclado digitais,
não uma emulação analógica de FarmStick.

Podes editar com o jogo aberto: Guardar carrega o novo mapa e Cancelar retoma o
anterior, mantendo a opção ativa se já estava ligada. O leitor retoma pausado:
volta ao modo de grua do jogo, prime o botão de ativar/pausar escolhido e centra
o manche. Sair da janela do jogo ou desligar o comando pausa e liberta as teclas.
A seleção de mudanças por joystick permanece em investigação.

## Requisitos

- Windows 10 ou 11, 64 bits. O .NET Framework 4.8 já vem com o Windows.
- Para triple screen: três monitores em fila, escala do Windows a 100% nos
  três. Com laterais 1080p e centro 1440p, ativa no painel da NVIDIA o fator
  DSR/DLDSR que dá 2560×1440 aos laterais. Não é preciso NVIDIA Surround.
- Opcional: [OpenTrack](https://github.com/opentrack/opentrack) para head
  tracking, [HidHide](https://github.com/nefarius/HidHide) para esconder
  joysticks (o Preflight oferece-se para o instalar).

## Instalação

1. Descarrega `Preflight.exe` da [página de releases](https://github.com/hubertdungen/preflight/releases).
2. Abre-o. O exe não está assinado, por isso o Windows pode mostrar o
   SmartScreen: *Mais informações* › *Executar mesmo assim*.
3. No menu ⋯, *Add Preflight to the Start menu* copia-o para
   `%LOCALAPPDATA%\Programs\Preflight` e cria o atalho. Não precisa de
   administrador.

As ferramentas de cada jogo são descarregadas dos releases do GitHub na
primeira vez que fazes Play, e verificadas com SHA-256. *Check for updates*
procura versões novas do Preflight e das ferramentas.

## Segurança

- Não injeta DLLs nos jogos, não lê nem escreve memória e não tenta contornar
  anti-cheats. Usa os ficheiros de configuração normais e as APIs de janelas do
  Windows.
- Exceções, ambas em jogos single-player: o X4 Triple Screen carrega um hook de
  janela no X4, e o SB2 HOTAS instala um mod UE4SS no SpaceBourne 2.
- Cada ficheiro alterado tem backup e é reposto no fim. Se o PC desligar a meio,
  o Preflight repõe tudo na próxima vez que abre.
- Nenhum programa independente pode garantir o que um anti-cheat decide. Lê o
  código antes de usar em jogos online.

## Dados

Tudo fica em `%LOCALAPPDATA%\Preflight`: definições, logs, backups, ferramentas
e capas. O menu ⋯ abre essa pasta e o log desta sessão. Há um log por sessão,
apagado ao fim de 14 dias (no máximo 40 ficheiros e 20 MB).

**Algo correu mal?** Menu ⋯ › **Report a problem…** guarda um zip no Ambiente
de trabalho com os logs recentes, as definições e a lista de monitores, jogos e
ferramentas, sem o teu nome de utilizador do Windows, o nome do PC nem o número
da conta Steam. Abre uma [issue](https://github.com/hubertdungen/preflight/issues/new),
conta o que aconteceu e arrasta o zip para lá.

## Compilar

```powershell
cd src
dotnet build -c Release
bin\Release\Preflight.exe --self-test report.txt
```

Para verificar apenas os cinco testes simulados de grua, ciclo do mapper,
OpenTrack e aviso HyperX, sem enumerar dispositivos nem enviar comandos:

```powershell
bin\Release\Preflight.exe --self-test-synthetic report-synthetic.txt
```

O self-test completo confirma as escritas e reposições de cada ficheiro de configuração
e o catálogo de problemas conhecidos.

## Pesquisa

As fontes dos problemas conhecidos, dos volantes e dos jogos novos estão em
[docs/research](docs/research).

## Licença

[MIT](LICENSE). Os jogos, marcas e capas pertencem aos respetivos donos. As
capas são lidas do Steam e dos launchers no teu PC; não vêm com o Preflight.

<p align="center"><a href="https://dlforge.dungenlabs.com"><picture><source media="(prefers-color-scheme: dark)" srcset="docs/branding/dlforge-logo-negative.svg"><img src="docs/branding/dlforge-logo.svg" alt="DL Forge" width="120"></picture></a></p>
