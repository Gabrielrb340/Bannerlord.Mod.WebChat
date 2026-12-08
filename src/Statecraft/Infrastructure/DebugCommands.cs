using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Library;
using Statecraft.Api;
using Statecraft.Config;
using Statecraft.Engine;
using Statecraft.LordAi;
using Statecraft.Projects;
using Statecraft.State;

namespace Statecraft.Infrastructure
{
    /// <summary>
    /// Diagnostic commands for the game console (Alt + ~ on the campaign map). config/projects/state/village are read-only;
    /// invest and event CHANGE the campaign (testing aids).
    /// The game finds them by reflection through the attribute (any loaded assembly that references TaleWorlds.Library).
    /// </summary>
    public static class DebugCommands
    {
        /// <summary>statecraft.config [prefix] → current value and source layer of each setting (secrets masked).</summary>
        [CommandLineFunctionality.CommandLineArgumentFunction("config", "statecraft")]
        public static string Config(List<string> args)
        {
            return Safe(() =>
            {
                var prefix = args != null && args.Count > 0 ? args[0] : string.Empty;
                var ids = StatecraftConfig.Schema.All.Select(d => d.Id)
                    .Where(id => id.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).ToList();
                if (ids.Count == 0) return $"No setting starts with '{prefix}'. E.g.: statecraft.config General";
                var sb = new StringBuilder();
                foreach (var id in ids) sb.AppendLine(StatecraftConfig.Describe(id));
                sb.Append($"({ids.Count} setting(s); MCM {(Integration.OptionalIntegrations.IsMcmActive ? "active" : "missing")})");
                return sb.ToString();
            });
        }

        /// <summary>statecraft.projects → registered projects, source, state and EFFECTIVE price.</summary>
        [CommandLineFunctionality.CommandLineArgumentFunction("projects", "statecraft")]
        public static string Projects(List<string> args)
        {
            return Safe(() =>
            {
                var sb = new StringBuilder();
                foreach (var p in VillageProjectRegistry.All)
                {
                    var price = ProjectEconomics.GetPrice(p);
                    sb.AppendLine($"{p.Id,-34} {(VillageProjectRegistry.IsAvailable(p.Id) ? "ON " : "OFF")} " +
                                  $"src={VillageProjectRegistry.GetSource(p.Id)} cost={price.Gold}g/{price.Influence}inf " +
                                  $"build={ProjectEconomics.GetBuildDays(p)}d gain={p.Gain.Kind}:{ProjectEconomics.GetGainAmount(p):0.##} " +
                                  $"delay={ProjectEconomics.GetGainDelayDays(p)}d");
                    var pb = ProjectEconomics.EstimatePayback(p);
                    if (pb.GeneratesGold)
                        sb.AppendLine($"      payback={(pb.PaybackYears.HasValue ? $"{pb.PaybackYears:0.00}y ({pb.PaybackDays:0}d)" : "never")} " +
                                      $"lifetime={pb.LifetimeRatio:0.00}x upkeep/yr={pb.UpkeepPerYear:0}");
                    else if (pb.UpkeepPerYear > 0)
                        sb.AppendLine($"      no gold income; upkeep/yr={pb.UpkeepPerYear:0}");
                }
                sb.Append($"{VillageProjectRegistry.Available.Count}/{VillageProjectRegistry.All.Count} available; " +
                          $"{VillageEventRegistry.All.Count} event(s) registered.");
                return sb.ToString();
            });
        }

        /// <summary>statecraft.state → summary of the persisted state of the current campaign.</summary>
        [CommandLineFunctionality.CommandLineArgumentFunction("state", "statecraft")]
        public static string StateSummary(List<string> args)
        {
            return Safe(() =>
            {
                var state = StatecraftStateBehavior.Current;
                if (state == null) return "No campaign loaded.";
                var active = state.Villages.Values.Sum(v => v.Active.Count);
                var done = state.Villages.Values.Sum(v => v.Completed.Count);
                var json = StateSerializer.Serialize(state);
                return $"Schema v{state.SchemaVersion}; {state.Villages.Count} village(s) with data; {active} active project(s); " +
                       $"{done} in history; next id {state.NextInstanceId}; JSON {json.Length} bytes.";
            });
        }

        /// <summary>statecraft.village [name] → village record (health, Hearth delta, projects). No name = current settlement.</summary>
        [CommandLineFunctionality.CommandLineArgumentFunction("village", "statecraft")]
        public static string VillageInfo(List<string> args)
        {
            return Safe(() =>
            {
                var state = StatecraftStateBehavior.Current;
                if (state == null) return "No campaign loaded.";
                var village = ResolveVillage(args, 0, out var error);
                if (village == null) return error;
                var record = state.Find(village.Settlement.StringId);
                var today = GameAccess.Today;
                var sb = new StringBuilder();
                sb.AppendLine($"{village.Name} ({village.Settlement.StringId}) - dia de hoje {today:0.#}");
                sb.AppendLine($"  dono: {village.Settlement.OwnerClan?.Name}  Hearth: {village.Hearth:0.#}  estado: {village.VillageState}");
                var w = Welfare.Get(village);
                sb.AppendLine($"  bem-estar: {w.Index:0}/100 (saude {w.Health:0}, seguranca {w.Security:0}, comida {w.Food:0}, infra {w.Infrastructure:0}, traumas {w.Trauma:0})");
                sb.AppendLine($"     producao {Welfare.ProductionFactor(village):+0%;-0%;0%}{(Integration.WelfarePatchLoader.ProductionActive ? "" : " (inativa: sem Harmony)")}, crescimento {Welfare.HearthFactor(w):+0%;-0%;0%} sobre o natural");
                if (record == null) return sb.Append("  Sem dados do Statecraft nesta vila (nenhum projeto ainda).").ToString();
                sb.AppendLine($"  saude: {record.Health:0.#}/100  Hearth mudada pelo mod: {record.TotalHearthDelta:+0.##;-0.##;0}");

                foreach (var i in record.Active)
                {
                    var project = VillageProjectRegistry.Get(i.ProjectId);
                    var investor = GameAccess.FindClan(i.InvestorClanId)?.Name?.ToString() ?? i.InvestorClanId;
                    sb.AppendLine($"  #{i.InstanceId} {ShortId(i.ProjectId)} - {StatusPt(i.Status)} (investidor {investor})");
                    sb.AppendLine($"     custou {i.PaidGold}g / {i.PaidInfluence:0.#} influencia");
                    switch (i.Status)
                    {
                        case ProjectStatus.Building:
                            sb.AppendLine($"     obra: faltam {Math.Max(0, i.CompleteDay - today):0.#} dias (pronta no dia {i.CompleteDay:0.#})");
                            break;
                        case ProjectStatus.Operating:
                            if (project?.Gain.Kind == EffectKind.GoldPerWeek)
                            {
                                if (today < i.GainStartDay)
                                    sb.AppendLine($"     renda: comeca em {i.GainStartDay - today:0.#} dias (dia {i.GainStartDay:0.#}), {i.GainAmountAtStart:0}g/semana");
                                else
                                    sb.AppendLine($"     renda: {i.PayoutsMade} pagamento(s), {i.TotalReturnedGold}g no total; proximo ~dia {Math.Max(i.LastPayoutDay, i.CompleteDay) + (StatecraftConfig.Returns.Frequency == ReturnFrequency.Daily ? 1 : 7):0.#}");
                            }
                            else
                            {
                                sb.AppendLine($"     efeito: {project?.Gain.Kind} {i.GainAmountAtStart:0.##}" +
                                              (today < i.GainStartDay ? $" a partir do dia {i.GainStartDay:0.#}" : " ativo") +
                                              (i.GainEndDay > 0 ? $", termina no dia {i.GainEndDay:0.#}" : ""));
                            }
                            if (ActiveEffects.IsSuspended(i)) sb.AppendLine("     SUSPENSO: manutencao nao paga");
                            break;
                        case ProjectStatus.Orphaned:
                            sb.AppendLine("     orfao: o mod que definia este projeto nao esta ativo");
                            break;
                    }
                }
                foreach (var kv in record.LastEventDay) sb.AppendLine($"  ultimo evento {ShortId(kv.Key)}: dia {kv.Value:0.#} (ha {today - kv.Value:0} dias)");
                sb.Append($"  {record.Active.Count} ativo(s), {record.Completed.Count} no historico.");
                return sb.ToString();
            });
        }

        /// <summary>statecraft.invest &lt;projectId&gt; [village name] → invests as the PLAYER's clan, with all the normal checks and costs.</summary>
        [CommandLineFunctionality.CommandLineArgumentFunction("invest", "statecraft")]
        public static string Invest(List<string> args)
        {
            return Safe(() =>
            {
                if (StatecraftStateBehavior.Current == null) return "No campaign loaded.";
                if (args == null || args.Count == 0) return "Usage: statecraft.invest <projectId> [village name]. See statecraft.projects.";
                var project = VillageProjectRegistry.Get(args[0]);
                if (project == null) return $"Unknown project '{args[0]}'.";
                var village = ResolveVillage(args, 1, out var error);
                if (village == null) return error;
                var instance = InvestmentService.TryInvest(village, Clan.PlayerClan, project, out var check);
                return instance == null
                    ? $"Refused: {check.Reason} - {InvestmentService.Describe(check.Reason, project)}"
                    : $"OK: #{instance.InstanceId} {project.Id} in {village.Name}, paid {instance.PaidGold}g/{instance.PaidInfluence:0.#}inf, ready on day {instance.CompleteDay:0.#}.";
            });
        }

        /// <summary>
        /// statecraft.terrain [village name] → terrain types around the village (player's current/nearest village).
        /// statecraft.terrain &lt;projectId&gt; all → how many villages qualify for that project's requiresTerrain, with examples.
        /// </summary>
        [CommandLineFunctionality.CommandLineArgumentFunction("terrain", "statecraft")]
        public static string Terrain(List<string> args)
        {
            return Safe(() =>
            {
                if (StatecraftStateBehavior.Current == null) return "No campaign loaded.";
                if (args != null && args.Count >= 2 && args[1] == "all")
                {
                    var project = VillageProjectRegistry.Get(args[0]) as IVillageProjectTerrainOptions;
                    if (project == null) return $"Unknown project '{args[0]}' (or it is not data-driven).";
                    if (project.RequiredTerrain.Count == 0) return $"{args[0]} has no requiresTerrain: allowed everywhere.";
                    var ok = TaleWorlds.CampaignSystem.Settlements.Village.All.Where(v => VillageTerrain.HasAny(v, project.RequiredTerrain)).ToList();
                    return $"{ok.Count}/{TaleWorlds.CampaignSystem.Settlements.Village.All.Count} villages near {string.Join(",", project.RequiredTerrain)}:\n" +
                           string.Join(", ", ok.Take(40).Select(v => v.Name.ToString())) + (ok.Count > 40 ? " ..." : "");
                }
                var village = ResolveVillage(args, 0, out var error);
                if (village == null) return error;
                return $"{village.Name}: {string.Join(", ", VillageTerrain.Around(village))}";
            });
        }

        /// <summary>statecraft.event &lt;eventId&gt; [village name] → forces an event now (ignores chance and cooldown, applies mitigation).</summary>
        [CommandLineFunctionality.CommandLineArgumentFunction("event", "statecraft")]
        public static string ForceEvent(List<string> args)
        {
            return Safe(() =>
            {
                var state = StatecraftStateBehavior.Current;
                if (state == null) return "No campaign loaded.";
                if (args == null || args.Count == 0)
                    return "Usage: statecraft.event <eventId> [village name]. Events: " + string.Join(", ", VillageEventRegistry.All.Select(e => e.Id));
                var ev = VillageEventRegistry.Get(args[0]);
                if (ev == null) return $"Unknown event '{args[0]}'.";
                var village = ResolveVillage(args, 1, out var error);
                if (village == null) return error;
                var before = village.Hearth;
                var ctx = new VillageEventContext(village, state, GameAccess.Today);
                VillageRiskBehavior.Fire(ev, ctx, GameAccess.Today);
                return $"{ev.Id} in {village.Name}: Hearth {before:0.#} -> {village.Hearth:0.#}, health {ctx.Health:0.#}, mitigation {ev.Tags.Select(ctx.GetMitigation).DefaultIfEmpty(0f).Max():0%}.";
            });
        }

        /// <summary>
        /// statecraft.lordai &lt;clan name&gt; → preview: eligibility and the best options with score (does not invest).
        /// statecraft.lordai run &lt;clan name&gt; → runs one real decision now (ignores the interval slot; same limits).
        /// </summary>
        [CommandLineFunctionality.CommandLineArgumentFunction("lordai", "statecraft")]
        public static string LordAiCommand(List<string> args)
        {
            return Safe(() =>
            {
                if (StatecraftStateBehavior.Current == null) return "No campaign loaded.";
                if (args == null || args.Count == 0) return "Usage: statecraft.lordai [run] <clan name or StringId>";
                var run = string.Equals(args[0], "run", StringComparison.OrdinalIgnoreCase);
                var name = string.Join(" ", args.Skip(run ? 1 : 0));
                var clan = Clan.All.FirstOrDefault(c => string.Equals(c.Name.ToString(), name, StringComparison.OrdinalIgnoreCase)
                                                     || string.Equals(c.StringId, name, StringComparison.OrdinalIgnoreCase));
                if (clan == null) return $"No clan named '{name}'.";

                var sb = new StringBuilder();
                var eligible = LordAiBehavior.IsEligible(clan, out var why);
                sb.AppendLine($"{clan.Name} ({clan.StringId}): {(eligible ? "eligible" : "NOT eligible: " + why)}");
                foreach (var v in LordInvestmentPlanner.VillagesOf(clan)) sb.AppendLine($"  village: {v.Name}");
                if (run)
                {
                    if (!eligible) return sb.ToString().TrimEnd();
                    var n = LordAiBehavior.Decide(clan, sb);
                    return sb.Append($"{n} project(s) started.").ToString();
                }

                var ranked = LordInvestmentPlanner.Rank(clan, includeBlocked: true, randomize: false);
                sb.AppendLine($"Scores without randomness (min to invest {StatecraftConfig.LordAi.MinScore:0.00}):");
                foreach (var c in ranked.Take(15)) sb.AppendLine("  " + c);
                sb.Append($"{ranked.Count} option(s), {ranked.Count(c => c.Block == InvestBlockReason.None)} currently possible.");
                return sb.ToString();
            });
        }

        /// <summary>statecraft.panel → opens/closes the dev panel (WebView2), same as the hotkey.</summary>
        /// <summary>
        /// statecraft.chatai                 → bridge and dossier status
        /// statecraft.chatai dossier <hero>  → preview the dossier of a hero (StringId or name)
        /// statecraft.chatai refresh         → write/update the dossiers now
        /// statecraft.chatai clean           → remove the dossier from every ChatAi NPC (do this before removing the mod)
        /// statecraft.chatai deals           → read ChatAi's new thoughts now and process chat deals
        /// </summary>
        [CommandLineFunctionality.CommandLineArgumentFunction("chatai", "statecraft")]
        public static string ChatAiStatus(List<string> args)
        {
            return Safe(() =>
            {
                var sub = args != null && args.Count > 0 ? args[0].ToLowerInvariant() : "";
                switch (sub)
                {
                    case "clean":
                        var files = Integration.ChatAiDossier.Clean(out var mem);
                        return $"Dossier removed: {mem} NPC(s) in memory, {files} context.json file(s).";
                    case "deals":
                        return $"Deals found: {Integration.ChatAiDeals.Scan()}. " + Integration.ChatAiDeals.Status();
                    case "refresh":
                        return $"Dossier: {Integration.ChatAiDossier.Refresh()} NPC(s) updated.";
                    case "dossier":
                        var query = string.Join(" ", args.Skip(1));
                        var hero = Integration.ChatAiDossier.FindHero(query);
                        if (hero == null) return "Hero not found. Usage: statecraft.chatai dossier <StringId or name>";
                        var text = Integration.ChatAiDossier.Build(hero);
                        return $"{hero.Name} [{hero.StringId}]:\n" + (string.IsNullOrEmpty(text) ? "(nothing to say)" : text.Replace(" | ", "\n"));
                    default:
                        return Integration.ChatAiBridge.Status() + "\n" + Integration.ChatAiDossier.Status() + "\n" + Integration.ChatAiDeals.Status() +
                               "\nUsage: statecraft.chatai [dossier <hero> | refresh | deals | clean]";
                }
            });
        }

        /// <summary>
        /// statecraft.ai                          → connection, budget and clan profile status
        /// statecraft.ai profile <clan>           → a clan's profile
        /// statecraft.ai refresh <clan|all>       → discard profile(s) and regenerate now (AI batches respect the budgets)
        /// statecraft.ai preview profile <clan>   → write the rendered prompt to ai_preview.txt (nothing is sent)
        /// statecraft.ai prompts export [force]   → copy the default prompts to Configs/Statecraft/prompts
        /// statecraft.ai prompts reload           → re-read the prompt files
        /// statecraft.ai test                     → one tiny call to check key/URL/model (counts in the daily limit)
        /// </summary>
        [CommandLineFunctionality.CommandLineArgumentFunction("ai", "statecraft")]
        public static string Ai(List<string> args)
        {
            return Safe(() =>
            {
                var sub = args != null && args.Count > 0 ? args[0].ToLowerInvariant() : "";
                string Rest(int from) => string.Join(" ", args.Skip(from));
                switch (sub)
                {
                    case "profile":
                    {
                        var clan = FindClanByQuery(Rest(1));
                        return clan == null ? "Clan not found. Usage: statecraft.ai profile <StringId or name>" : Statecraft.Ai.ClanProfiles.Describe(clan);
                    }
                    case "refresh":
                    {
                        var all = Rest(1).Equals("all", StringComparison.OrdinalIgnoreCase);
                        var clan = all ? null : FindClanByQuery(Rest(1));
                        if (!all && clan == null) return "Usage: statecraft.ai refresh <clan|all>";
                        var n = Statecraft.Ai.ClanProfiles.Invalidate(clan);
                        Statecraft.Ai.ClanProfiles.Tick();
                        return $"{n} profile(s) discarded; regeneration started ({Statecraft.Ai.ClanProfiles.PendingCount} waiting for the AI). See the log.";
                    }
                    case "preview":
                    {
                        if (args.Count < 3 || !args[1].Equals("profile", StringComparison.OrdinalIgnoreCase)) return "Usage: statecraft.ai preview profile <clan>";
                        var clan = FindClanByQuery(Rest(2));
                        return clan == null ? "Clan not found." : Statecraft.Ai.ClanProfiles.Preview(clan);
                    }
                    case "prompts":
                    {
                        var what = args.Count > 1 ? args[1].ToLowerInvariant() : "";
                        if (what == "reload") { Statecraft.Ai.PromptLibrary.Reload(); return "Prompts reloaded."; }
                        if (what == "export")
                        {
                            var force = args.Count > 2 && args[2].Equals("force", StringComparison.OrdinalIgnoreCase);
                            var written = Statecraft.Ai.PromptLibrary.Export(force);
                            return $"{written.Count} file(s) copied to {Statecraft.Ai.PromptLibrary.UserDirectory}" +
                                   (written.Count == 0 ? " (they already exist; use 'force' to overwrite)." : ": " + string.Join(", ", written)) +
                                   (StatecraftConfig.ExternalAi.UseCustomPrompts ? "" : "\nNote: 'Use custom prompts' is off, so they are not used.");
                        }
                        return "Prompts: " + string.Join(", ", Statecraft.Ai.PromptLibrary.DefaultNames().Select(n => $"{n} ({Statecraft.Ai.PromptLibrary.SourceOf(n)})")) +
                               "\nUsage: statecraft.ai prompts [export [force] | reload]";
                    }
                    case "test":
                    {
                        var today = (int)Math.Floor(GameAccess.Today);
                        if (!Statecraft.Ai.AiClient.TryReserve(today, out var why)) return "Not sent: " + why;
                        var request = new Statecraft.Ai.AiRequest { Tag = "test", System = "Answer with one word.", User = "Say OK.", MaxTokens = 20, Temperature = 0 };
                        System.Threading.Tasks.Task.Run(async () =>
                        {
                            var r = await Statecraft.Ai.AiClient.SendAsync(request).ConfigureAwait(false);
                            MainThread.Post(() => TaleWorlds.Library.InformationManager.DisplayMessage(new TaleWorlds.Library.InformationMessage(
                                r.Ok ? $"Statecraft AI test: OK ({r.Milliseconds} ms): {r.Text.Trim()}" : $"Statecraft AI test FAILED: {r.Error}")));
                        });
                        return "Test sent; the answer appears on screen and in the log.";
                    }
                    default:
                    {
                        var state = State.StatecraftStateBehavior.Current;
                        var profiles = state?.ClanProfiles.Values.ToList() ?? new List<State.ClanProfile>();
                        return $"External AI: {(Statecraft.Ai.AiClient.IsConnected ? "connected" : "off (Ai.Enabled / key / URL)")}, " +
                               $"model '{StatecraftConfig.ExternalAi.Model}', calls today {Statecraft.Ai.AiClient.CallsToday}/{(StatecraftConfig.ExternalAi.MaxCallsPerDay > 0 ? StatecraftConfig.ExternalAi.MaxCallsPerDay.ToString() : "unlimited")}, in flight {Statecraft.Ai.AiClient.InFlight}." +
                               (Statecraft.Ai.AiClient.LastError != null ? $"\nLast error: {Statecraft.Ai.AiClient.LastError}" : "") +
                               $"\nClan profiles: {profiles.Count} stored ({profiles.Count(p => p.Source == "ai")} by AI, {profiles.Count(p => p.Source == "rules")} by rules), {Statecraft.Ai.ClanProfiles.PendingCount} waiting, " +
                               $"{Statecraft.Ai.ClanProfiles.EligibleClans().Count()} eligible clans." +
                               "\nUsage: statecraft.ai [profile <clan> | refresh <clan|all> | preview profile <clan> | prompts [export [force] | reload] | test]";
                    }
                }
            });
        }

        private static TaleWorlds.CampaignSystem.Clan FindClanByQuery(string query)
        {
            query = (query ?? "").Trim();
            if (query.Length == 0) return null;
            return TaleWorlds.CampaignSystem.Clan.All.FirstOrDefault(c => c.StringId.Equals(query, StringComparison.OrdinalIgnoreCase))
                ?? TaleWorlds.CampaignSystem.Clan.All.FirstOrDefault(c => string.Equals(c.Name?.ToString(), query, StringComparison.OrdinalIgnoreCase))
                ?? TaleWorlds.CampaignSystem.Clan.All.FirstOrDefault(c => c.Name?.ToString().IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0);
        }

        /// <summary>
        /// statecraft.court                                   → status and the last cases
        /// statecraft.court start <accuser> <defendant> [charge...]  → open a trial (needs the external AI; the AI writes the charge if omitted)
        /// statecraft.court preview <accuser> <defendant> [charge...] → write the prompt to ai_preview.txt (nothing sent or charged)
        /// statecraft.court show <id|last>                    → full transcript
        /// statecraft.court fine <clan> <amount>              → simulate who would pay a fine (no gold moves)
        /// statecraft.court petition <hero> <village> <amount> [project|-] [text] → open a petition
        /// statecraft.court petitions [kingdom]               → the next AI petition and the grants being accounted for
        /// statecraft.court menu                              → the court menu (same as the kingdom screen button)
        /// Heroes: StringId, a name without spaces, or "me".
        /// </summary>
        [CommandLineFunctionality.CommandLineArgumentFunction("court", "statecraft")]
        public static string Court(List<string> args)
        {
            return Safe(() =>
            {
                var state = State.StatecraftStateBehavior.Current;
                if (state == null) return "No campaign loaded.";
                var sub = args != null && args.Count > 0 ? args[0].ToLowerInvariant() : "";
                TaleWorlds.CampaignSystem.Hero Who(int i) =>
                    args.Count <= i ? null : args[i].Equals("me", StringComparison.OrdinalIgnoreCase) ? TaleWorlds.CampaignSystem.Hero.MainHero : Integration.ChatAiDossier.FindHero(args[i]);
                switch (sub)
                {
                    case "start":
                    case "preview":
                    {
                        var accuser = Who(1);
                        var defendant = Who(2);
                        if (accuser == null || defendant == null) return $"Usage: statecraft.court {sub} <accuser> <defendant> [charge...]  (hero not found)";
                        var charge = string.Join(" ", args.Skip(3));
                        if (sub == "preview") return Statecraft.Court.CourtService.Preview(accuser, defendant, charge);
                        Statecraft.Court.CourtService.StartTrial(accuser, defendant, charge, out var msg);
                        return msg;
                    }
                    case "show":
                    {
                        var which = args.Count > 1 ? args[1] : "last";
                        var @case = which == "last" ? state.Courts.LastOrDefault()
                            : int.TryParse(which, out var id) ? state.Courts.FirstOrDefault(c => c.Id == id) : null;
                        return @case == null ? "Case not found." : Statecraft.Court.CourtService.Transcript(@case);
                    }
                    case "view":
                        return args.Count > 1 && int.TryParse(args[1], out var viewId) ? Statecraft.Court.CourtUi.OpenCase(viewId) : Statecraft.Court.CourtUi.OpenLatest();
                    case "motives":
                    {
                        var kingdom = args.Count > 1 ? TaleWorlds.CampaignSystem.Kingdom.All.FirstOrDefault(k => k.StringId.Equals(args[1], StringComparison.OrdinalIgnoreCase))
                                                     : TaleWorlds.CampaignSystem.Clan.PlayerClan?.Kingdom;
                        if (kingdom == null) return "Usage: statecraft.court motives [kingdomId]";
                        var list = Statecraft.Court.CourtScheduler.Candidates(state, kingdom).OrderByDescending(c => c.Motive).Take(10).ToList();
                        var next = state.CourtNextSession.TryGetValue(kingdom.StringId, out var day) ? $"in {Math.Max(0, day - GameAccess.Today):0} days" : "not scheduled yet";
                        return $"{kingdom.Name}: next session {next}; {list.Count} grievance(s) at or above {StatecraftConfig.Court.MinMotive:0.0}:\n" +
                               string.Join("\n", list.Select(c => $"  {c.Motive:0.0}  {c.Accuser.Name} -> {c.Defendant.Name}: {string.Join("; ", c.Grievances)}"));
                    }
                    case "facts":
                    {
                        // statecraft.court facts [kingdomId] [sync]: stored grievance facts (executions, lost fiefs, rebellions, rumors) and misrule counters.
                        var sync = args.Skip(1).Any(a => a.Equals("sync", StringComparison.OrdinalIgnoreCase));
                        var kingdomArg = args.Skip(1).FirstOrDefault(a => !a.Equals("sync", StringComparison.OrdinalIgnoreCase));
                        var kingdom = kingdomArg != null ? TaleWorlds.CampaignSystem.Kingdom.All.FirstOrDefault(k => k.StringId.Equals(kingdomArg, StringComparison.OrdinalIgnoreCase))
                                                         : TaleWorlds.CampaignSystem.Clan.PlayerClan?.Kingdom;
                        if (kingdom == null) return "Usage: statecraft.court facts [kingdomId] [sync]";
                        if (sync) Statecraft.Court.CourtFacts.SyncWorldEvents(state, force: true);
                        var facts = state.CourtFacts.Where(f => f.KingdomId == kingdom.StringId).OrderByDescending(f => f.Day).Take(25).ToList();
                        var misrule = state.MisruleDays.Where(p => TaleWorlds.CampaignSystem.Settlements.Settlement.Find(p.Key)?.OwnerClan?.Kingdom == kingdom)
                                                       .OrderByDescending(p => p.Value).Take(10)
                                                       .Select(p => $"{TaleWorlds.CampaignSystem.Settlements.Settlement.Find(p.Key).Name} {p.Value}d").ToList();
                        return $"{kingdom.Name}: {facts.Count} fact(s) (of {state.CourtFacts.Count} stored)" +
                               (facts.Count > 0 ? "\n" + string.Join("\n", facts.Select(f => $"  day {f.Day:0} {f.Kind}{(f.UsedInCase != 0 ? $" (used in #{f.UsedInCase})" : "")}: {f.Text}")) : "") +
                               $"\nMisrule counters (need {TimeScale.Days(Math.Max(1, StatecraftConfig.Court.MisruleDays))}d): " + (misrule.Count > 0 ? string.Join(", ", misrule) : "none");
                    }
                    case "session":
                    {
                        var kingdom = args.Count > 1 ? TaleWorlds.CampaignSystem.Kingdom.All.FirstOrDefault(k => k.StringId.Equals(args[1], StringComparison.OrdinalIgnoreCase))
                                                     : TaleWorlds.CampaignSystem.Clan.PlayerClan?.Kingdom;
                        if (kingdom == null) return "Usage: statecraft.court session [kingdomId]";
                        state.CourtNextSession[kingdom.StringId] = GameAccess.Today;
                        Statecraft.Court.CourtScheduler.DailyTick();
                        return $"Session of {kingdom.Name} run now; see the log (Court: session ...).";
                    }
                    case "petition":
                    {
                        var who = Who(1);
                        var village = args.Count > 2 ? TaleWorlds.CampaignSystem.Settlements.Village.All.FirstOrDefault(v =>
                            v.Settlement.StringId.Equals(args[2], StringComparison.OrdinalIgnoreCase) || v.Name.ToString().Equals(args[2], StringComparison.OrdinalIgnoreCase)) : null;
                        if (who == null || village == null || args.Count < 4 || !int.TryParse(args[3], out var amount))
                            return "Usage: statecraft.court petition <hero|me> <village name or id> <amount> [projectId|-] [text...]";
                        var projectArg = args.Count > 4 ? args[4] : "-";
                        Api.IVillageProject project = null;
                        if (projectArg != "-")
                        {
                            project = Api.VillageProjectRegistry.Get(projectArg) ?? Api.VillageProjectRegistry.Get("villageinvest." + projectArg);
                            if (project == null) return $"Project '{projectArg}' not found. See statecraft.projects.";
                        }
                        Statecraft.Court.PetitionService.StartPetition(who, village, project, amount, string.Join(" ", args.Skip(5)), out var pmsg);
                        return pmsg;
                    }
                    case "petitions":
                    {
                        var kingdom = args.Count > 1 ? TaleWorlds.CampaignSystem.Kingdom.All.FirstOrDefault(k => k.StringId.Equals(args[1], StringComparison.OrdinalIgnoreCase))
                                                     : TaleWorlds.CampaignSystem.Clan.PlayerClan?.Kingdom;
                        if (kingdom == null) return "Usage: statecraft.court petitions [kingdomId]";
                        var best = Statecraft.Court.PetitionService.BestAiPetition(state, kingdom);
                        var grants = state.Courts.Where(c => c.Grant != null).Select(c =>
                            $"  #{c.Id} {Statecraft.Court.CourtService.Name(c.AccuserId)}: {c.Grant}, granted {c.AmountApplied:N0}, spent {c.GrantSpent:N0}" +
                            (c.Grant == State.PetitionGrant.Waiting ? $", {Math.Max(0, c.GrantDeadline - GameAccess.Today):0} days left" : ""));
                        return $"{kingdom.Name}: next AI petition: " +
                               (best == null ? "none (no lord wants a work he cannot pay, or petitions are off)" :
                                $"{best.Petitioner.Name} asks {best.Amount:N0} for {best.Project.Name} in {best.Village.Name} ({string.Join("; ", best.Grievances)})") +
                               "\nGrants:\n" + string.Join("\n", grants);
                    }
                    case "menu":
                        Statecraft.Court.CourtMenu.ShowHub();
                        return "Court menu opened.";
                    case "fine":
                    {
                        var clan = args.Count > 1 ? FindClanByQuery(args[1]) : null;
                        if (clan == null || args.Count < 3 || !int.TryParse(args[2], out var amount)) return "Usage: statecraft.court fine <clan> <amount>";
                        var plan = Statecraft.Court.Treasury.PlanClan(clan, amount);
                        var lines = Statecraft.Court.Treasury.Payers(clan).Select(h =>
                            $"  {h.Name}: gold {h.Gold:N0}, spare {Statecraft.Court.Treasury.Spare(h):N0}, pays {plan.Where(p => p.hero == h).Sum(p => p.amount):N0}");
                        return $"{clan.Name}: capacity {Statecraft.Court.Treasury.Capacity(clan):N0}, would pay {plan.Sum(p => p.amount):N0} of {amount:N0} (reserve {StatecraftConfig.Court.LordReserve:N0}/lord, max {StatecraftConfig.Court.MaxSpareFraction:P0} of the surplus):\n" +
                               string.Join("\n", lines);
                    }
                    default:
                    {
                        var last = state.Courts.Skip(Math.Max(0, state.Courts.Count - 5)).Select(Statecraft.Court.CourtService.Summary);
                        var myKingdom = TaleWorlds.CampaignSystem.Clan.PlayerClan?.Kingdom;
                        var jury = myKingdom == null ? "you are not in a kingdom" : Statecraft.Court.CourtService.PlayerJuryBlock(myKingdom) ?? $"you can be drawn for the jury of {myKingdom.Name}";
                        return $"Court: {(StatecraftConfig.Court.Enabled ? "enabled" : "disabled")}, AI {(Statecraft.Ai.AiClient.IsConnected ? "connected" : "NOT connected (required)")}; {state.Courts.Count} case(s) stored. Jury: {jury}.\n" +
                               string.Join("\n", last) +
                               "\nUsage: statecraft.court [start|preview <accuser> <defendant> [charge...] | show <id|last> | view [id] | motives [kingdom] | facts [kingdom] [sync] | session [kingdom] | petition <hero> <village> <amount> [project|-] [text] | petitions [kingdom] | menu | fine <clan> <amount>]";
                    }
                }
            });
        }

        /// <summary>statecraft.reset confirm → hard reset of the mod in this campaign (Infrastructure/HardReset). Without "confirm", the confirmation window.</summary>
        [CommandLineFunctionality.CommandLineArgumentFunction("reset", "statecraft")]
        public static string Reset(List<string> args)
        {
            return Safe(() =>
            {
                if (args != null && args.Count > 0 && args[0].Equals("confirm", StringComparison.OrdinalIgnoreCase)) return HardReset.Apply();
                HardReset.Request();
                return "Confirmation window opened (or use: statecraft.reset confirm).";
            });
        }

        [CommandLineFunctionality.CommandLineArgumentFunction("panel", "statecraft")]
        public static string Panel(List<string> args) => Safe(DevPanel.DevPanelLauncher.Toggle);

        /// <summary>statecraft.activity [days] → what the mod did per day in this session (ticks, investments, payouts, events).</summary>
        [CommandLineFunctionality.CommandLineArgumentFunction("activity", "statecraft")]
        public static string Activity(List<string> args)
        {
            return Safe(() =>
            {
                var days = args != null && args.Count > 0 && int.TryParse(args[0], out var d) && d > 0 ? d : 7;
                return ActivityTracker.Report(days, recent: 15);
            });
        }

        private static string ShortId(string id) =>
            id != null && id.StartsWith("villageinvest.", StringComparison.Ordinal) ? id.Substring("villageinvest.".Length) : id;

        private static string StatusPt(ProjectStatus status)
        {
            switch (status)
            {
                case ProjectStatus.Building: return "EM OBRA";
                case ProjectStatus.Operating: return "FUNCIONANDO";
                case ProjectStatus.Finished: return "ENCERRADO";
                case ProjectStatus.Cancelled: return "CANCELADO";
                case ProjectStatus.Orphaned: return "ORFAO";
                default: return status.ToString();
            }
        }

        /// <summary>Village by name (args from index start, joined by spaces, since the console splits on spaces) or the player's current settlement.</summary>
        private static Village ResolveVillage(List<string> args, int start, out string error)
        {
            error = null;
            if (args != null && args.Count > start)
            {
                var name = string.Join(" ", args.Skip(start));
                var found = Village.All.FirstOrDefault(v => string.Equals(v.Name.ToString(), name, StringComparison.OrdinalIgnoreCase)
                                                          || string.Equals(v.Settlement.StringId, name, StringComparison.OrdinalIgnoreCase));
                if (found == null) error = $"No village named '{name}'.";
                return found;
            }
            var current = Hero.MainHero?.CurrentSettlement;
            if (current?.IsVillage == true) return current.Village;
            error = "Enter a village (or give its name / StringId as argument).";
            return null;
        }

        private static string Safe(Func<string> body)
        {
            try { return body(); }
            catch (Exception ex) { return "Error: " + ex.Message; }
        }
    }
}
