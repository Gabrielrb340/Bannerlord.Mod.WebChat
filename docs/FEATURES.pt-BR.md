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

| Projeto | Custo | Obra | Ganho principal | Bônus extras | Desvantagens / manutenção | Bem-estar | Observações |
|---|---|---|---|---|---|---|---|
| **Celeiro reforçado** `granary` | 6.000 | 21d | +6 comida da cidade/semana | -15% dano do frio | -40 ouro/semana | 15 | — |
| **Moinho** `mill` | 9.000 | 21d | +680 ouro/semana | +3 comida da cidade/semana | -0,5 Hearth/semana | 5 | — |
| **Poço e aqueduto** `well_aqueduct` | 15.000 | 42d | +4 Hearth/semana | -50% dano de seca | — | 20 | Custo inicial alto |
| **Lenha e aquecimento** `firewood_heating` | 4.000 | 7d | -50% dano do frio | — | -30 ouro/semana | 10 | — |
| **Paliçada** `palisade` | 8.000 | 21d | +15 segurança | -30% dano de bandidos | -25 ouro/semana | 10 | — |
| **Torre de vigia** `watchtower` | 5.000 | 14d | -20% dano de bandidos | +5 segurança | -35 ouro/semana | 5 | — |
| **Milícia local** `militia` | 6.000 + 20 inf | 14d | +10 segurança | +0,5 milícia/semana | -50 ouro/semana; -0,5 influência/semana | 5 | — |
| **Mercado semanal** `weekly_market` | 10.000 | 14d | +750 ouro/semana (começa após 7 dias) | +1 Hearth/semana | +0,4% chance de bandidos/dia | 5 | — |
| **Estrada calçada** `paved_road` | 14.000 | 42d | +1050 ouro/semana (começa após 21 dias) | +1 prosperidade da cidade/semana | -40 ouro/semana | 5 | — |
| **Ferraria** `smithy` | 9.000 | 21d | +600 ouro/semana | +0,5 prosperidade da cidade/semana | -0,4 Hearth/semana | 0 | — |
| **Pastagens e gado** `pastures` | 7.000 | 21d | +2,5 Hearth/semana | +3 comida da cidade/semana | +0,05% chance de doença/dia | 10 | — |
| **Irrigação** `irrigation` | 11.000 | 42d | +6 comida da cidade/semana | +1,5 Hearth/semana | +0,05% chance de seca/dia | 10 | — |
| **Capela** `chapel` | 8.000 | 42d | +0,5 lealdade da cidade/semana | +3 segurança | -30 ouro/semana | 15 | — |
| **Estalagem** `inn` | 9.000 | 21d | +650 ouro/semana | — | +0,3% chance de bandidos/dia | 5 | — |
| **Curandeiro** `healer` | 6.000 | 14d | -50% dano de doença | +0,5 Hearth/semana | -40 ouro/semana | 20 | — |
| **Diques de contenção** `dikes` | 20.000 | 84d | -70% dano de enchente | +2 comida da cidade/semana | — | 10 | Custo muito alto |
| **Reflorestamento** `reforestation` | 7.000 | 21d | +1,5 Hearth/semana (começa após 84 dias) | -20% dano do frio | — | 10 | Retorno lento |
| **Mineração local** `mine` | 18.000 | 42d | +1500 ouro/semana (começa após 21 dias) | +0,5 prosperidade da cidade/semana | +0,1% chance de acidente/dia | -5 | — |
| **Porto pesqueiro** `river_port` | 12.000 | 42d | +850 ouro/semana | +3 comida da cidade/semana; +0,5 prosperidade da cidade/semana | +0,05% chance de tempestade/dia | 5 | só vilas perto do mar |
| **Festival anual** `festival` | 10.000 | 7d | +6 Hearth/semana (por 21 dias) | +1 lealdade da cidade/semana (por 21 dias); +10 renome ao concluir | — | 15 | repetível a cada 84 dias, Gasto alto, retorno curto |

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

| Evento | Tipo | Estações | Perda de saúde | Observações |
|---|---|---|---|---|
| **Frio intenso** `cold` | risco: frio | conforme config. de Riscos | 2 | — |
| **Ataque de bandidos** `bandits` | risco: bandidos | qualquer | 5 | — |
| **Enchente** `flood` | catástrofe | primavera, outono | 10 | — |
| **Seca** `drought` | catástrofe | verão | 8 | severidade ×0,8 |
| **Incêndio** `fire` | catástrofe | qualquer | 5 | severidade ×1,2 |
| **Doença** `disease` | catástrofe | qualquer | 25 | severidade ×0,7 |
| **Tempestade** `storm` | catástrofe | qualquer | 5 | severidade ×0,9 |
| **Acidente de trabalho** `accident` | catástrofe | qualquer | 5 | só por projetos que adicionam o risco (mina), severidade ×0,5 |
| **Boa colheita** `good_harvest` | oportunidade | verão, outono | +5 | +5 Hearth, 1%/dia, intervalo 30 dias |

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


#### 1. Geral

| ID | Nome | Padrão | Faixa | Escopo | Descrição |
|---|---|---|---|---|---|
| `General.Enabled` | Ativar mod | ligado | — | global | Liga/desliga toda a jogabilidade do mod. Desligado, os investimentos existentes ficam congelados (nada é perdido). |
| `General.Mode` | Modo de decisão dos lordes | Offline (regras) | — | global | Offline: só regras locais, sem rede. IA: usa o provedor externo (grupo 7), com volta automática às regras se falhar. Opções: Offline (regras), IA externa. |
| `General.CostCurrency` | Moeda de custo | Ouro | — | por save | Ouro: tudo em ouro. Influência: tudo em influência. Ambos: ouro + influência (convertida do ouro se o projeto não tiver custo próprio em influência). Opções: Ouro, Influência, Ambos. |
| `General.InfluencePerThousandGold` | Influência por 1000 de ouro | 2 | 0,1 – 50 | por save | Taxa de conversão usada quando a moeda exige influência e o projeto só tem custo em ouro (e vice-versa). |
| `General.CostMultiplier` | Multiplicador global de custo | 1 | 0,1 – 10 | por save | Multiplica o custo de todos os projetos. |
| `General.GainMultiplier` | Multiplicador global de ganho | 1 | 0,1 – 10 | por save | Multiplica os efeitos BENÉFICOS dos projetos (manutenção e riscos não são afetados). Vale para projetos iniciados depois da mudança. |
| `General.DaysPerYear` | Dias por ano | 84 | 12 – 1000 | por save | Quantos dias de campanha formam um ano para o mod (padrão do Bannerlord: 84 = 4 estações de 21 dias). Todos os prazos, ganhos por ano, chances e intervalos do mod são escritos para um ano de 84 dias e convertidos por esta proporção: mantém a mesma fração do ano. Projetos já iniciados mantêm as datas calculadas no início. |
| `General.DelayMultiplier` | Multiplicador global de atraso | 1 | 0,1 – 10 | por save | Multiplica dias de construção e de atraso do retorno (depois da conversão pelos dias por ano). |
| `General.ShowNotifications` | Mostrar notificações | ligado | — | global | Mensagens no canto da tela para eventos e rendimentos das suas vilas. |
| `General.DebugLog` | Log de depuração | desligado | — | global | Força o nível Debug no Statecraft.log (sobrepõe o nível do grupo Extensibilidade). |

#### 2. Prosperidade

| ID | Nome | Padrão | Faixa | Escopo | Descrição |
|---|---|---|---|---|---|
| `Prosperity.HearthMin` | Hearth mínima | 10 | 0 – 5000 | por save | O mod nunca reduz a Hearth de uma vila abaixo deste valor. |
| `Prosperity.HearthMax` | Hearth máxima | 2000 | 10 – 20000 | por save | O mod nunca eleva a Hearth de uma vila acima deste valor (o crescimento natural do jogo não é limitado). |
| `Prosperity.TownBonusEnabled` | Bônus direto na cidade/castelo | desligado | — | por save | Além do efeito natural da Hearth, soma diretamente à Prosperidade do assentamento ao qual a vila é ligada. |
| `Prosperity.TownBonusFactor` | Fator do bônus na cidade | 0,25 | 0 – 5 | por save | Fração de cada variação de Hearth aplicada também à Prosperidade da cidade/castelo. |
| `Prosperity.HealthRecoveryPerDay` | Recuperação de saúde por dia | 0,5 | 0 – 20 | por save | Pontos de saúde (0-100) que a vila recupera por dia após riscos e catástrofes. |
| `Prosperity.LowHealthHearthPenalty` | Penalidade de saúde baixa | 1 | 0 – 20 | por save | Perda de Hearth por dia com saúde 0; proporcional à saúde que falta (saúde 50 = metade). |

#### 2.1 Bem-estar

| ID | Nome | Padrão | Faixa | Escopo | Descrição |
|---|---|---|---|---|---|
| `Welfare.Enabled` | Ativar bem-estar | ligado | — | por save | Vilas bem cuidadas produzem mais, crescem mais e ficam mais leais; vilas negligenciadas, o contrário. |
| `Welfare.Neutral` | Índice neutro | 50 | 10 – 90 | por save | Bem-estar sem efeito. Acima dele há bônus; abaixo, penalidades. |
| `Welfare.WeightHealth` | Peso: saúde | 1 | 0 – 5 | por save | Peso da saúde da vila (doenças, desastres) no índice. |
| `Welfare.WeightSecurity` | Peso: segurança | 1 | 0 – 5 | por save | Peso da segurança efetiva (cidade + paliçada, milícia...) no índice. |
| `Welfare.WeightFood` | Peso: comida | 1 | 0 – 5 | por save | Peso do estoque de comida da cidade vinculada no índice. |
| `Welfare.WeightInfrastructure` | Peso: infraestrutura | 1,5 | 0 – 5 | por save | Peso dos projetos em operação na vila no índice. |
| `Welfare.WeightTrauma` | Peso: traumas recentes | 1 | 0 – 5 | por save | Peso de saques e catástrofes recentes no índice. |
| `Welfare.FoodGoodStock` | Comida farta | 60 | 1 – 1000 | por save | Estoque de comida da cidade vinculada que vale 100 no fator comida. |
| `Welfare.DefaultProjectPoints` | Pontos por projeto (padrão) | 5 | -50 – 100 | por save | Pontos de infraestrutura de um projeto em operação sem valor welfare próprio no XML. |
| `Welfare.TraumaDays` | Duração do trauma (dias) | 42 | 1 – 840 | por save | Dias (ano de 84) até um saque ou catástrofe deixar de pesar no bem-estar. |
| `Welfare.DisasterTraumaFactor` | Peso de catástrofe vs. saque | 0,6 | 0 – 1 | por save | Quanto uma catástrofe traumatiza comparada a um saque (1 = igual). |
| `Welfare.ProductionEnabled` | Afetar a produção (Harmony) | ligado | — | por save | Bem-estar muda a produção de bens e comida da vila. Requer Bannerlord.Harmony; sem ele, só este efeito fica desligado. |
| `Welfare.MaxProductionBonus` | Bônus máximo de produção | 25% | 0 – 2 | por save | Produção extra com bem-estar 100. |
| `Welfare.MaxProductionPenalty` | Penalidade máxima de produção | 15% | 0 – 0,9 | por save | Produção perdida com bem-estar 0. |
| `Welfare.MaxHearthBonus` | Bônus máximo de crescimento | 50% | 0 – 5 | por save | Hearth extra, como fração da variação diária natural do jogo, com bem-estar 100. |
| `Welfare.MaxHearthPenalty` | Penalidade máxima de crescimento | 30% | 0 – 5 | por save | Hearth perdido, como fração da variação diária natural do jogo, com bem-estar 0. |
| `Welfare.LoyaltyPerWeekAtMax` | Lealdade por semana (máx.) | 0,3 | 0 – 5 | por save | Lealdade da cidade vinculada por semana com bem-estar 100 (negativa abaixo do neutro). |
| `Welfare.RelationIntervalDays` | Intervalo de relação (dias) | 21 | 0 – 840 | por save | A cada quantos dias (ano de 84) os notáveis da vila ajustam a relação com o dono. 0 = desliga. |
| `Welfare.RelationChange` | Variação de relação | 1 | 0 – 10 | por save | Pontos de relação ganhos/perdidos pelos notáveis a cada intervalo. |
| `Welfare.RelationHigh` | Bem-estar para ganhar relação | 70 | 0 – 100 | por save | A partir deste índice os notáveis gostam mais do dono. |
| `Welfare.RelationLow` | Bem-estar para perder relação | 30 | 0 – 100 | por save | Até este índice os notáveis passam a se ressentir do dono. |

#### 3. Retorno do investimento

| ID | Nome | Padrão | Faixa | Escopo | Descrição |
|---|---|---|---|---|---|
| `Return.DelayDays` | Atraso base (dias) | 7 | 0 – 720 | por save | Dias (ano de 84) após a conclusão da obra antes de o retorno em ouro começar. Soma-se ao atraso próprio do projeto. Padrão: 1 semana. |
| `Return.DecayPerYear` | Queda do retorno por ano | 30% | 0 – 0,95 | por save | Quanto a renda de um projeto cai a cada ano (0,3 = -30%/ano). Com o padrão, os projetos de renda se pagam em ~1,7 a 2,3 anos e devolvem ~2 a 2,8x o custo ao longo da vida. 0 = renda constante. |
| `Return.Frequency` | Frequência de pagamento | Semanal | — | por save | Diária: valor semanal dividido por 7, todo dia. Semanal: valor cheio uma vez por semana. Opções: Diária, Semanal. |
| `Return.MinPayout` | Pagamento mínimo | 5 | 0 – 10000 | por save | Quando o pagamento (semanal) cai abaixo disso, o retorno do projeto termina. |
| `Return.Recipient` | Quem recebe o retorno | Dono da vila | — | por save | Dono: o clã dono da vila no momento do pagamento. Investidor: o clã que pagou o projeto. Opções: Dono da vila, Investidor. |

#### 4. Riscos

| ID | Nome | Padrão | Faixa | Escopo | Descrição |
|---|---|---|---|---|---|
| `Risk.AffectAllVillages` | Riscos em todas as vilas | ligado | — | por save | Se desligado, riscos só atingem vilas que já tiveram algum projeto. |

#### Frio

| ID | Nome | Padrão | Faixa | Escopo | Descrição |
|---|---|---|---|---|---|
| `Risk.Cold.Enabled` | Ativado | ligado | — | por save | Frio reduz a Hearth nas estações marcadas abaixo. |
| `Risk.Cold.DailyChance` | Chance diária | 0,04 | 0 – 1 | por save | Chance base, por vila, por dia. |
| `Risk.Cold.Severity` | Severidade | 4 | 0 – 200 | por save | Perda base de Hearth por ocorrência. |
| `Risk.Cold.Intensity` | Intensidade | 1 | 0 – 5 | por save | Multiplica chance e severidade. |
| `Risk.Cold.CooldownDays` | Intervalo mínimo (dias) | 3 | 0 – 365 | por save | Dias mínimos entre duas ocorrências na mesma vila. |
| `Risk.Cold.Season.Spring` | Primavera | desligado | — | por save | O frio pode ocorrer nesta estação. |
| `Risk.Cold.Season.Summer` | Verão | desligado | — | por save | O frio pode ocorrer nesta estação. |
| `Risk.Cold.Season.Autumn` | Outono | desligado | — | por save | O frio pode ocorrer nesta estação. |
| `Risk.Cold.Season.Winter` | Inverno | ligado | — | por save | O frio pode ocorrer nesta estação. |

#### Bandidos

| ID | Nome | Padrão | Faixa | Escopo | Descrição |
|---|---|---|---|---|---|
| `Risk.Bandits.Enabled` | Ativado | ligado | — | por save | Ataques de bandidos reduzem Hearth e saúde. |
| `Risk.Bandits.DailyChance` | Chance diária | 0,01 | 0 – 1 | por save | Chance base, por vila, por dia. |
| `Risk.Bandits.Severity` | Severidade | 6 | 0 – 200 | por save | Perda base de Hearth por ocorrência. |
| `Risk.Bandits.Intensity` | Intensidade | 1 | 0 – 5 | por save | Multiplica chance e severidade. |
| `Risk.Bandits.CooldownDays` | Intervalo mínimo (dias) | 7 | 0 – 365 | por save | Dias mínimos entre duas ocorrências na mesma vila. |
| `Risk.Bandits.SecurityThreshold` | Limite de segurança | 50 | 0 – 100 | por save | Abaixo desta segurança efetiva o risco cresce proporcionalmente; acima, cai. |
| `Risk.Bandits.NearbyRadius` | Raio de bandos próximos | 20 | 1 – 200 | por save | Distância no mapa em que bandos de bandidos contam como próximos. |
| `Risk.Bandits.ChancePerParty` | Chance extra por bando | 0,01 | 0 – 0,5 | por save | Somada à chance diária para cada bando próximo. |
| `Risk.Bandits.MinSecurityFactor` | Fator mínimo por segurança | 0,25 | 0 – 1 | por save | Com segurança alta o risco é multiplicado por no mínimo este valor. |
| `Risk.Bandits.MaxSecurityFactor` | Fator máximo por segurança | 2 | 1 – 10 | por save | Com segurança baixa o risco é multiplicado por no máximo este valor. |

#### Catástrofes naturais

| ID | Nome | Padrão | Faixa | Escopo | Descrição |
|---|---|---|---|---|---|
| `Risk.Disaster.Enabled` | Ativado | ligado | — | por save | Enchentes, secas, incêndios, doenças e tempestades. Raras. |
| `Risk.Disaster.DailyChance` | Chance diária | 0,0015 | 0 – 0,1 | por save | Chance base de ALGUMA catástrofe por vila/dia; o tipo é sorteado pelos pesos (tela Projetos e eventos). |
| `Risk.Disaster.Severity` | Severidade | 20 | 0 – 500 | por save | Perda base de Hearth por ocorrência. |
| `Risk.Disaster.Intensity` | Intensidade | 1 | 0 – 5 | por save | Multiplica chance e severidade. |
| `Risk.Disaster.CooldownDays` | Intervalo mínimo (dias) | 84 | 0 – 720 | por save | Dias mínimos entre duas ocorrências na mesma vila. |

#### 5. IA dos lordes

| ID | Nome | Padrão | Faixa | Escopo | Descrição |
|---|---|---|---|---|---|
| `LordAi.Enabled` | Lordes NPCs investem | ligado | — | por save | Se desligado, só o jogador investe. |
| `LordAi.MinGoldReserve` | Reserva mínima de ouro | 25000 | 0 – 1000000 | por save | O clã nunca investe se o ouro do líder ficar abaixo disto. |
| `LordAi.MaxWeeklySpendFraction` | Gasto máximo por semana | 15% | 0 – 1 | por save | Fração do ouro ACIMA da reserva que o clã pode gastar por semana. |
| `LordAi.DecisionIntervalDays` | Intervalo de decisão (dias) | 7 | 1 – 60 | por save | A cada quantos dias os lordes reavaliam investimentos. |
| `LordAi.MaxProjectsPerDecision` | Projetos por decisão | 1 | 0 – 10 | por save | Máximo de projetos que um clã inicia em cada decisão. |
| `LordAi.MinInfluenceReserve` | Reserva mínima de influência | 100 | 0 – 5000 | por save | O clã nunca gasta influência se ficar abaixo disto. |
| `LordAi.MinScore` | Nota mínima para investir | 1,3 | 0 – 10 | por save | Projetos com nota abaixo disto são ignorados. Peso base ~1; condição atendida dobra. Mais alto = lordes mais seletivos. |
| `LordAi.ConditionBonus` | Bônus por condição atendida | 1 | 0 – 10 | por save | Quando a situação da vila combina com a condição do projeto (ex.: segurança baixa → paliçada), a nota é multiplicada por 1 + este valor. |
| `LordAi.TraitInfluence` | Influência dos traços | 0,25 | 0 – 2 | por save | Quanto cada nível de traço (-2 a +2) altera a nota de projetos com as tags preferidas por aquele traço. |
| `LordAi.TargetPaybackYears` | Retorno desejado (anos) | 1,5 | 0,1 – 20 | por save | Tempo de recuperação do investimento que um lorde 'neutro' aceita. Projetos de renda que se pagam mais rápido ganham nota; mais devagar, perdem. Os traços mudam este alvo (abaixo). |
| `LordAi.PaybackHardLimit` | Limite de recuperação (x alvo) | 2,5 | 1 – 10 | por save | Um lorde nunca investe num projeto de renda que demora mais que (alvo do lorde × este valor) para se pagar, nem em um que nunca se paga. |
| `LordAi.ReturnWeight` | Peso do retorno financeiro | 0,5 | 0 – 5 | por save | Importância do tempo de retorno na nota dos projetos de renda. 0 = ignora. |
| `LordAi.Randomness` | Aleatoriedade | 0,2 | 0 – 1 | por save | Variação aleatória da nota (0,2 = ±20%), para os lordes não decidirem todos igual. |
| `LordAi.IncludeMinorFactions` | Facções menores investem | desligado | — | por save | Permite que clãs de facções menores (mercenários etc.) que tenham vilas também invistam. |
| `LordAi.NotifyPlayerKingdom` | Avisar investimentos do reino | ligado | — | por save | Mostra uma mensagem quando um clã do seu reino inicia um projeto. |

#### Peso dos traços

| ID | Nome | Padrão | Faixa | Escopo | Descrição |
|---|---|---|---|---|---|
| `LordAi.TraitWeight.Calculating` | Calculista | 1 | 0 – 5 | por save | Calculistas preferem retorno por custo (renda). |
| `LordAi.TraitWeight.Generosity` | Generosidade | 1 | 0 – 5 | por save | Generosos preferem Hearth, comida e lealdade. |
| `LordAi.TraitWeight.Valor` | Bravura | 1 | 0 – 5 | por save | Bravos preferem defesa e milícia. |
| `LordAi.TraitWeight.Mercy` | Misericórdia | 1 | 0 – 5 | por save | Misericordiosos preferem saúde e clima. |
| `LordAi.TraitWeight.Honor` | Honra | 1 | 0 – 5 | por save | Honrados preferem lealdade e projetos de longo prazo. |

#### Paciência com o retorno, por traço

| ID | Nome | Padrão | Faixa | Escopo | Descrição |
|---|---|---|---|---|---|
| `LordAi.TraitPayback.Calculating` | Calculista | -0,25 | -2 – 2 | por save | Anos somados ao retorno desejado por nível do traço (-2 a +2). Negativo = exige recuperar mais rápido; positivo = aceita esperar mais. |
| `LordAi.TraitPayback.Generosity` | Generosidade | 0,25 | -2 – 2 | por save | Anos somados ao retorno desejado por nível do traço (-2 a +2). Negativo = exige recuperar mais rápido; positivo = aceita esperar mais. |
| `LordAi.TraitPayback.Valor` | Bravura | 0 | -2 – 2 | por save | Anos somados ao retorno desejado por nível do traço (-2 a +2). Negativo = exige recuperar mais rápido; positivo = aceita esperar mais. |
| `LordAi.TraitPayback.Mercy` | Misericórdia | 0,1 | -2 – 2 | por save | Anos somados ao retorno desejado por nível do traço (-2 a +2). Negativo = exige recuperar mais rápido; positivo = aceita esperar mais. |
| `LordAi.TraitPayback.Honor` | Honra | 0,25 | -2 – 2 | por save | Anos somados ao retorno desejado por nível do traço (-2 a +2). Negativo = exige recuperar mais rápido; positivo = aceita esperar mais. |

#### Tags preferidas por traço

| ID | Nome | Padrão | Faixa | Escopo | Descrição |
|---|---|---|---|---|---|
| `LordAi.TraitTags.Calculating` | Calculista | `income,trade` | — | por save | Tags de projeto (separadas por vírgula) que este traço favorece. Tags: income, trade, growth, food, climate, defense, military, loyalty, health, long_term, prestige. |
| `LordAi.TraitTags.Generosity` | Generosidade | `growth,food,loyalty` | — | por save | Tags de projeto (separadas por vírgula) que este traço favorece. Tags: income, trade, growth, food, climate, defense, military, loyalty, health, long_term, prestige. |
| `LordAi.TraitTags.Valor` | Bravura | `defense,military` | — | por save | Tags de projeto (separadas por vírgula) que este traço favorece. Tags: income, trade, growth, food, climate, defense, military, loyalty, health, long_term, prestige. |
| `LordAi.TraitTags.Mercy` | Misericórdia | `health,climate` | — | por save | Tags de projeto (separadas por vírgula) que este traço favorece. Tags: income, trade, growth, food, climate, defense, military, loyalty, health, long_term, prestige. |
| `LordAi.TraitTags.Honor` | Honra | `loyalty,long_term,prestige` | — | por save | Tags de projeto (separadas por vírgula) que este traço favorece. Tags: income, trade, growth, food, climate, defense, military, loyalty, health, long_term, prestige. |

#### 6. Projetos

| ID | Nome | Padrão | Faixa | Escopo | Descrição |
|---|---|---|---|---|---|
| `Projects.MaxActivePerVillage` | Projetos ativos por vila | 3 | 1 – 20 | por save | Máximo de projetos em construção/operação ao mesmo tempo na mesma vila. |
| `Projects.AllowForeignVillages` | Investir em vilas alheias | desligado | — | por save | Permite investir em vilas que não são do seu clã (o retorno segue a regra 'Quem recebe o retorno'). |
| `Projects.PauseWhenRaided` | Pausar efeitos em vila saqueada | ligado | — | por save | Enquanto a vila está sendo saqueada ou se recuperando do saque, os efeitos diários dos projetos ficam parados. |
| `Projects.UnpaidUpkeepSuspends` | Manutenção não paga suspende | ligado | — | por save | Se o pagador não tiver ouro/influência para a manutenção, os benefícios do projeto param até pagar. |
| `Projects.HistoryPerVillage` | Histórico por vila | 20 | 0 – 200 | por save | Quantos projetos concluídos/cancelados ficam guardados por vila no save. |

#### 7. IA externa

| ID | Nome | Padrão | Faixa | Escopo | Descrição |
|---|---|---|---|---|---|
| `Ai.Enabled` | Ativar IA externa | desligado | — | global | Liga a conexão com o provedor (precisa de chave). Os recursos de IA (perfil dos clãs, etc.) têm liga/desliga próprio; a decisão dos lordes por IA também exige o modo 'IA externa' (grupo 1). |
| `Ai.Provider` | Provedor | NanoGPT | — | global | Provedor de IA. Opções: NanoGPT. |
| `Ai.BaseUrl` | URL base | `https://nano-gpt.com/api/v1` | — | global | Endereço da API compatível com OpenAI. |
| `Ai.Model` | Modelo | (vazio) | — | global | Identificador do modelo no provedor. |
| `Ai.ApiKey` | Chave de API | (vazio) | — | global | Nunca é gravada em log. |
| `Ai.TimeoutSeconds` | Timeout (s) | 60 | 3 – 120 | global | Tempo máximo de uma chamada antes de cair nas regras. |
| `Ai.BatchSize` | Tamanho do lote | 20 | 1 – 100 | global | Quantos clãs vão em uma única chamada. |
| `Ai.CacheEnabled` | Usar cache | ligado | — | global | Reaproveita respostas para estados parecidos. |
| `Ai.CacheTtlDays` | Validade do cache (dias de jogo) | 7 | 0 – 60 | global | 0 = sem cache. |
| `Ai.FrequencyDays` | Frequência (dias) | 7 | 1 – 60 | global | A cada quantos dias de jogo é feita a chamada em lote. |
| `Ai.UseNarrative` | Usar narrativa | ligado | — | global | Pede à IA textos narrativos para eventos e relatórios. |
| `Ai.AutoFallback` | Fallback automático | ligado | — | global | Se a IA falhar, usa as regras sem avisar (só no log). |
| `Ai.MaxCallsPerDay` | Máximo de chamadas por dia | 10 | 0 – 500 | global | Limite de chamadas à IA por dia de jogo, somando todos os recursos. 0 = sem limite. |
| `Ai.MaxParallelRequests` | Chamadas simultâneas | 2 | 1 – 10 | global | Quantas chamadas podem estar em andamento ao mesmo tempo. |
| `Ai.UseCustomPrompts` | Usar prompts personalizados | ligado | — | global | Usa os arquivos de Configs/Statecraft/prompts quando existirem (comando statecraft.ai prompts export). Senão, os padrões do mod. |
| `Ai.LogTraffic` | Gravar conversas com a IA | desligado | — | global | Grava prompt e resposta completos em Configs/Statecraft/ai_traffic.log, para ajustar os prompts. A chave nunca é gravada. |
| `Ai.JsonMode` | Modo JSON | desligado | — | global | Pede ao provedor resposta só em JSON (response_format). Reduz respostas ilegíveis, mas nem todo modelo aceita: se as chamadas passarem a falhar com HTTP 400, desligue. |

#### 7.1 IA – Perfil dos clãs

| ID | Nome | Padrão | Faixa | Escopo | Descrição |
|---|---|---|---|---|---|
| `AiProfiles.Enabled` | Gerar perfil dos clãs | ligado | — | por save | Perfil político de cada clã (ganância, piedade, honra, lealdade ao governante, ousadia, aliados e inimigos), usado pelas votações do reino. Sem IA, é calculado pelos traços. |
| `AiProfiles.UseAi` | Usar a IA externa | ligado | — | por save | Pede o perfil à IA (precisa da IA externa ligada e com chave). Desligado ou sem IA: perfil pelas regras. |
| `AiProfiles.AiOnlyPlayerKingdom` | IA só no reino do jogador | ligado | — | por save | Perfil completo (todos os membros, IA) só para os clãs do reino do jogador. Os outros recebem perfil pelas regras, sem gastar tokens. Se o jogador entrar em outro reino, os perfis são refeitos. |
| `AiProfiles.OthersLeaderOnly` | Outros reinos: só o líder | ligado | — | por save | Nos clãs fora do perfil completo, só a personalidade do líder conta. |
| `AiProfiles.IntervalDays` | Intervalo (dias) | 100 | 10 – 1000 | por save | A cada quantos dias (ano de 84 dias) o perfil de um clã é refeito. |
| `AiProfiles.RegenerateOnLeaderChange` | Refazer ao trocar o líder | ligado | — | por save | Quando o líder do clã muda, o perfil é refeito sem esperar o intervalo. |
| `AiProfiles.LeaderWeight` | Peso do líder | 3 | 0 – 10 | por save | Peso do líder na média do clã. |
| `AiProfiles.MemberWeight` | Peso de cada membro | 1 | 0 – 10 | por save | Peso de cada outro membro adulto. 0 = só o líder conta. |
| `AiProfiles.MaxMembers` | Membros por clã | 6 | 1 – 20 | global | Quantos membros (líder primeiro, depois os mais velhos) entram no perfil. |
| `AiProfiles.BioMaxChars` | Tamanho da biografia | 600 | 0 – 4000 | global | Caracteres da biografia de cada membro enviados à IA. 0 = só traços. |
| `AiProfiles.UseChatAiBio` | Biografia do ChatAi | ligado | — | global | Usa a biografia gerada pelo ChatAi (biography.txt, só leitura) quando existir. |
| `AiProfiles.UseEncyclopedia` | Texto da enciclopédia | ligado | — | global | Sem biografia do ChatAi, usa o texto da enciclopédia do jogo. |
| `AiProfiles.HistoryEntries` | Feitos recentes | 5 | 0 – 20 | global | Quantos registros recentes das vilas (investimentos, saques, manutenção não paga) do clã entram no perfil. |
| `AiProfiles.RelationCandidates` | Clãs para aliados/inimigos | 6 | 0 – 20 | global | Quantos clãs do reino (os de relação mais forte, a favor ou contra) a IA considera para aliados e inimigos. |
| `AiProfiles.RelationThreshold` | Relação para aliado/inimigo | 30 | 1 – 100 | por save | Sem IA: relação a partir da qual um clã é aliado (ou, negativa, inimigo). Também é a escala da lealdade ao governante. |
| `AiProfiles.IncludeMinorFactions` | Incluir facções menores | desligado | — | por save | Gera perfil também para facções menores sem reino. |
| `AiProfiles.RequestsPerDay` | Chamadas por dia | 2 | 1 – 50 | global | Máximo de lotes de perfis pedidos à IA por dia de jogo (também vale o limite geral da IA). |
| `AiProfiles.Model` | Modelo | (vazio) | — | global | Modelo só para os perfis. Vazio = o modelo da IA externa. |
| `AiProfiles.Temperature` | Temperatura | 0,4 | 0 – 2 | global | Criatividade da resposta. Baixa = mais fiel aos traços. |
| `AiProfiles.MaxTokens` | Tokens de resposta | 8000 | 200 – 16000 | global | Máximo de tokens da resposta de um lote. |
| `AiProfiles.SummaryMaxWords` | Palavras do resumo | 50 | 10 – 200 | global | Tamanho pedido para o resumo de cada clã. |
| `AiProfiles.SummaryMaxChars` | Limite do resumo | 500 | 50 – 2000 | global | Caracteres guardados do resumo (o resto é cortado). |
| `AiProfiles.Language` | Idioma | `English` | — | global | Idioma do resumo e dos valores. Inglês gasta menos tokens. |

#### 7.2 IA – Tribunal

| ID | Nome | Padrão | Faixa | Escopo | Descrição |
|---|---|---|---|---|---|
| `Court.Enabled` | Tribunal ativo | ligado | — | por save | Sessões da corte do reino (julgamentos). Só funciona com a IA externa conectada. |
| `Court.JurySize` | Casas no júri | 5 | 1 – 15 | por save | Quantas casas o governante sorteia para opinar (sem contar acusador, réu e o clã do governante). |
| `Court.AutoScope` | Acusações dos lordes de IA | Todos os reinos | — | por save | Onde os lordes de IA abrem julgamentos sozinhos. Cada reino faz uma sessão a cada intervalo; só há caso se as regras acharem um motivo forte (sem motivo, nenhuma chamada à IA). Reinos sem o jogador se resolvem sozinhos. Opções: Todos os reinos, Só o reino do jogador, Desligado. |
| `Court.SessionIntervalDays` | Intervalo das sessões (dias) | 21 | 3 – 336 | por save | A cada quantos dias (ano de 84) a corte de cada reino se reúne. No máximo um caso por sessão. |
| `Court.MinMotive` | Motivo mínimo | 4 | 0,5 – 20 | por save | Força mínima da queixa para um lorde acusar. Soma dos fatos (execução, feudo perdido, revolta, mau governo, saque, manutenção não paga, rumor), ajustada pelo papel do acusador, traços e relação. Maior = menos julgamentos. |
| `Court.MotiveUnpaid` | Peso: manutenção não paga | 2 | 0 – 10 | por save | Quanto cada registro recente de manutenção não paga soma ao motivo contra o clã. |
| `Court.MotiveRaid` | Peso: saque no próprio reino | 3 | 0 – 10 | por save | Quanto cada saque recente a uma vila do próprio reino soma ao motivo contra o clã. |
| `Court.FactDays` | Memória das queixas (dias) | 84 | 7 – 336 | por save | Por quantos dias (ano de 84) um fato (execução, feudo perdido, revolta, rumor) ainda pode virar acusação. |
| `Court.GrudgeOnly` | Inimizade basta | desligado | — | por save | Ligado: uma relação ruim sozinha já é motivo (comportamento antigo). Desligado: precisa de um fato; a relação só aumenta ou diminui a vontade de acusar. |
| `Court.RelationFactor` | Peso da relação | 0,3 | 0 – 1 | por save | Quanto a relação muda o motivo: relação -50 ou pior multiplica por (1 + este valor); +50 ou melhor, por (1 - este valor). |
| `Court.TraitWeight` | Peso dos traços | 0,2 | 0 – 0,5 | por save | Cada nível do traço ligado ao fato (misericórdia em execuções, honra em revoltas e rumores...) multiplica o motivo do acusador por (1 + este valor). |
| `Court.RoleVictim` | Papel: vítima | 1,5 | 0 – 3 | por save | Multiplicador quando quem acusa é a casa ofendida (vila saqueada, executado da própria casa). |
| `Court.RoleKin` | Papel: parente | 1,25 | 0 – 3 | por save | Multiplicador quando quem acusa é parente da vítima (pai, mãe, cônjuge, filho, irmão) em outra casa. |
| `Court.RoleRuler` | Papel: governante | 1 | 0 – 3 | por save | Multiplicador quando quem acusa é o governante (ofensas contra o reino: feudo perdido, revolta, mau governo). |
| `Court.RoleThird` | Papel: terceiro | 0,6 | 0 – 3 | por save | Multiplicador quando quem acusa é uma casa sem ligação com o fato, movida pelos traços. |
| `Court.MotiveExecution` | Peso: execução | 6 | 0 – 20 | por save | Motivo base quando um lorde executa alguém. |
| `Court.MotiveFiefLost` | Peso: feudo perdido | 3 | 0 – 20 | por save | Motivo base quando um lorde perde uma cidade ou castelo num cerco. |
| `Court.MotiveRebellion` | Peso: revolta | 5 | 0 – 20 | por save | Motivo base quando um feudo se revolta contra o seu senhor. |
| `Court.MotiveMisrule` | Peso: mau governo | 4 | 0 – 20 | por save | Motivo base quando um feudo passa muitos dias com lealdade ou segurança baixas, ou sem comida. |
| `Court.MotiveRumor` | Peso: rumor | 1,5 | 0 – 20 | por save | Motivo base de um rumor de taverna do ChatAi que cita o lorde. Sozinho raramente basta; vira prova citada na acusação. |
| `Court.MotiveHoard` | Peso: acúmulo de feudos | 1,5 | 0 – 20 | por save | Motivo base contra quem tem muitos feudos, para casas sem nenhum. |
| `Court.MisruleLoyalty` | Mau governo: lealdade | 25 | 0 – 100 | por save | Abaixo desta lealdade o dia conta como mau governo. |
| `Court.MisruleSecurity` | Mau governo: segurança | 20 | 0 – 100 | por save | Abaixo desta segurança o dia conta como mau governo. Comida zerada também conta (fora de cerco). |
| `Court.MisruleDays` | Mau governo: dias seguidos | 14 | 1 – 84 | por save | Quantos dias seguidos (ano de 84) de mau governo viram uma queixa. |
| `Court.HoardMinFiefs` | Acúmulo: mínimo de feudos | 4 | 1 – 30 | por save | A partir de quantos feudos um clã é visto como acumulador. |
| `Court.WorldEvents` | Ler eventos do ChatAi | ligado | — | por save | Lê o world_events.json do ChatAi (só leitura, sem IA) para os rumores de taverna. |
| `Court.RumorCount` | Rumores lidos | 15 | 0 – 50 | por save | Quantos rumores mais recentes do ChatAi são considerados. 0 = nenhum. |
| `Court.RumorMaxPerCase` | Rumores por caso | 2 | 0 – 10 | por save | Quantos rumores no máximo somam ao motivo de um mesmo caso. |
| `Court.PlayerCanBeAccused` | Jogador pode ser réu | ligado | — | por save | Os lordes de IA podem acusar você. Você escreve a sua defesa na tela da corte. |
| `Court.PlayerMaxChars` | Tamanho da sua fala | 400 | 50 – 500 | global | Máximo de caracteres de cada fala sua na corte. |
| `Court.ViewHotkey` | Tecla da corte | F9 | — | global | No mapa: abre o caso em que você participa ou o último julgamento do seu reino, para ler. Também: statecraft.court view. Opções: Nenhuma, F9, F10, F11, F12. |
| `Court.ViewHotkeyCtrl` | Exigir Ctrl | ligado | — | global | A tecla da corte só funciona com Ctrl pressionado. |
| `Court.ExcludePlayerFromJury` | Jogador fora do júri | desligado | — | por save | O clã do jogador nunca é sorteado para o júri. Desligado: quando sorteado, você fala por último no júri, na tela da corte (a IA nunca vota por você). |
| `Court.AccuseInfluenceCost` | Influência para acusar | 50 | 0 – 1000 | por save | Custo pago pelo clã acusador para abrir o processo. |
| `Court.OverruleInfluenceCost` | Influência para contrariar o júri | 100 | 0 – 2000 | por save | Custo pago pelo governante para dar um veredito diferente do júri. Sem influência, vale o júri. |
| `Court.ImmunityDays` | Imunidade após julgamento (dias) | 21 | 0 – 336 | por save | Dias (ano de 84) em que o réu não pode ser julgado de novo. |
| `Court.FineMax` | Multa máxima | 50000 | 0 – 1000000 | por save | Teto absoluto de uma multa. Ela também nunca passa do que o clã pode pagar sem tocar na reserva. |
| `Court.FineDestination` | Destino da multa | Todas as casas | — | por save | Para onde vai o ouro das multas. Padrão: dividido igualmente entre todas as casas do reino (menos a do réu). 'Escolha da IA' deixa o governante decidir no julgamento. Opções: Todas as casas, Governante, Acusador (indenização), Escolha da IA. |
| `Court.AllowCompensation` | Indenização a uma casa | ligado | — | por save | Com o destino 'Todas as casas': em casos raros de ofensa pessoal contra uma casa (adultério, dano a um parente, roubo do clã), o governante pode dar a multa inteira à casa ofendida, explicando o motivo. |
| `Court.LordReserve` | Reserva de cada lorde | 10000 | 0 – 500000 | por save | Ouro que cada lorde sempre mantém: multas e contribuições só saem do que passa disso. |
| `Court.MaxSpareFraction` | Fração máxima do excedente | 0,5 | 0,05 – 1 | por save | Do ouro acima da reserva, quanto pode ser tirado de uma vez. |
| `Court.KingdomButton` | Botão na tela do reino | ligado | — | global | Mostra o botão "Corte do reino" na tela do reino (tecla K): acusar um lorde, fazer uma petição ou ler o último caso. |
| `Court.ButtonMarginLeft` | Botão: distância da esquerda | 600 | 0 – 3000 | global | Posição do botão "Corte do reino" na tela do reino, em pixels a partir do canto inferior esquerdo. |
| `Court.ButtonMarginBottom` | Botão: distância de baixo | 110 | 0 – 2000 | global | Posição vertical do botão "Corte do reino", em pixels a partir de baixo. |
| `Court.PetitionEnabled` | Petições de apoio | ligado | — | por save | Lordes (e o jogador) podem pedir à corte ouro para uma vila ou projeto. Se aprovada, as casas do reino contribuem em partes iguais, sem nunca chegar perto da falência. |
| `Court.PetitionInfluenceCost` | Custo de influência da petição | 20 | 0 – 500 | por save | Influência que o requerente paga para levar a petição à corte (devolvida se o caso for arquivado). |
| `Court.PetitionMin` | Petição mínima | 1000 | 100 – 100000 | por save | Menor valor que se pode pedir. |
| `Court.PetitionMax` | Petição máxima | 100000 | 1000 – 2000000 | por save | Maior valor que se pode pedir (e conceder). |
| `Court.PetitionCooldownDays` | Intervalo entre petições (dias) | 42 | 0 – 336 | por save | Dias (ano de 84) até o mesmo clã poder pedir de novo, aprovado ou não. |
| `Court.PetitionPlayerPays` | Seu clã contribui | ligado | — | por save | Se aprovada uma petição de outro clã, o seu clã também paga a parte dele (com aviso). Desligado: seu clã fica fora da divisão. |
| `Court.PetitionSpendDays` | Prazo para gastar (dias) | 14 | 1 – 168 | por save | Dias (ano de 84) para o requerente gastar o ouro em obras na vila. Lordes de IA tentam iniciar a obra na hora. |
| `Court.EmbezzleTolerance` | Tolerância de desvio | 0,2 | 0 – 1 | por save | Fração do valor concedido que pode sobrar sem ser desvio. Ex.: 0,2 = gastar ao menos 80%. Pedir mais do que a obra custa e embolsar a diferença conta como desvio. |
| `Court.EmbezzleDetectChance` | Chance de descobrir o desvio | 0,6 | 0 – 1 | por save | No fim do prazo, chance de alguém notar o desvio. Descoberto, a casa que mais pagou abre um julgamento por desvio de fundos (o jogador também pode ser o réu). |
| `Court.AutoPetitions` | Petições dos lordes de IA | ligado | — | por save | Nas sessões automáticas, lordes de IA sem ouro para uma obra que querem podem pedir à corte. |
| `Court.PetitionChance` | Chance de petição na sessão | 0,5 | 0 – 1 | por save | Em cada sessão automática, chance de a pauta ser uma petição (se algum lorde tiver uma) em vez de uma acusação. |
| `Court.PetitionGreedMarkup` | Exagero dos gananciosos | 0,5 | 0 – 3 | por save | Lordes gananciosos ou ardilosos (perfil do clã) pedem até esta fração a mais do que a obra custa. |
| `Court.RelationPenaltyMax` | Pena máxima de relação | 20 | 0 – 100 | por save | Maior perda de relação do réu com o governante. |
| `Court.RenownPenaltyMax` | Pena máxima de renome | 50 | 0 – 1000 | por save | Maior perda de renome do clã do réu (o nível do clã não cai). |
| `Court.FiefPenalty` | Pena: perder um feudo | ligado | — | por save | Para faltas graves ligadas ao governo de um feudo (abandono, fome do povo). Se a corte condenar, o feudo vai para a votação do próprio jogo sobre quem o recebe; o clã do réu fica de fora. |
| `Court.FiefPenaltyKeepLast` | Proteger o último feudo | ligado | — | por save | Um clã com um único feudo não pode perdê-lo pela corte. |
| `Court.ExpelMode` | Pena: expulsão do reino | Votação do reino | — | por save | Para traição ou faltas muito graves. Votação: a condenação abre a votação de expulsão do próprio jogo, e o clã sai se ela passar. Direta: a corte expulsa na hora. Opções: Votação do reino, Direta (decisão da corte), Desligada. |
| `Court.ConvictRelation` | Relação réu-acusador ao condenar | -10 | -50 – 0 | por save | Mudança de relação entre o réu e o acusador quando há condenação. |
| `Court.AcquitRelation` | Relação réu-acusador ao absolver | -5 | -50 – 0 | por save | Mudança de relação entre o réu e o acusador quando há absolvição. |
| `Court.JurorVoteRelation` | Relação pelo voto (réu/requerente) | 2 | 0 – 20 | por save | Quem defende o réu (absolver) ganha esta relação com ele, e quem pede a condenação perde. Nas petições, quem apoia ganha com o requerente. Vale também para o seu voto. |
| `Court.JurorVoteRelationAccuser` | Relação pelo voto (acusador) | 1 | 0 – 20 | por save | Quem vota com o acusador ganha esta relação com ele, e quem vota contra perde. Nas petições, quem rejeita perde com o requerente. |
| `Court.SpeechRelationMax` | Relação pelas palavras (máx.) | 3 | 0 – 20 | por save | A IA aponta falas que ofendem ou agradam alguém (uma alfinetada no governante, um elogio ao réu). Cada efeito muda a relação entre os dois em no máximo este valor. 0 = desligado. |
| `Court.MaxStoredCases` | Casos guardados | 30 | 5 – 200 | por save | Quantos julgamentos ficam no save para consulta (statecraft.court). |
| `Court.NotifyChatAi` | Contar ao ChatAi | ligado | — | global | Envia o resultado como World Event aos participantes (precisa da integração com o ChatAi). |
| `Court.PublicNews` | Notícia pública no ChatAi | Todos os julgamentos | — | global | O resultado vira notícia que todos os NPCs do ChatAi conhecem (o ChatAi põe as 5 notícias públicas mais recentes no prompt de cada NPC). Os participantes recebem o evento de qualquer forma. Opções: Todos os julgamentos, Só condenações, Desligado. |
| `Court.ShowResult` | Janela com o resultado | Só o reino do jogador | — | global | Quando a corte decide, mostra uma janela com o veredito e a pena, com um botão para ler a sessão. Casos em que você participa sempre aparecem (exceto com Desligado). Aparece quando o mapa estiver livre. Opções: Só o reino do jogador, Todos os reinos, Desligado. |
| `Court.HistoryEntries` | Feitos no dossiê | 6 | 0 – 20 | global | Quantos registros recentes das vilas do clã do réu vão como fatos para a IA. |
| `Court.BioMaxChars` | Biografia no dossiê | 400 | 0 – 3000 | global | Caracteres da biografia do réu e do acusador (ChatAi ou enciclopédia). 0 = só traços. |
| `Court.SpeechMaxWords` | Palavras por fala | 40 | 10 – 150 | global | Tamanho de cada fala na sessão. |
| `Court.Language` | Idioma das falas | `Portuguese (Brazil)` | — | global | Idioma em que a IA escreve a sessão. |
| `Court.Model` | Modelo | (vazio) | — | global | Modelo só para o tribunal. Vazio = o modelo da IA externa. |
| `Court.Temperature` | Temperatura | 0,8 | 0 – 2 | global | Criatividade das falas. |
| `Court.MaxTokens` | Tokens de resposta | 6000 | 300 – 16000 | global | Máximo de tokens da resposta de uma sessão. |

#### 8. Interface

| ID | Nome | Padrão | Faixa | Escopo | Descrição |
|---|---|---|---|---|---|
| `Ui.ShowCost` | Mostrar custo | ligado | — | global | Coluna na lista de projetos. |
| `Ui.ShowGain` | Mostrar ganho | ligado | — | global | Coluna na lista de projetos. |
| `Ui.ShowAiRule` | Mostrar regra de IA | ligado | — | global | Coluna na lista de projetos. |
| `Ui.ShowPositive` | Mostrar bônus positivos | ligado | — | global | Coluna na lista de projetos. |
| `Ui.ShowNegative` | Mostrar bônus negativos | ligado | — | global | Coluna na lista de projetos. |
| `Ui.SortBy` | Ordenar por | Nome | — | global | Ordem da lista de projetos. Opções: Nome, Custo, Ganho. |
| `Ui.SortDescending` | Ordem decrescente | desligado | — | global | Inverte a ordenação. |
| `Ui.MaxRows` | Tamanho máximo da lista | 100 | 5 – 500 | global | Linhas exibidas na tela de projetos. |

#### 9. Extensibilidade

| ID | Nome | Padrão | Faixa | Escopo | Descrição |
|---|---|---|---|---|---|
| `Ext.AllowThirdPartyProjects` | Permitir projetos de terceiros | ligado | — | global | Projetos de outros mods (C# ou village_projects.xml). As entradas no MCM se atualizam ao carregar uma campanha. |
| `Ext.AllowThirdPartyEvents` | Permitir eventos de terceiros | ligado | — | global | Eventos de outros mods. As entradas no MCM se atualizam ao carregar uma campanha. |
| `Ext.StrictValidation` | Validação estrita | desligado | — | global | Ligado: qualquer aviso rejeita o projeto/evento. Desligado: só erros rejeitam. *(exige reiniciar)* |
| `Ext.LogLevel` | Nível de log | Info | — | global | Detalhe do arquivo Documents\Mount and Blade II Bannerlord\Configs\Statecraft\Statecraft.log. Opções: Debug, Info, Aviso, Erro. |

#### 9.1 Integração com ChatAi

| ID | Nome | Padrão | Faixa | Escopo | Descrição |
|---|---|---|---|---|---|
| `ChatAi.Enabled` | Contar aos NPCs do ChatAi | ligado | — | por save | Se o ChatAi estiver instalado, os lordes e notáveis envolvidos ficam sabendo dos investimentos e eventos da vila (aparecem nos eventos recentes deles; requer World Events ligado no ChatAi). |
| `ChatAi.NotifyLordInvestments` | Incluir investimentos dos lordes | ligado | — | por save | Também avisar sobre investimentos feitos pela IA dos lordes, não só pelos seus. |
| `ChatAi.NotifyCompletion` | Avisar obras concluídas | ligado | — | por save | Avisar quando um projeto fica pronto. |
| `ChatAi.NotifyVillageEvents` | Avisar eventos da vila | ligado | — | por save | Avisar o dono e os notáveis sobre frio, bandidos, catástrofes e boas colheitas. |
| `ChatAi.IncludeNotables` | Incluir notáveis da vila | ligado | — | por save | Além do investidor e do dono, os notáveis da vila (chefe etc.) também ficam sabendo. |
| `ChatAi.PublicNewsMinCost` | Custo para virar notícia pública | 15000 | 0 – 1000000 | por save | Investimentos a partir deste valor viram boato que todos os NPCs ouvem. 0 = nunca. |
| `ChatAi.Dossier` | Dossiê das vilas nos NPCs | ligado | — | por save | Uma vez por dia, cada lorde dono, notável, benfeitor ou malfeitor recebe na ficha do ChatAi um resumo das vilas que lhe dizem respeito. Só NPCs com quem já houve conversa. Desligar remove o resumo. |
| `ChatAi.DossierMaxVillages` | Vilas por dossiê | 4 | 1 – 20 | por save | Máximo de vilas detalhadas no resumo de um lorde (as com mais acontecimentos recentes primeiro). |
| `ChatAi.DossierMaxRelations` | Lembranças de outras vilas | 5 | 0 – 20 | por save | Máximo de linhas sobre como outras vilas veem o NPC (benfeitor ou malfeitor). |
| `ChatAi.DossierMaxChars` | Tamanho máximo do dossiê | 1500 | 200 – 6000 | por save | Caracteres no máximo (vai em todo prompt do NPC: mais texto = mais custo). |
| `ChatAi.Deals` | Acordos pelo chat (experimental) | desligado | — | por save | Um lorde convencido numa conversa do ChatAi pode financiar um projeto numa vila dele. Precisa do Planning Step do ChatAi ligado. A IA só sugere: o mod confere dono, ouro, limites e (opcional) os traços do lorde. |
| `ChatAi.DealsConfirm` | Confirmar acordos | ligado | — | por save | Pergunta antes de executar um acordo detectado na conversa (protege contra erro de leitura da IA). |
| `ChatAi.DealsRespectTraits` | Acordos respeitam os traços | ligado | — | por save | Recusa projetos que o lorde acharia lentos demais para se pagar (mesma regra da IA dos lordes). |
| `ChatAi.DealsMaxOptions` | Opções na ficha do lorde | 6 | 1 – 20 | por save | Quantos projetos possíveis (com custo e payback) a ficha do lorde lista para ele poder negociar. |
| `ChatAi.DealsCooldownDays` | Intervalo entre acordos (dias) | 14 | 0 – 336 | por save | Dias (ano de referência de 84) até o mesmo lorde aceitar outro acordo. 0 = sem limite. |
| `ChatAi.DealsScanIntervalHours` | Verificar acordos a cada (horas) | 1 | 1 – 24 | por save | De quantas em quantas horas de jogo o mod lê as conversas novas do ChatAi. |

#### 9.2 Histórico das vilas

| ID | Nome | Padrão | Faixa | Escopo | Descrição |
|---|---|---|---|---|---|
| `Dossier.MaxEntries` | Registros por vila | 20 | 1 – 200 | por save | Quantos acontecimentos (investimentos, saques, manutenção não paga, eventos) cada vila guarda; os mais antigos são esquecidos. |

#### 10. Desenvolvimento

| ID | Nome | Padrão | Faixa | Escopo | Descrição |
|---|---|---|---|---|---|
| `Dev.PanelEnabled` | Painel de desenvolvimento | ligado | — | global | Painel lateral (WebView2) com logs e atividade do mod. Requer o Microsoft Edge WebView2 Runtime (já vem no Windows 10/11). Não funciona em tela cheia exclusiva: use janela ou tela cheia sem bordas. |
| `Dev.PanelHotkey` | Tecla do painel | F10 | — | global | Abre e fecha o painel. Também: comando de console statecraft.panel. Opções: Nenhuma, F9, F10, F11, F12. |
| `Dev.PanelHotkeyCtrl` | Exigir Ctrl | ligado | — | global | A tecla do painel só funciona com Ctrl pressionado (evita conflito com atalhos do jogo e de outros mods). |
| `Dev.PanelWidthPercent` | Largura do painel (%) | 35 | 20 – 70 | global | Largura do painel em porcentagem da janela do jogo; ele fica preso à borda direita. |
| `Dev.LogBufferSize` | Linhas de log no painel | 3000 | 100 – 20000 | global | Quantas linhas recentes o painel guarda em memória (inclui Debug, mesmo se o arquivo de log estiver em Info). |
| `Dev.RefreshMs` | Atualização (ms) | 1000 | 250 – 10000 | global | Intervalo com que o painel busca novas linhas e atividade. |
