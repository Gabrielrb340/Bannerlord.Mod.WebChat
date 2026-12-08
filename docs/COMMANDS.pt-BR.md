# Statecraft: comandos de console

Todos os comandos começam com `statecraft.` e são digitados no console do jogo. O console separa os argumentos por espaço.

**Como indicar heróis, clãs, vilas e reinos:**
- **Herói:** `StringId` (ex.: `lord_1_15`), nome sem espaços ou `me` (o seu personagem).
- **Clã:** `StringId`, nome exato ou parte do nome.
- **Vila:** nome ou `StringId`. Sem esse argumento, vale a vila onde você está.
- **Reino:** `StringId` (ex.: `empire`). Sem esse argumento, vale o seu reino.

A maioria dos comandos exige uma campanha carregada. Os textos de resposta saem em inglês, menos o `statecraft.village`.

## Geral

| Comando | O que faz |
|---|---|
| `statecraft.config [prefixo]` | Mostra o valor atual de cada configuração e de onde ele vem (XML, MCM global ou MCM do save). Segredos aparecem mascarados. Ex.: `statecraft.config Court` |
| `statecraft.state` | Resumo do estado salvo: vilas com dados, projetos ativos e no histórico, tamanho do JSON. |
| `statecraft.activity [dias]` | O que o mod fez por dia nesta sessão (ticks, investimentos, pagamentos, eventos). Padrão: 7 dias. |
| `statecraft.panel` | Abre ou fecha o painel de desenvolvimento (WebView2), como a tecla de atalho. |
| `statecraft.reset` | Abre a confirmação do **reset total** do mod neste save, o mesmo botão do MCM ("Statecraft - Este save", "Apagar tudo do mod neste save"). Apaga todos os projetos das vilas, os registros das vilas e a corte; mantém os perfis dos clãs. Só vale depois de salvar. |
| `statecraft.reset confirm` | Faz o reset direto, sem janela de confirmação. |

## Projetos e vilas

| Comando | O que faz |
|---|---|
| `statecraft.projects` | Lista os projetos registrados: ligado ou desligado, origem, preço **efetivo**, dias de obra, ganho, atraso do ganho, payback e manutenção por ano. |
| `statecraft.village [vila]` | Ficha da vila: dono, Hearth, bem-estar (saúde, segurança, comida, infraestrutura, traumas), efeito na produção, projetos ativos e últimos eventos. |
| `statecraft.invest <projectId> [vila]` | Investe como **o seu clã**, com todas as verificações e custos normais. Ex.: `statecraft.invest villageinvest.well_aqueduct Lamesa` |
| `statecraft.terrain [vila]` | Tipos de terreno em volta da vila. |
| `statecraft.terrain <projectId> all` | Quantas vilas atendem ao terreno exigido pelo projeto, com exemplos. |
| `statecraft.event <eventId> [vila]` | Dispara um evento agora, ignorando chance e cooldown; a mitigação continua valendo. Sem argumentos, lista os eventos. |

## IA dos lordes (investimentos)

| Comando | O que faz |
|---|---|
| `statecraft.lordai <clã>` | Prévia: se o clã pode investir, as vilas dele e as 15 melhores opções com nota (sem aleatoriedade). Não investe. |
| `statecraft.lordai run <clã>` | Executa agora uma decisão real do clã, com os mesmos limites. |

## ChatAi

| Comando | O que faz |
|---|---|
| `statecraft.chatai` | Estado da ponte (World Events), do dossiê e dos acordos. |
| `statecraft.chatai dossier <herói>` | Mostra o dossiê de vilas que o herói recebe no ChatAi. |
| `statecraft.chatai refresh` | Grava ou atualiza os dossiês agora. |
| `statecraft.chatai deals` | Lê os pensamentos novos do ChatAi (`thoughts.json`) e processa os acordos. |
| `statecraft.chatai clean` | Remove as entradas do Statecraft da memória e dos arquivos do ChatAi. **Use antes de remover o mod.** |

## IA externa

| Comando | O que faz |
|---|---|
| `statecraft.ai` | Conexão, modelo, chamadas de hoje e o limite diário, último erro e perfis de clã. |
| `statecraft.ai test` | Faz uma chamada mínima para testar chave, URL e modelo. Conta no limite diário. |
| `statecraft.ai profile <clã>` | Perfil político do clã. |
| `statecraft.ai refresh <clã\|all>` | Descarta um perfil (ou todos) e gera de novo, respeitando os limites. |
| `statecraft.ai preview profile <clã>` | Grava o prompt montado em `ai_preview.txt`. Nada é enviado. |
| `statecraft.ai prompts` | Lista os prompts e de onde cada um vem (padrão ou do usuário). |
| `statecraft.ai prompts export [force]` | Copia os prompts padrão para `Configs\Statecraft\prompts` para edição; `force` sobrescreve os que já existem. Para que sejam usados, ligue "Usar prompts personalizados". |
| `statecraft.ai prompts reload` | Relê os arquivos de prompt. |

## Corte do reino

A corte exige a IA externa conectada. Atalhos: o botão **"Corte do reino"** na tela do reino e **Ctrl+F9** (`Court.ViewHotkey`), que abre a sessão pendente ou, sem ela, o menu da corte.

### Estado e leitura

| Comando | O que faz |
|---|---|
| `statecraft.court` | Estado (ligada, IA conectada), se você pode ser sorteado para o júri e os 5 últimos casos. |
| `statecraft.court show <id\|last>` | Transcrição completa de um caso no console. |
| `statecraft.court view [id]` | Abre a tela da corte com o caso indicado ou, sem id, com o último. |
| `statecraft.court menu` | Abre o menu da corte: acusar, pedir apoio, ler o último caso. |

### Acusações

| Comando | O que faz |
|---|---|
| `statecraft.court start <acusador> <réu> [acusação...]` | Abre um julgamento. Sem texto, a IA escreve a acusação. Ex.: `statecraft.court start me lord_1_15 Deixou Lamesa sem manutenção` |
| `statecraft.court preview <acusador> <réu> [acusação...]` | Grava o prompt do julgamento em `ai_preview.txt`. Nada é enviado nem cobrado. |
| `statecraft.court motives [reino]` | As 10 queixas mais fortes que passam do `Court.MinMotive`: acusador → réu, motivo e os fatos com o papel do acusador. |
| `statecraft.court facts [reino] [sync]` | Fatos guardados (execuções, feudos perdidos, revoltas, rumores), com dia e caso em que foram usados, e os contadores de mau governo. Com `sync`, relê os rumores do `world_events.json` do ChatAi. |
| `statecraft.court session [reino]` | Faz a sessão do reino acontecer agora: petição ou a queixa mais forte. O resultado sai no log (`Court: session ...`). |

### Petições (apoio financeiro)

| Comando | O que faz |
|---|---|
| `statecraft.court petition <herói\|me> <vila> <valor> [projectId\|-] [texto...]` | Abre uma petição. Use `-` quando não houver obra específica. Ex.: `statecraft.court petition lord_1_15 Lamesa 20000 - Lamesa precisa de ajuda` |
| `statecraft.court petitions [reino]` | A próxima petição que a IA faria nesse reino e as verbas concedidas em prestação de contas (gasto e prazo). |

### Teste de cobrança

| Comando | O que faz |
|---|---|
| `statecraft.court fine <clã> <valor>` | Simula quem do clã pagaria a multa e quanto, respeitando reserva e teto. Nenhum ouro é movido. |

## Mais informações

- O log do mod fica em `Documents\Mount and Blade II Bannerlord\Configs\Statecraft\Statecraft.log`.
- O que cada sistema faz está em `FEATURES.pt-BR.md`. A API para outros mods está em `API.md`.
