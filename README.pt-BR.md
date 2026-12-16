<p align="center">
  <img src="https://github.com/user-attachments/assets/ad696ee0-46e6-4c22-b702-6d8f7acf05c6" alt="Barohaka" width="800">
</p>

[English](README.md)

Barohaka é um mod de Barotrauma que adiciona um visor tático: equipamento de operações especiais com visão inteligente,
trava de mira para torretas e armas de mão e um mapa tático. É um plugin em C# para o sistema de plugins do próprio
jogo, feito para o Barotrauma 1.15.40.0, no Linux e no Windows, no singleplayer e no multiplayer.

## O visor

O visor tático Barohaka é um item vestido no slot do fone, com o rádio incluído. Tudo o que o mod faz é dele: tirou o
visor, nada roda.

- Visão inteligente (F): o escuro amplificado como num tubo de visão noturna, tudo que é vivo contornado através dele
  na cor da relação, perigos, minérios e ovos marcados.
- Com a visão inteligente ligada:
  - visão aprimorada, um efeito que reduz a dispersão das armas de mão a um terço
  - laser infravermelho nas armas de mão, terminando onde o tiro acerta
  - traçantes
  - tempo e raio de explosão das granadas armadas, e o trajeto do seu arremesso
  - alvos de missão, detonadores armados e rebeldes
  - a trava de mira (Mouse4) para torretas e armas de mão: marca de previsão, pontos fracos, qualquer parte do alvo que
    apareça por trás de uma parede, e o motivo quando o tiro não pode acertar
- Mapa tático (M, N para o alcance): terreno, salas, água, fogo, brechas, portas, tripulação, contatos, objetivos. Numa
  torreta vira um mapa de tiro com a trajetória prevista. Com ele aberto, setas na borda da tela apontam ameaças por
  perto.
- Sonar: o mesmo quadro, mais largo que o do jogo, sem ping.
- Aliados que te atacam e NPCs que apontam a arma para você ficam marcados como hostis; acidente e tratamento médico
  não contam.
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
lançador e o atraso de rede entre o cliente e o servidor. Um solucionador de interceptação dá a previsão. Numa torreta,
a trava dirige pela entrada de mira do jogo, o mesmo ângulo que o servidor recebe, então nada é disparado pelo
jogador. Uma arma na mão gira em torno do ombro, como o jogo gira. Os pontos fracos são escolhidos entre as partes à
vista, testadas com raios contra paredes, portas e outros corpos; entre pontos do mesmo corpo a mira se move num
trajeto de jerk mínimo.

**Visão.** A visão inteligente é desenhada dentro das passadas de renderização do jogo: o mapa de luz, contornos feitos
com o shader de cor sólida do jogo e uma passada de fósforo no quadro pronto. Os rótulos dividem um quadro por frame,
então nenhum cobre outro, e rótulos iguais próximos viram um só.

**Visão aprimorada.** Um efeito (uma aflição) que soma ao `RangedSpreadReduction` do próprio jogo, então acumula com
habilidade e talentos. No multiplayer quem decide é o servidor, pela rede de plugins do jogo, como decide cada acerto.

**Conteúdo.** O visor, o efeito, os preços nas lojas, o saque e o perk são conteúdo comum do jogo (XML), traduzido nas
13 línguas do jogo.

**Falhas.** Cada recurso é um módulo com disjuntor: um que falha seguidamente se desliga sozinho e diz o motivo
(`barohaka` no console; `barohaka reset` religa). Ao iniciar, cada membro do jogo que o mod usa é resolvido contra o jogo
em execução; uma build feita para outra versão do jogo fica desligada em vez de quebrar o jogo.

## Compilação

Linux, o jogo instalado pela Steam com este repositório dentro da pasta `LocalMods`, o SDK do .NET 10, git e bash. O
mod usa .NET 8, como o jogo.

```bash
./barohaka test      # testes unitários e do instalador, sem o jogo (rodam também no CI)
./barohaka stage     # compila as duas edições e roda os testes de jogo contra os assemblies reais do jogo
./barohaka package   # o pacote da lista de mods (build/mod), o zip de release e LocalMods/BarohakaMod
```

O mesmo código também gera uma segunda edição, a build de desenvolvimento do autor, instalada no jogo pelo próprio
carregador, com menu de spawn e câmera livre. As [notas de desenvolvimento](docs/README.md) cobrem as duas.

| Caminho | O que é |
|---|---|
| `src/Barohaka.Core` | Lógica sem referência ao jogo: balística, o solucionador, mira, rótulos, configurações. |
| `src/Barohaka.Game` | Tudo que conversa com o jogo, cliente e servidor. |
| `content/` | O visor (item, efeito, perk, textura, textos) e as traduções do mod. |
| `tools/` | O instalador e empacotador, geradores de arte e som. |
| `tests/` | Testes unitários, do instalador numa pasta de jogo falsa e de jogo contra os assemblies e o conteúdo do jogo. |
| `docs/` | Requisitos, arquitetura, modelo de mira, linguagem visual, padrões, testes, registros de decisão (em inglês). |

## Licença

MIT. Projeto de fã, sem vínculo com FakeFish, Undertow Games ou Daedalic. O repositório não contém código nem arquivos
do jogo.
