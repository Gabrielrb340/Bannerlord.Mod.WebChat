# Plano: Statecraft Framework + WebUi + Chat próprio

Estado: **proposta, aguardando aprovação** (08/12/2026). Nada implementado.

## 1. Objetivo

Trocar a dependência do ChatAi por um **chat com IA próprio**, com ações, e transformar o Statecraft numa
**plataforma aberta**. Outros modders escrevem código contra contratos públicos (ações, contexto, eventos,
telas HTML, fatos do mundo, prompts) sem tocar no núcleo e sem Harmony.

## 2. Princípios (valem para toda etapa)

| Princípio | Na prática |
|---|---|
| **Não é caixa-preta** | Tudo o que o núcleo usa para funcionar (ações, contexto do prompt, pausa, telas, fatos) passa pelos mesmos contratos que os modders usam. O núcleo é o **primeiro cliente** do Framework. |
| **Contrato separado da implementação** | Modders referenciam só `Statecraft.Framework.dll`. A implementação (`Statecraft.dll`) pode mudar à vontade. |
| **Versão do contrato** | `StatecraftFramework.Version` (SemVer). Quebrar o contrato exige um major novo. Membros novos entram como opcionais (métodos com implementação padrão em classes base `*Base`). |
| **Dependência soft** | Um addon funciona sem o Statecraft (padrão `NoInlining` do `ExampleAddon`). O núcleo continua sem referenciar MCM, Harmony nem ChatAi. WebView2 continua opcional. |
| **Thread principal** | Todo acesso à campanha acontece na thread principal. O Framework declara em cada callback em qual thread ele roda. |
| **IA só sugere** | Toda ação proposta pela IA passa por validação, limites e, se for pesada, confirmação do jogador. |
| **Nada hardcoded** | Configurações novas vão para `StatecraftConfig` + `statecraft_settings.xml` (+ MCM), com valores no ano de 84 dias via `TimeScale`. |
| **Save removível** | Só JSON dentro de `VillageInvest.State.json`, com teto de tamanho. Histórico bruto de chat fica em arquivo externo descartável. |
| **Isolamento de falhas** | Um handler de addon que lança exceção é registrado no log e desativado até o fim da sessão (como o `Registry<T>` já faz). Nunca derruba o jogo nem os outros addons. |
| **Sala limpa** | Nada copiado da pasta `ChatAi/`, nem código, nem nomes, nem o schema de ações. As ações são desenhadas a partir da API do jogo. |

## 3. Estrutura de assemblies e pastas

```
VillageInvest/
  src/
    Statecraft.Framework/          ← NOVO. "Pasta framework": só contratos. Referencia só TaleWorlds.* (sem WebView2, sem Newtonsoft na superfície pública)
      Statecraft.Framework.csproj  → Statecraft.Framework.dll
      StatecraftFramework.cs       entrada: Version, IsReady, Ready (evento), acesso aos serviços
      Addons/   Events/   Pause/   WebUi/   Ai/   Chat/   World/   Villages/   Court/ (depois)
    Statecraft/                    implementação (referencia o Framework)
      Framework/                   implementações internas dos serviços (EventBus, GamePause, WebUiHost, ChatService...)
      Api/                         → migra para Statecraft.Framework/Villages (ver F0)
    Statecraft.MCM/                sem mudança
  Module/
    WebUi/                         ← NOVO: sc.js (ponte), sc.css (tema), componentes comuns
    WebUi/pages/chat/              página do chat
    DevPanel/wwwroot/              (já existe; passa a usar sc.js)
  examples/
    Statecraft.ExampleAddon/       ampliado: uma ação de chat, um provedor de contexto, uma página HTML, um handler de evento
```

## 4. Superfície do Framework (contratos)

Namespaces `Statecraft.Framework.*`. Os nomes abaixo são a proposta. Os detalhes saem em cada etapa.

### 4.1 Entrada e addons
```csharp
public static class StatecraftFramework {
    Version Version { get; }
    bool IsReady { get; }                              // serviços prontos (campanha carregada)
    event Action Ready;
    IEventBus Events { get; }  IGamePause Pause { get; }  IWebUi WebUi { get; }
    IAiService Ai { get; }     IPromptLibrary Prompts { get; }  IChatService Chat { get; }
    IWorldFacts Facts { get; } // + registros de vilas (migrados da Api atual)
    void AddAddon(IStatecraftAddon addon);             // registro explícito, sem varredura por reflexão
}
public interface IStatecraftAddon {
    string Id { get; }                                 // "meumod"; vira prefixo de ids de ações, métodos e eventos
    string DisplayName { get; }
    void OnRegister(IAddonRegistrar r);                // ações, provedores, páginas, prompts, assinaturas
    void OnCampaignReady() { }  void OnCampaignEnd() { }   // via AddonBase
}
```
O `IAddonRegistrar` aplica o prefixo do addon a tudo o que ele registra (`meumod.*`). Assim não há colisão
de ids, e o log e o painel mostram de quem é cada coisa.

### 4.2 Eventos (barramento tipado)
```csharp
public interface IEventBus {
    IDisposable Subscribe<T>(Action<T> handler, int priority = 0) where T : IStatecraftEvent;
    void Publish<T>(T ev) where T : IStatecraftEvent;  // addons podem publicar os seus próprios eventos
}
public abstract class CancelableEvent : IStatecraftEvent { bool IsCancelled; string CancelReason; void Cancel(string reason); }
```
- **Eventos "antes"** podem ser cancelados ou alterados: `ProjectStarting`, `ChatMessageSending` (editar o prompt),
  `ChatActionProposed` (vetar ou ajustar argumentos), `CourtCaseOpening`, `PauseRequested`...
- **Eventos "depois"** só informam: `ProjectStarted/Completed`, `VillageEventFired`, `GamePaused/Resumed`,
  `UiOpened/Closed`, `ChatReplyReceived`, `ChatActionExecuted`, `CourtCaseDecided`, `PetitionGranted`...
- Todos são publicados na **thread principal**.
- O `StatecraftEvents` atual continua como fachada fina sobre o barramento (compatibilidade com o `ExampleAddon`).
- Os eventos também chegam às páginas HTML que os assinarem (`sc.on("statecraft.chat.reply")`), com
  serialização opcional (`IWebSerializable`).

### 4.3 Pausa
```csharp
public interface IGamePause {
    IDisposable Acquire(string ownerId);   // contador por dono; o 1º pausa, o último restaura modo e lock originais
    bool IsHeld { get; }  IReadOnlyList<string> Owners { get; }
}
```
Regras verificadas no jogo (v1.5.7):
- **Mapa:** `Campaign.TimeControlMode = Stop` + `SetTimeControlModeLock(true)`. Guarda e restaura o modo **e** o lock
  anteriores (padrão do `GauntletMapIncidentView`). O lock não é salvo no save.
- **Missão:** `MBCommon.PauseGameEngine()` (`TaleWorlds.MountAndBlade.dll`, chama o nativo `IMBWorld.PauseGame`), só se
  `!MBCommon.IsPaused`; despausa só se fomos nós que pausamos.
- **Reafirmação a cada tick:** o `IsPaused` é um bool global, e `GauntletQueryManager.CloseQuery` (popups do
  `InformationManager`) chama `UnPauseGameEngine`. Enquanto houver dono, o serviço pausa de novo se alguém soltar.
- `ReleaseAll` no fim da campanha e quando uma janela fecha de forma inesperada.

### 4.4 WebUi (telas HTML ⇄ thread principal)
```csharp
public interface IWebUi {
    bool IsAvailable { get; }                                  // WebView2 Runtime presente e iniciado
    void MapFolder(string hostId, string folder);              // https://<hostId>.statecraft/...
    void Register(string method, UiThread thread, Func<IUiCall, object> handler);  // método RPC
    void RegisterAsync(string method, Func<IUiCall, Task<object>> handler);        // worker (ex.: IA)
    void Emit(string eventName, object payload, string windowId = null);
    IWebUiWindow Open(WebUiPage page);                          // Layout: Modal | Side | Floating; PauseGame; Size
}
public enum UiThread { Main, Window }
public interface IUiCall { string Method; IWebUiWindow Window; T Arg<T>(string name); T Args<T>(); }
```
- **Protocolo:** chamada `{id, type:"call", method, args}` → `{id, type:"result", ok, data|error}`; evento
  `{type:"event", name, data}`.
- **`sc.js`:** `sc.call(method, args) → Promise`, `sc.on(evento, fn)`, `sc.close()`, `sc.window` (id, layout).
- **Uma thread STA e um `CoreWebView2Environment`** compartilhados por todas as janelas, pré-aquecidos ao carregar a campanha.
- **Segurança:** só hosts mapeados, navegação externa bloqueada, só métodos registrados e argumentos validados.
  A página não executa C# arbitrário.
- **Fallback:** sem WebView2 ou em tela cheia exclusiva, `IsAvailable = false`, com aviso ao jogador. Telas Gauntlet
  (corte) continuam funcionando.

### 4.5 IA e prompts
```csharp
public interface IAiService {
    bool IsConfigured { get; }
    Task<AiResult> CompleteAsync(AiRequest req);   // req.Task (escolhe o modelo e o limite por tarefa), mensagens, JSON esperado
}
public interface IPromptLibrary {
    void RegisterFolder(string addonId, string folder);       // prompts do addon, com override do usuário em Configs/Statecraft/prompts/<addon>/
    string Render(string promptId, IDictionary<string,string> vars);
}
```
Os addons usam a **chave e os limites do usuário** (MCM global) sem nunca ver a chave. As chamadas de addons
contam no limite diário, com tag do addon no `ai_traffic.log`.

### 4.6 Chat
```csharp
public interface IChatAction {                       // base: ChatActionBase
    string Id { get; }                               // "statecraft.give_gold", "meumod.ensinar_receita"
    ActionRisk Risk { get; }                         // Low | Confirm | Forbidden(por config)
    ActionSpec Describe(ChatContext ctx);            // descrição + schema dos args, para o prompt; null = indisponível agora
    ActionCheck Validate(ActionCall call, ChatContext ctx);   // ok | clamp(args ajustados) | reject(motivo)
    ActionResult Execute(ActionCall call, ChatContext ctx);   // thread principal
}
public interface IChatContextProvider {             // contribui com seções na ficha do NPC
    string Id { get; }  int Priority { get; }
    void Contribute(ChatContext ctx, IPromptSections sections);   // sections.Add(titulo, texto, peso) — o núcleo corta pelo orçamento de tokens
}
public interface IChatGate { GateResult CanTalk(Hero npc, ChatContext ctx); }   // ex.: prisioneiro, inimigo, mudo
public interface IChatService {
    void Open(Hero npc, ChatOpenOptions opt = null);   // abre a tela (pausa)
    IReadOnlyList<ChatTurn> History(Hero npc, int max);
}
```
**Pipeline de uma mensagem:**
1. `ChatMessageSending` (cancelável/editável).
2. Gates.
3. Provedores de contexto: ficha, memória, fatos, Statecraft.
4. Ações disponíveis (`Describe`).
5. Prompt e chamada assíncrona.
6. Resposta JSON `{reply, actions[]}` com parse tolerante; se falhar, só o texto.
7. Para cada ação: `ChatActionProposed` (os addons podem vetar), `Validate` + limites da config e, se a ação exigir, confirmação no HTML.
8. `Execute` na thread principal.
9. `ChatActionExecuted` + registro na memória.

### 4.7 Mundo e memória
```csharp
public interface IWorldFacts {                       // generaliza o Court/CourtFacts atual
    void Record(WorldFact fact);                     // tipo, atores, local, data, peso, visibilidade (quem sabe)
    IEnumerable<WorldFact> About(Hero hero, int max); IEnumerable<WorldFact> KnownBy(Hero hero, int max);
    void RegisterKind(FactKind kind);                // addons criam tipos de fato (com texto para o prompt e uso na corte)
}
```
Assim um mod de romance registra "affair" como fato e ele aparece no chat e nos motivos da corte, sem integração
específica no núcleo.

### 4.8 Vilas (migração da `Api` atual)
`IVillageProject`, `IVillageEvent`, `VillageProjectBase`, `EffectKind`, `AiRule`, os registros... vão para
`Statecraft.Framework.Villages`. Tipos de estado hoje expostos (`ProjectInstance`) viram visões somente leitura
(`IProjectInstanceView`), para o contrato não depender do formato interno do save.

### 4.9 Corte (depois do chat)
Pontos de extensão previstos: `ICourtMotiveSource` (motivos de acusação), `ICourtPenalty` (penas novas),
eventos de caso. Ficam fora deste plano até o chat estar pronto.

## 5. Modelo de threads

| Quem | Thread | Pode tocar a campanha? |
|---|---|---|
| Handlers de eventos, `Execute` das ações, `Contribute`, `Validate`, `UiThread.Main` | principal (drenada no `OnApplicationTick` via `MainThread`) | sim |
| `UiThread.Window` | thread STA do WebView2 | **não** |
| `RegisterAsync`, `IAiService.CompleteAsync` | worker (Task) | **não**; voltar com `StatecraftFramework.RunOnMain(...)` |

O `MainThread` atual vira o `RunOnMain` público. A regra é documentada em cada membro do contrato.

## 6. Configurações novas (`statecraft_settings.xml` + MCM)

Grupo **8. Chat e telas** (nomes provisórios):
- `WebUi.Enabled`, `WebUi.Prewarm`, `WebUi.ModalWidthPercent`, `WebUi.ModalHeightPercent`
- `Chat.Enabled`, `Chat.Hotkey`, `Chat.MaxTurnsInPrompt`, `Chat.SummaryEveryTurns`, `Chat.MaxSummaryChars`
- `Chat.ContextTokenBudget`, `Chat.ActionsEnabled`, `Chat.ConfirmRisky` (só pode ser endurecida)
- Limites por ação: `ChatAction.<id>.Enabled`, `ChatAction.give_gold.MaxPercentOfGold`, `...MaxRelationPerDay`
  (com `TimeScale`). Os addons declaram os seus parâmetros como os projetos já fazem (`ProjectParameter`), e eles aparecem no MCM.
- `Chat.MemoryDays` (fatos e memória expiram; `TimeScale.Days`)

## 7. Etapas

Cada etapa termina com: build, **testes no jogo**, lista de **APIs incertas**, docs regeneradas e a sua
confirmação antes da próxima. Faço backup em `VillageInvest_backups/` antes de F0 e F1.

### F0: esqueleto do Framework (fundação)
- Projeto `Statecraft.Framework` na `.sln`, deploy junto da `Statecraft.dll`.
- `StatecraftFramework`, `IStatecraftAddon`/`AddonBase`, `IAddonRegistrar`, `IEventBus` + implementação, `RunOnMain`.
- Migrar `Api/` → `Framework/Villages`, com o `StatecraftEvents` como fachada.
- `ExampleAddon` passa a referenciar só o Framework e a usar `AddAddon`.
- `docs/API.md` reestruturada (en + pt-BR) por namespace.
- **Risco a verificar primeiro:** o addon de outro módulo resolve `Statecraft.Framework.dll` já carregada pela
  pasta do Statecraft (contexto `LoadFrom`). Hoje funciona com a `Statecraft.dll`; o mesmo teste vale para a nova DLL.

### F1: pausa + WebUi (a antiga W1)
- `IGamePause` (mapa + missão + reafirmação + `ReleaseAll`); a corte passa a usá-lo (corrige a velocidade perdida).
- `WebUiHost` genérico (layouts Modal/Side, várias janelas, um ambiente), roteador RPC, eventos, `sc.js`/`sc.css`.
- DevPanel migrado para a WebUi (é o teste de regressão).
- Página de teste `statecraft.diag`: ping, ida e volta à thread principal, pausa.

### F2: chat MVP
- Opção "Conversar" no diálogo do lorde (`AddPlayerLine`) e atalho; abre o modal HTML e pausa.
- `IAiService`/`IPromptLibrary` públicos sobre o `AiClient`/`PromptLibrary`.
- Provedores de contexto do núcleo: identidade e traços, clã e reino, relação com o jogador, guerras, feudos e
  registros Statecraft da região.
- Histórico só da sessão. Ainda sem ações.

### F3: ações
- Pipeline completo (seção 4.6), confirmação no HTML, limites por config.
- Ações iniciais do núcleo:
  - dar ou pedir ouro;
  - mudar a relação (com teto);
  - entrar no grupo como companheiro, se fizer sentido;
  - libertar prisioneiro;
  - investir numa vila;
  - firmar um acordo;
  - pedir petição na corte;
  - acusar na corte;
  - recusar ou encerrar a conversa.
- Substitui o papel do `ChatAiDeals`.

### F4: memória e fatos
- `IWorldFacts` (migra o `CourtFacts`), resumo por NPC a cada N turnos (feito pela IA, com fallback por regras).
- Visibilidade: quem sabe de quê (testemunha, parente, mesmo reino, rumor).
- Teto no save. Histórico bruto em `Configs/Statecraft/chat/<campanha>/`.

### F5: abertura para a comunidade
- `ExampleAddon` completo (ação + contexto + página + fato + evento).
- `API.md` final. `Framework.Version` 1.0.0 congelada.
- Decidir a remoção da ponte ChatAi.

### Depois (fora deste plano)
NPC que inicia conversa, conversa entre NPCs, mensagens à distância (cartas), extensão da corte (4.9).

## 8. Riscos

| Risco | Mitigação |
|---|---|
| Tela cheia exclusiva esconde a janela HTML | Detectar e avisar; recomendar janela sem borda |
| O teclado do jogo reage enquanto se digita no HTML | Pausa obrigatória; testar na F1 se o `Input` lê sem foco |
| Popups do jogo despausam o motor | Reafirmação a cada tick (4.3) |
| Modelos pequenos erram o JSON | Parse tolerante, uma nova tentativa, só texto como último recurso |
| Addon mal escrito quebra o chat | Isolamento de falhas por handler; `Validate` sempre antes de `Execute` |
| Mudança de contrato quebra addons | SemVer + classes base com padrão + período de depreciação |
| Save inchado | Só resumos com teto no save; brutos fora dele |

## 9. Decisões em aberto (suas)

1. **Nome do contrato:** recomendo `Statecraft.Framework.dll` (pasta `src/Statecraft.Framework/`) a uma pasta dentro da `Statecraft.dll`. Só uma DLL separada protege os modders das mudanças internas.
2. **Migrar a `Api` atual já na F0** (recomendado: o mod ainda não foi publicado, então quebrar agora é barato) ou manter as duas por um tempo.
3. **Idioma dos contratos e da doc para modders:** recomendo código e XML-doc em inglês, com doc em en + pt-BR.
4. **Ponte ChatAi:** remover na F5 (recomendado) ou manter como integração opcional.
