# Barohaka

[English](README.md)

Um mod de Barotrauma para jogar no estilo operações especiais: visão noturna que mostra tudo o que está vivo no escuro,
informações sobre a missão, mapa tático, um sonar que enxerga mais longe e assistência de mira para torretas e armas de
fogo.

Ele também tem um menu de itens e loadouts no F3, feito para treino (montar exercícios, testar armas e equipamentos). Vem
desligado e não é para ser usado em partidas de verdade.

Para Barotrauma 1.15.38.1 no Windows e no Linux. Os outros jogadores não precisam do mod.

## O que ele faz

**Visão noturna (F).** Clareia o escuro em verde e contorna todo ser vivo pela relação: hostil, neutro ou aliado. Corpos
aparecem em cinza. Perigos como fontes hidrotermais, esporos e gás ficam marcados, junto com minerais e ovos, e um
painel pequeno mostra os hostis à vista e o quanto você está exposto à luz. Com o visor ligado você também tem:

- um laser infravermelho nas armas de fogo, que termina onde o seu tiro vai parar e fica vermelho quando há um aliado
  na frente;
- traçantes nos tiros em voo;
- contagem regressiva e raio de explosão sobre granadas armadas, um aviso quando você está dentro dele, e o caminho que
  o seu arremesso vai fazer antes de você soltar;
- alvos de missão marcados onde estão de verdade (itens a recuperar, minerais, ninhos, monstros e pessoas a eliminar,
  reféns, pontos a escanear), bombas armadas com o tempo restante, passageiros ou prisioneiros que vão se rebelar e, se
  o servidor tiver o mod, os traidores da rodada.

**Assistência de mira.** Torretas e armas de fogo mostram onde apontar para acertar um alvo em movimento. O **Mouse4**
trava no alvo mais perto do cursor e mantém a arma nele; quem atira é sempre você. Em criaturas, ela mira no ponto
fraco para a munição carregada. Quando o tiro não tem como acertar, ela diz o motivo: obstruído, o seu próprio casco na
frente, fora de alcance, recarregando e por aí vai. Ela sabe quais paredes param mesmo o tiro, então dá para atirar por
um rombo ou por uma escotilha aberta.

**Mapa tático (M).** Um mapa no canto da tela com o terreno, as salas do seu submarino (água, fogo, rombos, portas), a
tripulação, os contatos, corpos, perigos, objetivos e tiros em voo. O **N** muda o alcance e a roda do mouse dá zoom. O
sonar mostra o mesmo quadro, mais longe que o alcance do jogo e sem esperar o ping. Setas na borda da tela apontam
ameaças por perto que você não está vendo.

**Câmera livre (F4).** Leva a visão para qualquer lugar do mapa enquanto o personagem fica parado, com uma marca em cada
submarino. Um menu rápido no topo muda a visão e as marcações.

**Hostilidade.** Aliados que te atacam ficam marcados como hostis: por 20 segundos depois de um golpe só, caso tenha
sido acidente, e pelo resto da rodada se continuarem. NPCs amigáveis que apontam a arma para você ou vêm te prender
também viram hostis. Tratamento médico, faísca de maçarico e briga com monstro por perto não contam. O menu da câmera
livre perdoa todo mundo de uma vez.

**Menu de treino (F3).** Vem desligado; ligue nas configurações quando quiser treinar. Gere qualquer item (de mods
também) no inventário ou posicione no mundo, e salve o seu equipamento inteiro em loadouts para equipar com um clique.
No multiplayer só funciona com o mod no servidor e com a permissão do dono.

## Instalação

### Como mod (Windows e Linux)

Inscreva-se no Barohaka na Oficina da Steam, ou baixe o `Barohaka-<versão>.zip` em
[Releases](https://github.com/dahaka637/barohaka/releases) e extraia na pasta `LocalMods` do jogo. Depois ative o
Barohaka na lista de mods do jogo. Na primeira vez o jogo pede para você permitir o código do mod; é normal, é um mod
em C#.

### Embutido no jogo (só Linux)

O outro jeito, para Linux, coloca o Barohaka dentro do próprio jogo, fora da lista de mods. Você precisa do
[.NET 10 SDK](https://dotnet.microsoft.com/download), de git e de bash.

1. Verifique os arquivos do jogo na Steam (Propriedades → Arquivos instalados → Verificar).
2. Feche o jogo e qualquer servidor e, num terminal:
   ```bash
   cd ~/.local/share/Steam/steamapps/common/Barotrauma/LocalMods
   git clone https://github.com/dahaka637/barohaka.git
   cd barohaka
   ./barohaka install
   ```

Para atualizar: `git pull && ./barohaka install`. Para remover: `./barohaka restore` e depois apague a pasta. Quando a
Steam atualizar o jogo, verifique os arquivos de novo e rode `./barohaka baseline` e `./barohaka install`.

Use um jeito ou o outro. Se os dois estiverem lá, a cópia embutida roda e a da lista de mods fica desligada.

Mods de conteúdo funcionam junto com o Barohaka; o LuaCs não funciona com a cópia embutida.

## Teclas

| Tecla | O que faz |
|---|---|
| F | Liga e desliga a visão noturna |
| Ctrl+L | Visão normal, luz total, visão noturna |
| Mouse4 | Trava de mira |
| M / N | Mapa / alcance do mapa |
| F4 | Câmera livre |
| F3 | Menu de treino (quando ligado) |

O resto fica nas Configurações, na aba do Barohaka (o ícone de mira). Lá dá para trocar o botão da trava e a tecla da
visão noturna. Os textos seguem o idioma do jogo, doze idiomas ao todo.

## Multiplayer

O mod funciona em qualquer servidor. Algumas coisas precisam do Barohaka no servidor também (hospedar pelo jogo conta,
porque usa a mesma instalação):

- a câmera livre enxergar toda a área em volta dela, e não só perto do seu personagem;
- os traidores da rodada, para o dono ou para quem recebeu `f3intel`;
- o menu F3, para o dono ou para quem recebeu `f3spawn` e `f3loadout`.

A trava de mira, os contornos e as informações são vantagens de verdade. Jogue com quem sabe que você está usando e
respeite as regras dos outros servidores.

## Se algo der errado

Digite `barohaka` no console do jogo para ver o que está rodando e por que algo está desligado. `barohaka reset` religa
o que parou. Depois de uma atualização do jogo, o mod se desliga sozinho até ser atualizado; o jogo continua
funcionando.

## Licença

[MIT](LICENSE). Projeto de fã, não oficial, sem vínculo com a FakeFish, a Undertow Games ou a Daedalic Entertainment. As
notas para desenvolvedores ficam em [docs](docs/).
