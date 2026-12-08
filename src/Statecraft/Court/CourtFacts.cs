using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Actions;
using TaleWorlds.CampaignSystem.CharacterDevelopment;
using TaleWorlds.CampaignSystem.Settlements;
using Statecraft.Config;
using Statecraft.Engine;
using Statecraft.Infrastructure;
using Statecraft.Integration;
using Statecraft.State;
using C = Statecraft.Config.StatecraftConfig.Court;

namespace Statecraft.Court
{
    /// <summary>
    /// Why a lord goes to court. A motive comes from a FACT; relation only changes the will to accuse.
    ///
    /// Facts recorded by the mod (state.CourtFacts, kept for Court.FactDays):
    ///   - executions (CampaignEvents.HeroKilledEvent, Executed / ExecutionAfterMapEvent);
    ///   - a town or castle lost to a siege, or to a rebellion (OnSettlementOwnerChangedEvent);
        ///   - tavern rumors that name a lord (the last Court.RumorCount rumors of ChatAi's world_events.json).
    /// Read live from the game: misrule (state.MisruleDays: days in a row of low loyalty, low security or hunger),
    /// fief hoarding (Clan.Fiefs), raids and unpaid upkeep (village records).
    ///
    /// Each fact yields grievances for whoever has a reason to accuse: the offended house (role victim), relatives of the
    /// victim in other houses (kin), the ruler for offenses against the realm (ruler), and houses moved by the trait tied
    /// to the fact (third party). Weight = base × role × trait; the scheduler then sums per pair and applies relation.
    /// </summary>
    public static class CourtFacts
    {
        public const string Victim = "victim", Kin = "kin", Ruler = "ruler", Third = "third";
        public const string Misrule = "misrule", Hoard = "hoard", Raid = "raid", Unpaid = "unpaid", Grudge = "grudge";

        public sealed class Grievance
        {
            public Clan AccuserClan;
            public Hero Defendant;
            public string Kind;
            public string Role;
            public float Weight;
            public string Text;
            /// <summary>The stored fact behind it (null for live grievances: misrule, hoarding, village records).</summary>
            public CourtFact Fact;
        }

        private static int Window => TimeScale.Days(Math.Max(1, C.FactDays));

        private static bool Active(StatecraftState state) =>
            state != null && StatecraftConfig.IsLoaded && StatecraftConfig.General.Enabled && C.Enabled;

        // ------------------------------------------------------------------ recording

        public static void OnHeroKilled(Hero victim, Hero killer, KillCharacterAction.KillCharacterActionDetail detail, bool showNotification)
        {
            if (victim == null || killer == null || killer == victim) return;
            if (detail != KillCharacterAction.KillCharacterActionDetail.Executed &&
                detail != KillCharacterAction.KillCharacterActionDetail.ExecutionAfterMapEvent) return;
            var state = StatecraftStateBehavior.Current;
            if (!Active(state) || killer.Clan?.Kingdom == null) return;
            Add(state, new CourtFact
            {
                Kind = CourtFactKind.Execution,
                Day = GameAccess.Today,
                HeroId = killer.StringId,
                VictimId = victim.StringId,
                KingdomId = killer.Clan.Kingdom.StringId,
                Text = $"{killer.Name} executed {victim.Name}{OfClan(victim)}"
            });
        }

        public static void OnOwnerChanged(Settlement settlement, bool openToClaim, Hero newOwner, Hero oldOwner, Hero capturer,
                                          ChangeOwnerOfSettlementAction.ChangeOwnerOfSettlementDetail detail)
        {
            if (settlement == null || !settlement.IsFortification || oldOwner == null) return;
            var kingdom = oldOwner.Clan?.Kingdom;
            if (kingdom == null) return;
            string kind, text;
            if (detail == ChangeOwnerOfSettlementAction.ChangeOwnerOfSettlementDetail.BySiege)
            {
                if (newOwner?.Clan?.Kingdom == kingdom) return; // changed hands inside the kingdom
                kind = CourtFactKind.FiefLost;
                var enemy = newOwner?.Clan?.Kingdom?.Name?.ToString() ?? newOwner?.Clan?.Name?.ToString() ?? "the enemy";
                text = $"{oldOwner.Name} lost {settlement.Name} to a siege by {enemy}";
            }
            else if (detail == ChangeOwnerOfSettlementAction.ChangeOwnerOfSettlementDetail.ByRebellion)
            {
                kind = CourtFactKind.Rebellion;
                text = $"{settlement.Name} rebelled against its lord {oldOwner.Name}";
            }
            else return;
            var state = StatecraftStateBehavior.Current;
            if (!Active(state)) return;
            Add(state, new CourtFact
            {
                Kind = kind, Day = GameAccess.Today, HeroId = oldOwner.StringId, KingdomId = kingdom.StringId,
                SettlementId = settlement.StringId, Text = text
            });
        }

        /// <summary>Daily: misrule counters and pruning of old facts.</summary>
        public static void DailyTick()
        {
            var state = StatecraftStateBehavior.Current;
            if (!Active(state)) return;
            foreach (var town in Town.AllTowns.Concat(Town.AllCastles))
            {
                var settlement = town?.Settlement;
                if (settlement == null) continue;
                var id = settlement.StringId;
                if (settlement.OwnerClan?.Kingdom == null) { state.MisruleDays.Remove(id); continue; }
                if (settlement.IsUnderSiege) continue; // a siege is not the lord's misrule; keep the counter as it is
                var bad = town.Loyalty < C.MisruleLoyalty || town.Security < C.MisruleSecurity || town.FoodStocks <= 0f;
                if (bad) state.MisruleDays[id] = (state.MisruleDays.TryGetValue(id, out var n) ? n : 0) + 1;
                else state.MisruleDays.Remove(id);
            }
            var since = GameAccess.Today - Window;
            state.CourtFacts.RemoveAll(f => f.Day < since);
        }

        private static void Add(StatecraftState state, CourtFact fact)
        {
            state.CourtFacts.Add(fact);
            ModLog.Debug($"Court fact: {fact.Kind} - {fact.Text}");
        }

        private static string OfClan(Hero hero) => hero.Clan != null ? $" of {hero.Clan.Name}" : "";

        // ------------------------------------------------------------------ ChatAi world events (read only)

        private static string _lastPath;
        private static DateTime _lastWrite;

        /// <summary>Reads the latest rumors from ChatAi's world_events.json. Only when the file changed.</summary>
        public static void SyncWorldEvents(StatecraftState state, bool force = false)
        {
            if (!Active(state) || !C.WorldEvents) return;
            var folder = ChatAiDossier.CampaignFolder();
            if (folder == null) return;
            var path = Path.Combine(folder, "world_events.json");
            if (!File.Exists(path)) return;
            var write = File.GetLastWriteTimeUtc(path);
            if (!force && path == _lastPath && write == _lastWrite) return;

            JArray events;
            try { events = JObject.Parse(File.ReadAllText(path))["Events"] as JArray; }
            catch (Exception ex) { ModLog.Debug($"Court: world_events.json not readable now ({ex.Message}); next time."); return; }
            _lastPath = path;
            _lastWrite = write;
            if (events == null) return;

            var known = new HashSet<string>(state.CourtFacts.Where(f => f.SourceId != null).Select(f => f.SourceId.Split('|')[0]));
            var added = 0;
            if (C.RumorCount > 0)
            {
                var rumors = events.Where(e => ((string)e["Id"])?.Contains(":narr:rumor:") == true).ToList();
                var names = NameIndex();
                foreach (var e in rumors.Skip(Math.Max(0, rumors.Count - C.RumorCount)))
                {
                    var id = (string)e["Id"];
                    if (known.Contains(id)) continue;
                    added += ReadRumor(state, id, (string)e["Description"], names);
                }
            }
            if (added > 0) ModLog.Info($"Court: {added} new grievance fact(s) from ChatAi world events.");
        }

        /// <summary>Name → the only living lord with it (names shared by several lords are left out: too ambiguous).</summary>
        private static Dictionary<string, Hero> NameIndex()
        {
            var map = new Dictionary<string, Hero>(StringComparer.Ordinal);
            var clash = new HashSet<string>(StringComparer.Ordinal);
            foreach (var hero in Hero.AllAliveHeroes)
            {
                if (hero == null || !hero.IsLord || hero.Clan?.Kingdom == null) continue;
                foreach (var name in new[] { hero.FirstName?.ToString(), hero.Name?.ToString() }.Distinct())
                {
                    if (string.IsNullOrWhiteSpace(name) || name.Length < 4 || clash.Contains(name)) continue;
                    if (map.TryGetValue(name, out var other) && other != hero) { map.Remove(name); clash.Add(name); }
                    else map[name] = hero;
                }
            }
            return map;
        }

        private static int ReadRumor(StatecraftState state, string id, string description, Dictionary<string, Hero> names)
        {
            if (string.IsNullOrWhiteSpace(description)) return 0;
            var heroes = new HashSet<Hero>();
            foreach (var pair in names)
            {
                if (description.IndexOf(pair.Key, StringComparison.Ordinal) < 0) continue;
                if (Regex.IsMatch(description, @"(?<!\p{L})" + Regex.Escape(pair.Key) + @"(?!\p{L})")) heroes.Add(pair.Value);
            }
            var snippet = description.Length > 300 ? description.Substring(0, 300) + "..." : description;
            foreach (var hero in heroes)
                Add(state, new CourtFact
                {
                    Kind = CourtFactKind.Rumor, Day = GameAccess.Today, HeroId = hero.StringId, KingdomId = hero.Clan.Kingdom.StringId,
                    SourceId = $"{id}|{hero.StringId}", Text = $"tavern rumor naming {hero.Name}: \"{snippet}\""
                });
            return heroes.Count;
        }

        // ------------------------------------------------------------------ grievances

        /// <summary>Every grievance in this kingdom, from stored facts and from the live state of the realm.</summary>
        public static List<Grievance> Grievances(StatecraftState state, Kingdom kingdom, ICollection<Clan> clans)
        {
            var list = new List<Grievance>();
            var ruler = kingdom.Leader;
            var rulerClan = ruler?.Clan;
            var since = GameAccess.Today - Window;

            void Yield(Clan accuser, Hero defendant, string role, string kind, float baseWeight, string text, CourtFact fact = null)
            {
                if (accuser == null || defendant == null || baseWeight <= 0f || !clans.Contains(accuser)) return;
                if (!defendant.IsAlive || defendant.Clan == null || defendant.Clan == accuser || defendant == ruler) return;
                if (defendant.Clan.Kingdom != kingdom || defendant.Clan.IsUnderMercenaryService) return;
                if (list.Any(g => g.AccuserClan == accuser && g.Defendant == defendant && g.Text == text)) return;
                var weight = baseWeight * RoleFactor(role) * TraitFactor(accuser.Leader, kind);
                if (weight <= 0f) return;
                list.Add(new Grievance { AccuserClan = accuser, Defendant = defendant, Kind = kind, Role = role, Weight = weight, Text = text, Fact = fact });
            }

            IEnumerable<Clan> MovedBy(string kind) => clans.Where(c => c != rulerClan && Level(c.Leader, kind) >= 1);

            foreach (var fact in state.CourtFacts)
            {
                if (fact.UsedInCase != 0 || fact.Day < since || fact.KingdomId != kingdom.StringId) continue;
                var culprit = Hero.Find(fact.HeroId);
                if (culprit == null) continue;
                var victim = fact.VictimId != null ? Hero.Find(fact.VictimId) : null;
                switch (fact.Kind)
                {
                    case CourtFactKind.Execution:
                        if (victim?.Clan?.Kingdom == kingdom)
                        {
                            Yield(victim.Clan, culprit, Victim, fact.Kind, C.MotiveExecution, fact.Text, fact);
                            Yield(rulerClan, culprit, Ruler, fact.Kind, C.MotiveExecution, fact.Text, fact);
                        }
                        foreach (var relative in RelativesOf(victim))
                            Yield(relative.Clan, culprit, Kin, fact.Kind, C.MotiveExecution, $"{fact.Text}, kin of {relative.Name}", fact);
                        foreach (var clan in MovedBy(fact.Kind)) Yield(clan, culprit, Third, fact.Kind, C.MotiveExecution, fact.Text, fact);
                        break;
                    case CourtFactKind.FiefLost:
                    case CourtFactKind.Rebellion:
                        var weight = fact.Kind == CourtFactKind.FiefLost ? C.MotiveFiefLost : C.MotiveRebellion;
                        Yield(rulerClan, culprit, Ruler, fact.Kind, weight, fact.Text, fact);
                        foreach (var clan in MovedBy(fact.Kind)) Yield(clan, culprit, Third, fact.Kind, weight, fact.Text, fact);
                        break;
                    case CourtFactKind.Rumor:
                        Yield(rulerClan, culprit, Ruler, fact.Kind, C.MotiveRumor, fact.Text, fact);
                        foreach (var clan in MovedBy(fact.Kind)) Yield(clan, culprit, Third, fact.Kind, C.MotiveRumor, fact.Text, fact);
                        break;
                }
            }

            // Misrule: a fief of the kingdom badly governed for days in a row.
            var misruleDays = TimeScale.Days(Math.Max(1, C.MisruleDays));
            foreach (var pair in state.MisruleDays)
            {
                if (pair.Value < misruleDays) continue;
                var settlement = Settlement.Find(pair.Key);
                var town = settlement?.Town;
                var owner = settlement?.OwnerClan?.Leader;
                if (town == null || owner == null || settlement.OwnerClan.Kingdom != kingdom) continue;
                var text = $"{settlement.Name}, fief of {settlement.OwnerClan.Name}, misgoverned for {pair.Value} days " +
                           $"(loyalty {town.Loyalty:0}, security {town.Security:0}, food {town.FoodStocks:0})";
                Yield(rulerClan, owner, Ruler, Misrule, C.MotiveMisrule, text);
                foreach (var clan in MovedBy(Misrule)) Yield(clan, owner, Third, Misrule, C.MotiveMisrule, text);
            }

            // Hoarding: many fiefs, while houses moved by calculation have none.
            foreach (var hoarder in clans.Where(c => c.Fiefs.Count >= Math.Max(1, C.HoardMinFiefs)))
            {
                var text = $"{hoarder.Name} holds {hoarder.Fiefs.Count} fiefs while other houses have none";
                foreach (var clan in MovedBy(Hoard).Where(c => c.Fiefs.Count == 0)) Yield(clan, hoarder.Leader, Third, Hoard, C.MotiveHoard, text);
            }

            // Village records: raids on the own kingdom and unpaid upkeep.
            foreach (var pair in state.Villages)
            {
                var village = GameAccess.FindVillage(pair.Key);
                var name = village?.Name?.ToString() ?? pair.Key;
                var ownerClan = village?.Settlement?.OwnerClan;
                foreach (var e in pair.Value?.Log ?? Enumerable.Empty<VillageLogEntry>())
                {
                    if (e.Day < since || (e.Kind != VillageLogKind.Raid && e.Kind != VillageLogKind.Unpaid)) continue;
                    var clan = e.ClanId != null ? Clan.FindFirst(c => c.StringId == e.ClanId) : null;
                    var doer = (e.HeroId != null ? Hero.Find(e.HeroId) : null) ?? clan?.Leader;
                    if (doer?.Clan?.Kingdom != kingdom) continue;
                    if (e.Kind == VillageLogKind.Raid)
                    {
                        if (ownerClan?.Kingdom != kingdom) continue;
                        var text = $"{doer.Clan.Name} raided {name}, a village of its own kingdom";
                        Yield(ownerClan, doer, Victim, Raid, C.MotiveRaid, text);
                        Yield(rulerClan, doer, Ruler, Raid, C.MotiveRaid, text);
                        foreach (var c in MovedBy(Raid)) Yield(c, doer, Third, Raid, C.MotiveRaid, text);
                    }
                    else
                    {
                        var text = $"{doer.Clan.Name} stopped paying the upkeep of works in {name}";
                        Yield(ownerClan, doer, Victim, Unpaid, C.MotiveUnpaid, text);
                        Yield(rulerClan, doer, Ruler, Unpaid, C.MotiveUnpaid, text);
                    }
                }
            }
            return list;
        }

        /// <summary>Parents, spouse, children and siblings who are alive and lead or belong to another house.</summary>
        private static IEnumerable<Hero> RelativesOf(Hero hero)
        {
            if (hero == null) return Enumerable.Empty<Hero>();
            var all = new List<Hero> { hero.Father, hero.Mother, hero.Spouse };
            all.AddRange(hero.Children);
            all.AddRange(hero.Siblings);
            return all.Where(h => h != null && h.IsAlive && h.Clan != null && h.Clan != hero.Clan).Distinct();
        }

        private static float RoleFactor(string role)
        {
            switch (role)
            {
                case Victim: return C.RoleVictim;
                case Kin: return C.RoleKin;
                case Ruler: return C.RoleRuler;
                case Third: return C.RoleThird;
                default: return 1f;
            }
        }

        /// <summary>The trait that makes a lord care about this kind of fact.</summary>
        private static TraitObject TraitFor(string kind)
        {
            switch (kind)
            {
                case CourtFactKind.Execution:
                case Raid: return DefaultTraits.Mercy;
                case CourtFactKind.FiefLost: return DefaultTraits.Valor;
                case CourtFactKind.Rebellion:
                case CourtFactKind.Rumor: return DefaultTraits.Honor;
                case Misrule:
                case Unpaid: return DefaultTraits.Generosity;
                case Hoard: return DefaultTraits.Calculating;
                default: return null;
            }
        }

        private static int Level(Hero hero, string kind)
        {
            var trait = TraitFor(kind);
            return hero == null || trait == null ? 0 : hero.GetTraitLevel(trait);
        }

        private static float TraitFactor(Hero accuser, string kind) => Math.Max(0.2f, 1f + C.TraitWeight * Level(accuser, kind));

        /// <summary>Bad relation raises the will to accuse, good relation lowers it (±Court.RelationFactor at ∓50).</summary>
        public static float RelationFactor(int relation) => 1f + C.RelationFactor * Math.Max(-1f, Math.Min(1f, -relation / 50f));

        public static string RolePt(string role)
        {
            switch (role)
            {
                case Victim: return "vítima";
                case Kin: return "parente";
                case Ruler: return "governante";
                case Third: return "terceiro";
                default: return role;
            }
        }
    }
}
