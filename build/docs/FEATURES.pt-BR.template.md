# Statecraft — o que o mod faz

*Mount & Blade II: Bannerlord v1.5.7 · estado em dezembro de 2026 · [English version](FEATURES.en.md)*

O jogador e os lordes NPCs investem ouro (e/ou influência) em projetos que mudam a vida das vilas: moinhos, mercados, poços, paliçadas, festivais e mais. Cada projeto tem custo, tempo de obra, um ganho principal, efeitos colaterais, manutenção e um tempo estimado para se pagar. As vilas também sofrem riscos (frio, bandidos, catástrofes) e têm um índice de bem-estar que afeta produção, crescimento e lealdade.

## Sumário
1. [Requisitos e instalação](#1-requisitos-e-instalação)
2. [Como jogar](#2-como-jogar)
3. [Projetos](#3-projetos)
4. [Economia: custo, retorno e payback](#4-economia-custo-retorno-e-payback)
5. [Calendário](#5-calendário)
6. [Riscos e eventos](#6-riscos-e-eventos)
7. [Bem-estar (qualidade de vida)](#7-bem-estar-qualidade-de-vida)
8. [IA dos lordes](#8-ia-dos-lordes)
9. [Histórico das vilas](#9-histórico-das-vilas)
10. [Integração com o ChatAi](#10-integração-com-o-chatai)
11. [Ferramentas: console e painel](#11-ferramentas-console-e-painel)
12. [Extensibilidade](#12-extensibilidade)
13. [Salvar, remover o mod e segurança](#13-salvar-remover-o-mod-e-segurança)
14. [Ainda não implementado](#14-ainda-não-implementado)
15. [Todas as configurações](#15-todas-as-configurações)

## 1. Requisitos e instalação

| Item | Obrigatório? | Para quê |
|---|---|---|
| Native, SandBoxCore, Sandbox | Sim | Jogo base. |
| BLSE | Recomendado | Carregador usado no desenvolvimento. |
| MCM v5 | Não | Telas de configuração. Sem ele, a configuração fica em `Documents\Mount and Blade II Bannerlord\Configs\Statecraft\Statecraft.settings.json`. |
| Bannerlord.Harmony | Não | Só para o efeito do bem-estar na produção da vila. Sem ele, só esse efeito fica desligado. |
| ChatAi | Não | Integração com os NPCs de conversa (seção 10). |
| Microsoft Edge WebView2 Runtime | Não | Só para o painel de desenvolvimento (já vem no Windows 10/11). |

**Precedência da configuração:** `XML do mod < arquivo JSON (só sem MCM) / MCM global < MCM por save`. Configurações "por save" só valem por save quando a opção **"Usar configurações próprias neste save"** está ligada na tela *Statecraft – Este save* do MCM. Valores inválidos são ignorados com aviso no log.

## 2. Como jogar

1. Entre numa vila. No menu dela aparece **"Projetos da vila"**.
2. A tela lista os projetos com custo, ganho, payback estimado, bônus, desvantagens e a regra que a IA dos lordes usa para escolher aquele projeto. O topo mostra o estado da vila, incluindo o **bem-estar** e seus componentes.
3. Clique num projeto, confira o resumo (custo, payback) e confirme.

Um investimento é recusado, com o motivo na tela, quando:
- a vila não é do seu clã (a menos que *Investir em vilas alheias* esteja ligado);
- a vila atingiu o limite de projetos ativos;
- o projeto já está em andamento, já foi construído, ou é repetível e ainda está no intervalo;
- falta ouro ou influência;
- a vila está sendo saqueada ou se recuperando de um saque;
- a vila não está no terreno exigido (ex.: porto pesqueiro só perto do mar);
- a condição própria do projeto não é atendida.

As notificações no canto da tela avisam rendimentos, conclusões, manutenção não paga e eventos das suas vilas (configurável).

## 3. Projetos

Custos são valores-base, **antes** dos multiplicadores do MCM. "Obra" e durações estão em dias de um ano de 84 dias (ver seção 5). Efeitos "/semana" também são valores de referência, convertidos pelo calendário.

{{PROJECTS}}

**Legenda dos efeitos:**
- **Hearth**: população da vila. Mais Hearth significa mais produção e mais impostos no jogo base.
- **Segurança**: "segurança efetiva" da vila (0–100), usada pelo risco de bandidos. É a segurança da cidade vinculada somada à dos projetos.
- **Prosperidade / lealdade / comida / milícia da cidade**: aplicadas à cidade ou castelo a que a vila é ligada.
- **Bem-estar**: pontos de infraestrutura que o projeto dá ao índice de bem-estar enquanto opera (seção 7).

**Manutenção:** efeitos negativos em ouro ou influência são cobrados por período do clã investidor (do líder). Se não houver dinheiro, os benefícios param até a manutenção ser paga (configurável), e o fato fica no histórico da vila.

## 4. Economia: custo, retorno e payback

- **Custo:** valor-base × *Multiplicador global de custo*, na moeda escolhida (ouro, influência ou ambos, com conversão configurável).
- **Retorno em ouro:** projetos de renda pagam por semana (ou por dia, dividido por 7). O pagamento começa depois da obra + *Atraso base* + o atraso próprio do projeto.
- **Queda do retorno:** a renda cai *Queda do retorno por ano* (padrão 30%) a cada ano. Quando o pagamento semanal fica abaixo do *Pagamento mínimo*, o retorno termina e o projeto vai para o histórico.
- **Quem recebe:** o dono da vila no momento do pagamento (padrão) ou o investidor.
- **Payback estimado:** a tela mostra em quanto tempo o projeto se paga, simulando custo, manutenção, atraso e queda. Com os valores padrão, os projetos de renda se pagam em cerca de 1,7 a 2,3 anos e devolvem de 2 a 2,8 vezes o custo ao longo da vida.
- **Efeitos com duração:** alguns ganhos duram um tempo fixo (ex.: festival, 21 dias). Projetos repetíveis têm intervalo mínimo entre inícios.

## 5. Calendário

O ano padrão do Bannerlord tem **84 dias** (4 estações de 21). Todos os números do mod (durações, ganhos por ano, chances diárias e intervalos) são escritos para esse ano de referência. Se você mudar *Dias por ano*, o mod converte tudo proporcionalmente, mantendo a mesma fração do ano:
- durações e intervalos são multiplicados por `dias por ano / 84`;
- chances diárias são ajustadas para manter a mesma chance por ano;
- valores semanais são ajustados para manter o mesmo total por ano.

Projetos já iniciados mantêm as datas calculadas no início.

## 6. Riscos e eventos

Diariamente, cada vila pode sofrer eventos. Os riscos atingem todas as vilas ou só as que já tiveram projeto (configurável). Cada risco tem chance diária, severidade (perda de Hearth), intensidade e intervalo mínimo por vila.

| Risco | Como a chance funciona |
|---|---|
| **Frio** | Só nas estações marcadas (padrão: inverno). |
| **Bandidos** | Cresce quando a segurança efetiva está abaixo do limite e para cada bando de bandidos próximo; projetos que "atraem bandidos" somam chance. |
| **Catástrofes** | Rara. Primeiro sorteia se ocorre alguma; depois o tipo, pelos pesos. Alguns tipos só acontecem em certas estações. |

{{EVENTS}}

**Mitigação:** projetos reduzem o dano de tipos específicos (ex.: diques −70% de enchente, curandeiro −50% de doença, lenha −50% do frio). Outros aumentam riscos (ex.: mina adiciona acidente de trabalho, pastagens adicionam doença no rebanho).

**Saúde da vila:** cada evento tira saúde (0–100). A saúde volta aos poucos por dia. Com saúde baixa, a vila perde Hearth por dia, proporcional à saúde que falta.

Os eventos aparecem nas notificações, no histórico da vila e (opcional) para os NPCs do ChatAi.

## 7. Bem-estar (qualidade de vida)

Cada vila tem um índice de **0 a 100**, recalculado diariamente a partir de cinco componentes com pesos configuráveis:

| Componente | Vem de |
|---|---|
| Saúde | Saúde da vila (eventos, recuperação). |
| Segurança | Segurança efetiva (cidade + paliçada, milícia...). |
| Comida | Estoque de comida da cidade vinculada (*Comida farta* = 100). |
| Infraestrutura | Soma dos pontos de bem-estar dos projetos em operação. |
| Traumas | Saques e catástrofes recentes. Saques pesam mais; o peso some ao longo de *Duração do trauma*. |

Acima do *Índice neutro* (padrão 50) há bônus; abaixo, penalidades, proporcionais à distância do neutro:
- **Produção** de bens e comida da vila: até +25% / −15%. Exige Harmony; é aplicado sobre o modelo de produção ativo do jogo, o que preserva outros mods que trocam o modelo.
- **Crescimento:** Hearth extra (ou perdido) como fração da variação natural diária do jogo: até +50% / −30%.
- **Lealdade** da cidade vinculada: até +0,3/semana com bem-estar 100, negativa abaixo do neutro.
- **Notáveis:** a cada *Intervalo de relação*, os notáveis da vila ganham relação com o dono se o bem-estar estiver alto, ou perdem se estiver baixo.

O bem-estar também entra nas condições da IA dos lordes (métrica `welfare`).

## 8. IA dos lordes

Os clãs NPCs investem nas **próprias vilas**. Cada clã reavalia a cada *Intervalo de decisão* (padrão 7 dias), com os clãs espalhados pelos dias da semana.

**Quando um clã investe:**
- precisa manter a *Reserva mínima de ouro* e de influência;
- gasta no máximo uma fração do ouro acima da reserva por semana;
- inicia no máximo *Projetos por decisão* projetos;
- ignora projetos com nota abaixo de *Nota mínima*.

**Como a nota de cada projeto é calculada:**
1. Começa no peso do projeto.
2. Se a condição do projeto combina com a vila (ex.: `security < 40` → paliçada), multiplica por `1 + Bônus por condição`.
3. **Traços do líder:** cada traço favorece tags de projeto (calculista → renda e comércio; generoso → crescimento, comida e lealdade; bravo → defesa e militar; misericordioso → saúde e clima; honrado → lealdade, longo prazo e prestígio). Cada nível de traço muda a nota.
4. **Retorno:** para projetos de renda, compara o payback estimado com o **payback desejado do lorde** (`Retorno desejado + soma de nível do traço × paciência do traço`). Calculistas exigem retorno rápido; generosos, honrados e misericordiosos aceitam esperar mais. Projetos que demoram mais que *alvo × Limite de recuperação*, ou nunca se pagam, são descartados.
5. Uma variação aleatória (padrão ±20%) evita que todos decidam igual.

**Métricas usadas nas condições:** `hearth`, `security`, `loyalty`, `prosperity`, `food`, `health`, `welfare`, `bandits_nearby`, `clan_gold`, `clan_influence`, `active_projects`, `season`.

Investimentos de clãs do seu reino podem gerar notificação.

## 9. Histórico das vilas

Cada vila guarda os **últimos 20 acontecimentos** (configurável): quem investiu e quanto, obras concluídas, quem saqueou a vila, quem deixou de pagar manutenção, e os eventos. Daí saem os **benfeitores** e os **malfeitores** de cada vila. Quando um registro sai da janela, a vila "esquece" o feito.

Os saques vêm do próprio jogo (a vila passa a "saqueada"), com o lorde e o clã responsáveis, ou o nome do bando.

## 10. Integração com o ChatAi

Opcional. Só ativa se o mod [ChatAi](https://www.nexusmods.com/mountandblade2bannerlord/mods/7540) estiver instalado. Usa só membros públicos dele, por reflexão, sem patch e sem referência à DLL; se o ChatAi mudar, a integração se desliga sozinha e avisa no log.

**Notícias (World Events).** Investimentos, obras concluídas e eventos da vila viram "eventos recentes" dos NPCs envolvidos: o investidor, o dono da vila e (opcional) os notáveis. Investimentos caros viram boato público. Requer *World Events* ligado no ChatAi; cada NPC vê só os últimos 5 eventos dele.

**Dossiê das vilas.** Uma vez por dia, a ficha de personagem do NPC no ChatAi (`StaticStats`) recebe a entrada **"Village records (Statecraft)"**, que o ChatAi inclui em todo prompt daquele NPC:
- lordes donos: resumo das vilas deles (bem-estar, Hearth, projetos funcionando e em obra, benfeitores, malfeitores, acontecimentos recentes);
- notáveis: a vila onde moram;
- qualquer NPC: como outras vilas o veem ("Sagora remembers you as a benefactor...").

Só NPCs com quem você já conversou recebem o dossiê; o mod nunca cria arquivos novos no ChatAi. O tamanho é limitado (padrão 1.500 caracteres), porque o texto vai em todo prompt.

**Acordos pelo chat (experimental, desligado por padrão).** Um lorde convencido numa conversa pode financiar um projeto numa vila dele:
1. A ficha dos líderes de clã recebe **"Village deals (Statecraft)"**: os projetos que ele aceitaria agora (pela mesma regra da IA dos lordes), com custo, payback e uma linha pronta para copiar.
2. Com o *NPC Planning Step* do ChatAi ligado, a IA escreve um pensamento interno que o jogador não vê. Se o lorde se comprometer, ele copia a linha `Statecraft: invest village=<id> project=<id>` no fim desse pensamento.
3. O mod lê as conversas novas (`thoughts.json`, só leitura) a cada hora de jogo.
4. **A IA só sugere:** o mod confere dono, ouro, limites, intervalo entre acordos e, opcionalmente, se o projeto se paga no prazo que os traços do lorde aceitam. Depois pede sua confirmação (opcional).
5. Se der certo, o projeto começa e o lorde fica sabendo que cumpriu a palavra. Se não der, você e o lorde recebem o motivo.

Só conversas da sessão atual são lidas, para que um save antigo não execute acordos de uma "linha do tempo" abandonada.

**Remover antes de desinstalar:** `statecraft.chatai clean` tira as duas entradas da memória do ChatAi e de todos os `context.json` da campanha. Desligar o dossiê e os acordos no MCM faz o mesmo.

## 11. Ferramentas: console e painel

Abra o console do jogo (Alt + ~) e use:

| Comando | O que faz |
|---|---|
| `statecraft.config [prefixo]` | Valor atual e camada de origem de cada configuração (segredos mascarados). |
| `statecraft.projects` | Projetos registrados, origem, estado, preço efetivo e payback. |
| `statecraft.state` | Resumo do estado salvo da campanha. |
| `statecraft.village [nome]` | Ficha da vila: saúde, Hearth, bem-estar detalhado, projetos. Sem nome, usa a vila atual. |
| `statecraft.invest <projeto> [vila]` | Investe como o seu clã, com todas as checagens normais. |
| `statecraft.terrain [vila]` | Tipos de terreno ao redor da vila. |
| `statecraft.terrain <projeto> all` | Quantas vilas atendem ao terreno exigido por um projeto. |
| `statecraft.event <evento> [vila]` | Força um evento agora (ignora chance e intervalo; aplica mitigação). |
| `statecraft.lordai <clã>` | Prévia da decisão da IA para um clã: elegibilidade e melhores opções com nota e payback. |
| `statecraft.lordai run <clã>` | Executa uma decisão real agora. |
| `statecraft.chatai` | Estado da ponte, do dossiê e dos acordos. |
| `statecraft.chatai dossier <herói>` | Mostra o dossiê que aquele NPC recebe. |
| `statecraft.chatai refresh` | Grava os dossiês agora. |
| `statecraft.chatai deals` | Lê as conversas novas e processa acordos agora. |
| `statecraft.chatai clean` | Remove as entradas do mod de todos os NPCs do ChatAi. |
| `statecraft.activity [dias]` | O que o mod fez por dia nesta sessão. |
| `statecraft.panel` | Abre/fecha o painel de desenvolvimento. |

**Painel de desenvolvimento:** painel lateral (padrão Ctrl+F10) com o log ao vivo e a atividade do mod (vilas, projetos, bem-estar). Não funciona em tela cheia exclusiva.

**Log:** `Documents\Mount and Blade II Bannerlord\Configs\Statecraft\Statecraft.log`.

## 12. Extensibilidade

Outros mods podem adicionar projetos e eventos, por XML (`village_projects.xml` / `village_events.xml` no próprio módulo) ou por C#. Os parâmetros deles aparecem no MCM. O mod também expõe eventos C# (`StatecraftEvents.ProjectStarted`, `ProjectCompleted`, `EventFired`) para integrações. Detalhes em [API.md](API.md) e no exemplo em `examples/Statecraft.ExampleAddon`.

Os atributos de projeto no XML incluem custo, ganho, bônus, desvantagens, regra de IA (peso, tags, condição), `welfare`, `repeatable`/`repeatCooldownDays` e `requiresTerrain`/`requiresTerrainText`.

## 13. Salvar, remover o mod e segurança

- **Save:** todo o estado do mod é um JSON dentro do save (chave `Statecraft.State.json`). Nada é gravado em tipos próprios do jogo.
- **Remover o mod de um save:** é possível. Os projetos e o histórico somem; o que já foi aplicado ao jogo (Hearth, prosperidade, relações, ouro pago) fica. Antes, rode `statecraft.chatai clean` se usar o ChatAi. As notícias já entregues ao ChatAi ficam no histórico dele, porque o ChatAi não oferece remoção.
- **Desligar sem remover:** *Ativar mod* desligado congela os investimentos; nada é perdido.
- **Chave de API:** fica no MCM global, gravada **em texto puro** em `Documents\Mount and Blade II Bannerlord\Configs\ModSettings\Statecraft\Statecraft_Global.json`. Nunca vai para o log. (A IA externa ainda não está implementada.)
- **Harmony:** dois patches (produção de bens e de comida da vila), só no modelo de produção do jogo. Nenhum patch no ChatAi.

## 14. Ainda não implementado

- **IA externa (NanoGPT)**: o grupo de configurações 7 e o modo "IA externa" existem, mas ainda não têm efeito; os lordes sempre usam as regras locais.
- Ideias em estudo: lordes investindo em vilas de outros clãs (motivos políticos, ganho de relação), propostas de "fundo do reino" votadas pelos clãs, empréstimos do jogador a lordes, e membros de clã investindo com o próprio ouro.

## 15. Todas as configurações

Gerado a partir de `ModuleData/statecraft_settings.xml`. "Por save" = pode ter valor próprio em cada save (MCM). Dias são do ano de referência de 84 dias.

{{SETTINGS}}
