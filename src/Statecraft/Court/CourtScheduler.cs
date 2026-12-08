using System;
using System.Collections.Generic;
using System.Linq;
using TaleWorlds.CampaignSystem;
using Statecraft.Ai;
using Statecraft.Config;
using Statecraft.Engine;
using Statecraft.Infrastructure;
using Statecraft.State;
using C = Statecraft.Config.StatecraftConfig.Court;

namespace Statecraft.Court
{
    /// <summary>
    /// AI lords bringing cases. Each kingdom (Court.AutoScope) holds a court session every Court.SessionIntervalDays
    /// (reference year); the first one is staggered so kingdoms do not all meet on the same day.
    /// At a session the RULES look for the strongest grievance, built from FACTS (Court/CourtFacts: executions, lost fiefs,
    /// rebellions, misrule, rumors, raids, unpaid upkeep); relation only scales it. Below Court.MinMotive nothing happens and
    /// no token is spent. At most one case per session; the AI then writes the charge from the grievances. With Court.PetitionChance the
    /// agenda is a petition instead (PetitionService.BestAiPetition), when some lord wants a work he cannot pay.
    /// </summary>
    public static class CourtScheduler
    {
        private static readonly Random Rng = new Random();

        public sealed class Candidate
        {
            public Hero Accuser;
            public Hero Defendant;
            public float Motive;
            public List<string> Grievances = new List<string>();
            /// <summary>Stored facts behind the case: marked as used when the trial opens.</summary>
            public List<CourtFact> Facts = new List<CourtFact>();
        }

        public static void DailyTick()
        {
            var state = StatecraftStateBehavior.Current;
            if (state == null || !StatecraftConfig.IsLoaded || !StatecraftConfig.General.Enabled || !C.Enabled) return;
            if (C.AutoScope == CourtScope.Off || !AiClient.IsConnected) return;

            var interval = Math.Max(1, TimeScale.Days(Math.Max(1, C.SessionIntervalDays)));
            var today = GameAccess.Today;
            foreach (var kingdom in Kingdoms())
            {
                if (!state.CourtNextSession.TryGetValue(kingdom.StringId, out var next))
                {
                    state.CourtNextSession[kingdom.StringId] = today + 1 + Rng.Next(interval); // stagger the first session
                    continue;
                }
                if (next > today) continue;
                if (state.Courts.Any(c => c.Status == CourtStatus.Pending && c.KingdomId == kingdom.StringId)) continue; // retry tomorrow

                // The agenda: sometimes a petition (a lord who wants a work he cannot pay), else the strongest grievance.
                if (Rng.NextDouble() < Math.Max(0f, Math.Min(1f, C.PetitionChance)))
                {
                    var petition = PetitionService.BestAiPetition(state, kingdom);
                    if (petition != null)
                    {
                        var p = PetitionService.StartPetition(petition.Petitioner, petition.Village, petition.Project, petition.Amount, null, out var pMessage,
                                                              auto: true, grievances: petition.Grievances);
                        if (p == null && pMessage != null && pMessage.Contains("Cannot open the petition now")) continue; // AI budget: tomorrow
                        if (p != null)
                        {
                            state.CourtNextSession[kingdom.StringId] = today + interval;
                            ModLog.Info($"Court: session in {kingdom.Name} - {pMessage} ({string.Join("; ", petition.Grievances)})");
                            continue;
                        }
                        ModLog.Debug($"Court: petition in {kingdom.Name} refused: {pMessage}");
                    }
                }

                var best = Candidates(state, kingdom).OrderByDescending(c => c.Motive).FirstOrDefault();
                if (best == null)
                {
                    state.CourtNextSession[kingdom.StringId] = today + interval;
                    ModLog.Debug($"Court: session in {kingdom.Name} - no grievance strong enough.");
                    continue;
                }
                var opened = CourtService.StartTrial(best.Accuser, best.Defendant, null, out var message, auto: true, grievances: best.Grievances);
                if (opened == null && message != null && message.Contains("Cannot open the trial now"))
                {
                    ModLog.Debug($"Court: session in {kingdom.Name} postponed: {message}");
                    continue; // AI budget: tomorrow
                }
                if (opened != null) foreach (var fact in best.Facts) fact.UsedInCase = opened.Id;
                state.CourtNextSession[kingdom.StringId] = today + interval;
                ModLog.Info($"Court: session in {kingdom.Name} - {message} (motive {best.Motive:0.0}: {string.Join("; ", best.Grievances)})");
            }
        }

        public static IEnumerable<Kingdom> Kingdoms()
        {
            var all = Kingdom.All.Where(k => k != null && !k.IsEliminated && k.Leader != null);
            return C.AutoScope == CourtScope.PlayerKingdom ? all.Where(k => k == Clan.PlayerClan?.Kingdom) : all;
        }

        /// <summary>
        /// Every accuser→defendant pair with a motive at or above Court.MinMotive. Also used by the console.
        /// Motive = (sum of the pair's grievances, CourtFacts) × relation factor + profile hints + a bit of chance.
        /// Without a fact there is no case, unless Court.GrudgeOnly brings back the old "bad relation is enough".
        /// </summary>
        public static List<Candidate> Candidates(StatecraftState state, Kingdom kingdom)
        {
            CourtFacts.SyncWorldEvents(state);
            var result = new List<Candidate>();
            var clans = kingdom.Clans.Where(c => c != null && !c.IsEliminated && !c.IsUnderMercenaryService && c.Leader != null && c.Leader.IsAlive).ToList();
            var cost = Math.Max(0, C.AccuseInfluenceCost);

            var grievances = CourtFacts.Grievances(state, kingdom, clans);
            if (C.GrudgeOnly)
                foreach (var accuserClan in clans)
                    foreach (var defendantClan in clans.Where(c => c != accuserClan && c.Leader != kingdom.Leader))
                    {
                        var relation = accuserClan.Leader.GetRelation(defendantClan.Leader);
                        if (relation < 0)
                            grievances.Add(new CourtFacts.Grievance
                            {
                                AccuserClan = accuserClan, Defendant = defendantClan.Leader, Kind = CourtFacts.Grudge, Weight = -relation / 10f,
                                Text = $"{accuserClan.Leader.Name} and {defendantClan.Leader.Name} are on bad terms (relation {relation})"
                            });
                    }

            foreach (var pair in grievances.GroupBy(g => (g.AccuserClan, g.Defendant)))
            {
                var accuserClan = pair.Key.AccuserClan;
                var accuser = accuserClan.Leader;
                var defendant = pair.Key.Defendant;
                if (accuserClan == Clan.PlayerClan || accuserClan.Influence < cost) continue;
                if (defendant == Hero.MainHero && !C.PlayerCanBeAccused) continue;
                if (state.CourtImmuneUntil.TryGetValue(defendant.StringId, out var until) && until > GameAccess.Today) continue;

                // Rumors are hints, not proof: only the strongest few count.
                var rumorCap = Math.Max(0, C.RumorMaxPerCase);
                var used = pair.Where(g => g.Kind != CourtFactKind.Rumor)
                               .Concat(pair.Where(g => g.Kind == CourtFactKind.Rumor).OrderByDescending(g => g.Weight).Take(rumorCap))
                               .OrderByDescending(g => g.Weight).ToList();
                if (used.Count == 0) continue;

                var c = new Candidate { Accuser = accuser, Defendant = defendant };
                var relationNow = accuser.GetRelation(defendant);
                c.Motive = used.Sum(g => g.Weight) * (used.All(g => g.Kind == CourtFacts.Grudge) ? 1f : CourtFacts.RelationFactor(relationNow));
                foreach (var g in used)
                {
                    c.Grievances.Add(g.Kind == CourtFacts.Grudge ? g.Text : $"{g.Text} [{AccuserRole(g.Role)}]");
                    if (g.Fact != null && !c.Facts.Contains(g.Fact)) c.Facts.Add(g.Fact);
                }
                if (relationNow <= -20) c.Grievances.Add($"{accuser.Name} and {defendant.Name} are on bad terms (relation {relationNow})");
                else if (relationNow >= 20) c.Grievances.Add($"{accuser.Name} is on good terms with {defendant.Name} (relation {relationNow}) but feels bound to speak");

                var accuserProfile = ClanProfiles.Get(accuserClan);
                var defendantProfile = ClanProfiles.Get(defendant.Clan);
                if (accuserProfile != null && defendantProfile != null)
                {
                    if (accuserProfile.Honor >= 1 && defendantProfile.Honor <= -1)
                    { c.Motive += 0.5f; c.Grievances.Add($"{defendant.Clan.Name} is known as devious"); }
                    if (defendantProfile.LoyaltyToRuler <= -1 && accuserProfile.LoyaltyToRuler >= 1)
                    { c.Motive += 0.5f; c.Grievances.Add($"{defendant.Clan.Name} is restless under the ruler"); }
                }
                c.Motive += (float)Rng.NextDouble(); // a bit of chance between similar grievances
                if (c.Motive >= C.MinMotive) result.Add(c);
            }
            return result;
        }

        private static string AccuserRole(string role)
        {
            switch (role)
            {
                case CourtFacts.Victim: return "the accuser's house was offended";
                case CourtFacts.Kin: return "the accuser is kin of the victim";
                case CourtFacts.Ruler: return "offense against the realm";
                case CourtFacts.Third: return "the accuser is moved by conscience";
                default: return role;
            }
        }
    }

    public sealed class CourtSchedulerBehavior : CampaignBehaviorBase
    {
        public override void RegisterEvents()
        {
            CampaignEvents.DailyTickEvent.AddNonSerializedListener(this, () =>
            {
                Guard("facts", CourtFacts.DailyTick);
                Guard("grants", PetitionService.DailyGrants);
                Guard("daily", CourtScheduler.DailyTick);
            });
            CampaignEvents.HeroKilledEvent.AddNonSerializedListener(this, (victim, killer, detail, notify) =>
                Guard("execution", () => CourtFacts.OnHeroKilled(victim, killer, detail, notify)));
            CampaignEvents.OnSettlementOwnerChangedEvent.AddNonSerializedListener(this, (settlement, open, newOwner, oldOwner, capturer, detail) =>
                Guard("fief", () => CourtFacts.OnOwnerChanged(settlement, open, newOwner, oldOwner, capturer, detail)));
            CampaignEvents.HourlyTickEvent.AddNonSerializedListener(this, () => Guard("hourly", CourtService.ResumeStalled));
        }

        public override void SyncData(IDataStore dataStore) { }

        private static void Guard(string what, Action action)
        {
            try { action(); }
            catch (Exception ex) { ModLog.Error($"Court scheduler: {what} tick failed.", ex); }
        }
    }
}
