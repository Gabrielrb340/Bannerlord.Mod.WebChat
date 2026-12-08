# Statecraft — API para modders

Há duas formas de estender o Statecraft:

| Forma | Precisa de C#? | Lógica própria? | Aparece no MCM? |
|---|---|---|---|
| **`ModuleData/village_projects.xml`** no seu módulo | Não | Não (só efeitos padrão) | Sim |
| **`IVillageProject` / `IVillageEvent`** registrados em C# | Sim | Sim (ganchos `On*`) | Sim |

Os dois caminhos geram automaticamente, na tela **"Statecraft – Projetos e eventos"** do MCM:
- para cada projeto: *Ativado*, *Multiplicador de custo*, *Multiplicador de ganho* e cada `Parameter` declarado;
- para cada evento: *Ativado*, *Multiplicador de chance* e cada `Parameter`.

Um exemplo completo e compilável está em [`examples/Statecraft.ExampleAddon`](../examples/Statecraft.ExampleAddon).

---

## 1. Projeto só com dados (sem C#)

Coloque `ModuleData/village_projects.xml` no **seu** módulo. O Statecraft lê esse arquivo de todos os módulos ativos sempre que uma campanha é carregada.

```xml
<VillageProjects>
  <Project id="meumod.colmeias" name="{=mm_bees}Colmeias" description="{=mm_bees_d}Mel e cera."
           repeatable="false" enabled="true">
    <Cost gold="3000" influence="0" buildDays="10" />
    <Gain kind="GoldPerWeek" amount="110" delayDays="7" durationDays="0" />
    <Positive kind="FoodPerWeek" amount="1" text="{=mm_bees_pos}Mel" />
    <Negative kind="DisasterRisk" amount="0.0003" tag="disease" text="{=mm_bees_neg}Doença" />
    <Ai weight="0.9" tags="income,food" condition="season == spring or season == summer"
        hint="Beehives: cheap small income." />
    <Parameter id="honey_price" type="float" default="1" min="0.5" max="3" name="{=mm_p}Preço do mel" />
  </Project>
</VillageProjects>
```

- Números usam **ponto** como separador decimal.
- Em XML, `<` precisa ser escrito como `&lt;`.
- Os 20 projetos padrão em `Modules/Statecraft/ModuleData/village_projects.xml` servem de referência de balanceamento.

## 2. Projeto em C#

```csharp
internal sealed class LibraryProject : VillageProjectBase
{
    public LibraryProject() : base(
        id: "meumod.biblioteca",
        name: new TextObject("{=mm_lib}Biblioteca"),
        description: new TextObject("{=mm_lib_d}Livros e um escriba."),
        cost: new ProjectCost(gold: 7000, influence: 0, buildDays: 20),
        gain: new ProjectGain(EffectKind.LoyaltyPerWeek, amount: 0.4f),
        positive: new[] { new ProjectModifier(EffectKind.HearthPerWeek, 0.5f, new TextObject("{=mm_lib_pos}Escola")) },
        negative: new[] { new ProjectModifier(EffectKind.GoldPerWeek, -25f, new TextObject("{=mm_lib_neg}Salário")) },
        ai: new AiRule(new[] { "loyalty" }, baseWeight: 0.8f, condition: "loyalty < 50", promptHint: "Library: slow loyalty."),
        parameters: new[] { new ProjectParameter("bonus", new TextObject("Bônus"), ParameterType.Float, 0.2f, 0f, 2f) })
    { }

    public override bool IsAvailable(Village village, Clan clan) => village.Bound?.IsTown == true;

    public override void OnDailyTick(Village village)
    {
        var bonus = VillageProjectRegistry.GetParameter(Id, "bonus"); // valor atual do MCM/arquivo/padrão
        // ...
    }
}
```

`VillageProjectBase` é opcional: qualquer classe que implemente `IVillageProject` serve. Para ter as opções extras `Repeatable` e `EnabledByDefault`, implemente também `IVillageProjectOptions`.

### Registro com dependência opcional (recomendado)

Assim o seu mod funciona **com ou sem** o Statecraft:

```csharp
protected override void OnGameStart(Game game, IGameStarter starter)
{
    if (game.GameType is Campaign && ModuleHelper.IsModuleActive("Statecraft"))
        Register();
}

[MethodImpl(MethodImplOptions.NoInlining)] // o JIT só toca em Statecraft.dll se este método rodar
private static void Register() => Statecraft.Api.VillageProjectRegistry.Register(new LibraryProject());
```

Configure o projeto e o SubModule.xml assim:
- **.csproj:** referencie `Modules/Statecraft/bin/Win64_Shipping_Client/Statecraft.dll` com `<Private>false</Private>`, para não copiar o DLL.
- **SubModule.xml:** declare `<DependedModule Id="Statecraft" Optional="true" />`, para o seu módulo carregar **depois** do Statecraft.
- **Tipos do Statecraft:** fora do método `Register` (e das classes que só ele instancia), nenhum código seu pode mencionar tipos do Statecraft.

### Quando registrar

- **Em `OnGameStart`.** O Statecraft congela e valida os registros em `OnSessionLaunched`, depois que todos os mods rodaram `OnGameStart`.
- **Mais tarde também funciona.** O registro é aceito com um aviso no log, e as entradas do MCM são regeneradas.
- **Repetir o registro a cada campanha é seguro.** Mesmo Id com o mesmo tipo e a mesma origem substitui o registro anterior. Se o Id já for de **outro** mod, o seu é rejeitado.

---

## 3. Referência

### `IVillageProject`

| Membro | Descrição |
|---|---|
| `Id` | Único e estável, porque vai para o save. Use 3 a 64 caracteres `a-z 0-9 . _ -`, com o prefixo do seu mod. |
| `Name`, `Description` | `TextObject`, com chave `{=id}` para tradução. |
| `Cost` | `Gold`, `Influence` (próprio, opcional), `BuildDays`. São valores **base**. |
| `Gain` | `Kind`, `Amount`, `DelayDays`, `DurationDays` (0 = permanente), `Tag`. |
| `PositiveBonuses` / `NegativeBonuses` | Lista de `ProjectModifier(Kind, Amount, Description, Tag, DurationDays)`. |
| `Ai` | `AiRule(Tags, BaseWeight, Condition, PromptHint)`. |
| `Parameters` | Lista de `ProjectParameter(Id, Name, Type, Default, Min, Max)`. Cada um vira uma entrada no MCM. |
| `IsAvailable(village, clan)` | Regra extra de disponibilidade. O mod já verifica o limite de projetos ativos, as duplicatas e o custo. |
| `OnStart` / `OnDailyTick` / `OnComplete` | Lógica própria. Se um desses ganchos lançar exceção, ela é capturada e o projeto é desativado até o fim da sessão. |

### Valores efetivos

O que o jogador vê é exatamente o que é aplicado. Os valores efetivos são calculados assim:

- **Custo** = base × `General.CostMultiplier` × `Project.{id}.CostMultiplier`, depois da regra de moeda (`General.CostCurrency`).
- **Ganho** = base × `General.GainMultiplier` × `Project.{id}.GainMultiplier`.
  - Vale só para efeitos **benéficos**: manutenção e riscos não são multiplicados.
  - Mitigações ficam limitadas a 1.
- **Atrasos e construção** × `General.DelayMultiplier`.
  - O retorno em ouro ainda soma `Return.DelayDays`.

`ProjectEconomics` expõe esses cálculos.

### `EffectKind`

| Kind | Unidade | Alvo |
|---|---|---|
| `Note` | apenas descritivo | — |
| `GoldPerWeek` | ouro/semana (negativo = manutenção) | quem recebe o retorno / investidor |
| `InfluencePerWeek` | influência/semana | clã |
| `HearthPerWeek` | Hearth/semana, respeitando os limites de Hearth | vila |
| `ProsperityPerWeek`, `LoyaltyPerWeek`, `FoodPerWeek`, `MilitiaPerWeek` | por semana | cidade/castelo ligado (`Village.Bound`) |
| `SecurityFlat` | pontos de segurança efetiva (0–100) | vila |
| `ColdMitigation`, `BanditMitigation` | fração 0–1 do dano evitado | vila |
| `DisasterMitigation` | fração 0–1, **requer `Tag`** | vila |
| `BanditAttraction` | + chance diária de bandidos | vila |
| `DisasterRisk` | + chance diária, **requer `Tag`** | vila |
| `RenownOnComplete` | renome único ao concluir | clã investidor |

Tags dos eventos padrão: `cold`, `bandits`, `flood`, `drought`, `fire`, `disease`, `storm`, `accident`.

### `AiRule.Condition`

A condição indica quando o projeto fica **atraente** para a IA. Não é um requisito: um projeto que não satisfaz a condição continua disponível.

A gramática é `comparação (and comparação)* (or …)*`, sem parênteses. O `and` tem precedência sobre o `or`.

- **Métricas:** `hearth`, `security`, `loyalty`, `prosperity`, `food`, `health`, `bandits_nearby`, `clan_gold`, `clan_influence`, `active_projects`, `season`.
- **Operadores:** `<`, `<=`, `>`, `>=`, `==`, `!=`.
- **`season`** aceita só `==` e `!=`, com `spring`, `summer`, `autumn` ou `winter`.

Exemplo: `security < 30 or season == winter and food < 20`.

### `IVillageEvent`

| Membro | Descrição |
|---|---|
| `Id`, `Name`, `Kind` (`Risk`/`Opportunity`) | Identificação. |
| `Tags` | Tags casadas com `DisasterMitigation` / `DisasterRisk` dos projetos. |
| `Parameters` | Entram no MCM, como nos projetos. |
| `GetDailyChance(ctx)` | Chance de 0 a 1, **sem** a mitigação dos projetos. O mod multiplica o resultado por `Event.{id}.ChanceMultiplier`. |
| `Apply(ctx)` | Aplica os efeitos e retorna o texto da notificação (`null` = silencioso). |

Altere a vila **pelo contexto** (`ctx.ChangeHearth`, `ctx.ChangeHealth`). Assim os limites de Hearth, a mitigação e o bônus na cidade são respeitados. A implementação do contexto entra na Etapa 3.

### Validação

O Statecraft rejeita o item e registra o motivo no log se encontrar:
- Id ausente, mal formado ou duplicado;
- campo obrigatório ausente;
- valor fora da faixa de sanidade (custo, dias, frações de 0 a 1);
- `Tag` ausente em mitigação ou risco de catástrofe;
- condição de IA inválida;
- `Parameter` com `min > default` ou `default > max`.

Avisos (projeto sem custo, bônus na lista errada) só rejeitam com **Validação estrita** ligada no MCM.

O log fica em `Documents\Mount and Blade II Bannerlord\Configs\Statecraft\Statecraft.log`. Um item inválido **nunca** derruba o jogo.

### Saves

O estado é salvo como **uma única string JSON**, sem tipos customizados no save. Com isso:
- **Remover o Statecraft** de uma campanha não corrompe o save.
- **Remover o seu addon** congela os projetos dele no save (status `Orphaned`). Eles voltam a funcionar se o addon for reinstalado.
