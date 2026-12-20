<p align="center">
  <img src="https://github.com/user-attachments/assets/036eb2f8-eb08-48eb-84c0-d489eee89509" alt="Barohaka" width="800">
</p>

[English](README.md)

Barohaka é um mod de Barotrauma que adiciona um visor tático: equipamento de operações especiais com visão inteligente,
trava de mira para torretas e armas de mão e um mapa tático. É um plugin em C# para o sistema de plugins do próprio
jogo, feito para o Barotrauma 1.15.40.0, no Linux e no Windows, no singleplayer e no multiplayer.

## O visor

O visor tático Barohaka é um item vestido no slot do fone, com o rádio incluído. Tudo o que o mod faz é dele: tirou o
visor, nada roda.

- Visão inteligente (F): visão noturna, tudo que é vivo contornado através dela na cor da relação, perigos, minérios e
  ovos marcados.
- Vestido, com a visão inteligente ligada ou não:
  - visão aprimorada, um efeito que reduz a dispersão das armas de mão a um terço, soma 25 à perícia em Armas, o que
    firma e acelera as torretas, e 20 à perícia em Pilotagem, o que agiliza o leme e o piloto automático
  - laser infravermelho nas armas de mão, terminando onde o tiro acerta
- Com a visão inteligente ligada:
  - traçantes
  - tempo e raio de explosão das granadas armadas, e o trajeto do seu arremesso
  - alvos de missão, detonadores armados e rebeldes
- A trava de mira (Mouse4) para torretas e armas de mão, com a visão inteligente ligada ou não: marca de previsão,
  pontos fracos, qualquer parte do alvo que apareça por trás de uma parede, e o motivo quando o tiro não pode acertar.
- Mapa tático (M, N para o alcance): terreno, salas, água, fogo, brechas, portas, tripulação, contatos, objetivos. Numa
  torreta vira um mapa de tiro com a trajetória prevista. Com ele aberto, setas na borda da tela apontam ameaças por
  perto; setas que se cobririam viram uma só, com quantas são.
- Sonar: o mesmo quadro, mais largo que o do jogo, sem ping.
- Com o mod Real Sonar, os pings dele aparecem no mapa como uma onda fraca que contorna os cômodos que não alcançam
  e acende a água onde machucam.
- Os bots também o usam: um bot com o visor recebe o efeito e, numa torreta, mira com a previsão da trava (antecipação
  com o voo real do projétil, pontos fracos, metade a mais do alcance da torreta, nenhum tiro que vá errar), enquanto a
  IA do jogo continua escolhendo o alvo e a hora de atirar.
- Hostilidade como o jogo decide: NPCs que vêm para cima de você, e aliados que insistem em te atacar, ficam marcados
  como hostis; acidente e tratamento médico não contam.
- Opções rápidas no F4. Teclas e tamanho das marcas ficam em Configurações › Configurações de Mod › Barohaka.

Ele é obtido como o equipamento do próprio jogo:

| Onde | Desde | Reputação | Preço | Estoque |
|---|---|---|---|---|
| Armeiro (colônias, postos militares) | o começo | 25 | 3000 | um por loja na campanha inteira |
| Mercador militar (postos militares) | Espinhaço Europano | 40 | 2250 | repõe |

A reputação é com a facção que controla a estação. De vez em quando um visor aparece no armário de segurança de um
naufrágio, de um submarino pirata ou de um posto abandonado. Partidas de missão e PvP não têm lojas: o host pode
escolher o perk de desembarque "Visores Barohaka" (Arsenal, 3 pontos), com um visor a bordo para cada jogador.

## Instalação

Inscreva-se na Oficina da Steam, ou baixe o zip em [Releases](https://github.com/dahaka637/barohaka/releases) e extraia
em `LocalMods`. Ative o Barohaka na lista de mods.

No multiplayer o visor faz do mod conteúdo sincronizado: o servidor (hospedar pelo jogo conta) e cada jogador precisam
do Barohaka, na mesma versão. Quem não tem recebe a oferta da Oficina ao entrar. Num servidor sem ele, o jogo desliga o
mod durante a partida.

## Como funciona

**Mira.** A mira reproduz o modelo de voo do próprio jogo em vez de aproximá-lo: gravidade e arrasto por meio (um arpão
disparado de uma sala seca por uma brecha só cai enquanto está no ar), projéteis hitscan, a velocidade do próprio
lançador e o atraso de rede entre o cliente e o servidor. Um solucionador de interceptação dá a previsão. As criaturas
são antecipadas como fazem os filtros de rastreio: uma agarrada a um casco ou a uma parede, pelo que ela segura; uma
solta, pela velocidade com que a própria IA move o corpo, então o balanço dos membros não sacode a previsão. Numa
torreta, a trava dirige pela entrada de mira do jogo, o mesmo ângulo que o servidor recebe, então nada é disparado pelo
jogador. Uma arma na mão gira em torno do ombro, como o jogo gira. Os pontos fracos são escolhidos entre as partes à
vista, testadas com raios contra paredes, portas e outros corpos; entre pontos do mesmo corpo a mira se move num trajeto
de jerk mínimo.

**Visão.** A visão inteligente é desenhada dentro das passadas de renderização do jogo: o mapa de luz, contornos feitos
com o shader de cor sólida do jogo e uma passada de fósforo no quadro pronto. Todo texto do HUD passa por um único
layout por quadro, então nenhum cobre outro nem um painel, e rótulos iguais próximos viram um só.

**Hostilidade.** Decidida onde o jogo decide: o servidor (sozinho, o próprio jogo do jogador) lê os veredictos do
jogo, o objetivo de combate de cada NPC e os golpes que o jogo confirma depois do filtro de fogo amigo, e manda a cada
jogador um retrato do que esse jogador enxerga, com o que cada criatura ali persegue (o jogador, o submarino dele ou
outra coisa). A sugestão de alvo, as setas de ameaça e as marcas da visão inteligente usam isso.

**Visão aprimorada.** Um efeito (uma aflição) que soma ao `RangedSpreadReduction` e ao `WeaponsSkillBonus` do
próprio jogo (este define a mola e a velocidade das torretas) e ao `HelmSkillBonus` (a resposta do leme e a velocidade
do piloto automático), então acumula com habilidade e talentos. No multiplayer quem decide é o servidor, pela rede de
plugins do jogo, como decide cada acerto.

**Bots.** Um bot com o visor recebe o efeito. Onde o jogo roda a IA (o servidor, ou o próprio jogo sozinho), ganchos em
volta da IA de torreta e de combate do jogo, sem substituir nenhuma, dão a um bot com o efeito a solução da trava: a
checagem de apontar do jogo mede o tiro resolvido, o cursor segue o controlador do cano, um transpilador alonga o
alcance da IA, e o tiro pedido pelo jogo que fosse errar é retirado. A mira do jogador e a dos bots resolvem pelo mesmo
código.

**Conteúdo.** O visor, o efeito, os preços nas lojas, o saque e o perk são conteúdo comum do jogo (XML), traduzido nas
13 línguas do jogo.

**Falhas.** Cada recurso roda atrás de um disjuntor: um que falha seguidamente pausa sozinho, cada vez pelo dobro do
tempo, até cinco minutos, e volta por conta própria; dois minutos sem erro o perdoam, e uma nova rodada começa todos os
recursos do zero, tentando de novo os que não conseguiram iniciar (`barohaka` no console mostra o que está pausado e por quê). Ao iniciar, cada membro do jogo que
o mod usa é resolvido contra o jogo em execução; uma build feita para outra versão do jogo fica desligada em vez de
quebrar o jogo. Para relatar um bug, o diário na pasta `ModData/Barohaka/journal` do jogo (`journal-server` num
servidor) tem as versões, cada rodada, os módulos ligando e desligando e cada erro.

## Compilação

Linux, o jogo instalado pela Steam com este repositório dentro da pasta `LocalMods`, o SDK do .NET 10, git e bash. O
mod usa .NET 8, como o jogo.

```bash
./barohaka refs      # copia para .gameref/ os assemblies do jogo contra os quais o mod compila
./barohaka test      # testes unitários, sem o jogo (rodam também no CI)
./barohaka check     # compila e roda os testes unitários e os testes contra os assemblies e o conteúdo do jogo
./barohaka package   # o pacote da lista de mods (build/mod) e o zip de release
./barohaka install   # o pacote em LocalMods/BarohakaMod (recusa com o jogo ou o servidor abertos)
```

| Caminho | O que é |
|---|---|
| `src/Barohaka.Core` | Lógica sem referência ao jogo: balística, o solucionador, mira, relações, layout, configurações. |
| `src/Barohaka.Game` | Tudo que conversa com o jogo: `Client`, `Server` e `Shared`. |
| `content/` | O visor (item, efeito, perk, arte), os sons do interruptor e os textos nas 13 línguas do jogo. |
| `tools/` | O empacotador, os geradores de arte e som, o conversor de textos. |
| `tests/` | Testes unitários, e testes de jogo contra os assemblies e o conteúdo do jogo. |
| `docs/` | Notas de desenvolvimento e registros de decisão (em inglês). |

## Licença

MIT. Projeto de fã, sem vínculo com FakeFish, Undertow Games ou Daedalic. O repositório não contém código nem arquivos
do jogo.
