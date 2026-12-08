using System;
using System.Collections.Generic;
using System.Linq;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Localization;
using Statecraft.Api;
using Statecraft.Config;

namespace Statecraft.Events
{
    /// <summary>Built-in behaviors usable by data-only events (village_events.xml).</summary>
    public enum EventHandlerKind
    {
        /// <summary>Uses Risk.Cold.* (seasons, chance, severity). Parameters: severity_mult, health_loss.</summary>
        Cold,
        /// <summary>Uses Risk.Bandits.* (security, nearby parties). Parameters: severity_mult, health_loss.</summary>
        Bandits,
        /// <summary>Joins the catastrophe pool (Risk.Disaster.*), drawn by weight. Parameters: severity_mult, health_loss.</summary>
        Disaster,
        /// <summary>Self-contained (risk or opportunity). Parameters: daily_chance, hearth_delta, health_delta, cooldown_days.</summary>
        Generic
    }

    /// <summary>
    /// Event defined in data. Every number comes from the config (Risk.*) or from the Parameters declared in the XML,
    /// which show up in MCM. The "neutral" fallbacks (multiplier 1, loss 0) only apply if the XML omits the parameter.
    /// </summary>
    public sealed class DataVillageEvent : IVillageEvent
    {
        public DataVillageEvent(string id, TextObject name, VillageEventKind kind, EventHandlerKind handler,
            IReadOnlyList<string> tags, IReadOnlyList<ProjectParameter> parameters, string message,
            IReadOnlyCollection<CampaignTime.Seasons> seasons, bool inBasePool, string sourceFile)
        {
            Id = id;
            Name = name;
            Kind = kind;
            Handler = handler;
            Tags = tags;
            Parameters = parameters;
            MessageTemplate = message;
            Seasons = seasons;
            InBasePool = inBasePool;
            SourceFile = sourceFile;
        }

        public string Id { get; }
        public TextObject Name { get; }
        public VillageEventKind Kind { get; }
        public IReadOnlyList<string> Tags { get; }
        public IReadOnlyList<ProjectParameter> Parameters { get; }
        public EventHandlerKind Handler { get; }

        /// <summary>Text with {VILLAGE} and {AMOUNT} (Hearth actually lost/gained).</summary>
        public string MessageTemplate { get; }

        /// <summary>Seasons in which it can happen (empty = all). For Cold, the Risk.Cold.Season.* settings ALSO apply.</summary>
        public IReadOnlyCollection<CampaignTime.Seasons> Seasons { get; }

        /// <summary>Disaster: takes part in the base draw (false = only happens through a DisasterRisk from projects, e.g. a mine accident).</summary>
        public bool InBasePool { get; }

        public string SourceFile { get; }

        public float GetDailyChance(IVillageEventContext ctx)
        {
            if (Seasons.Count > 0 && !Seasons.Contains(ctx.Season)) return 0f;
            switch (Handler)
            {
                case EventHandlerKind.Cold:
                {
                    var cold = StatecraftConfig.Risks.Cold;
                    if (!cold.Enabled || !StatecraftConfig.Risks.ColdInSeason(ctx.Season)) return 0f;
                    return cold.DailyChance * cold.Intensity;
                }
                case EventHandlerKind.Bandits:
                {
                    var bandits = StatecraftConfig.Risks.Bandits;
                    if (!bandits.Enabled) return 0f;
                    var baseChance = bandits.DailyChance
                                     + StatecraftConfig.Risks.BanditChancePerParty * ctx.NearbyBanditParties
                                     + ctx.GetExtraRisk("bandits");
                    return baseChance * SecurityFactor(ctx.EffectiveSecurity) * bandits.Intensity;
                }
                case EventHandlerKind.Disaster:
                    return 0f; // drawn by the pool in VillageRiskBehavior
                default:
                    return Param(ctx, "daily_chance", 0f);
            }
        }

        public TextObject Apply(IVillageEventContext ctx)
        {
            float applied;
            switch (Handler)
            {
                case EventHandlerKind.Cold:
                    applied = Damage(ctx, StatecraftConfig.Risks.Cold);
                    break;
                case EventHandlerKind.Bandits:
                    applied = Damage(ctx, StatecraftConfig.Risks.Bandits);
                    break;
                case EventHandlerKind.Disaster:
                    applied = Damage(ctx, StatecraftConfig.Risks.Disaster);
                    break;
                default:
                    applied = ctx.ChangeHearth(Param(ctx, "hearth_delta", 0f));
                    ctx.ChangeHealth(Param(ctx, "health_delta", 0f));
                    break;
            }

            if (string.IsNullOrEmpty(MessageTemplate)) return null;
            return new TextObject(MessageTemplate)
                .SetTextVariable("VILLAGE", ctx.Village.Name)
                .SetTextVariable("AMOUNT", Math.Abs(applied).ToString("0.#"));
        }

        /// <summary>Cooldown in days for generic events (parameter cooldown_days); the built-in handlers use Risk.*.CooldownDays.</summary>
        public int GenericCooldownDays(IVillageEventContext ctx) => (int)Math.Round(Param(ctx, "cooldown_days", 0f));

        private float Damage(IVillageEventContext ctx, StatecraftConfig.Risks.RiskSettings risk)
        {
            var severity = risk.Severity * risk.Intensity * Param(ctx, "severity_mult", 1f);
            var applied = ctx.ChangeHearth(-severity);
            ctx.ChangeHealth(-Param(ctx, "health_loss", 0f) * risk.Intensity);
            return applied;
        }

        /// <summary>
        /// Bandit multiplier by effective security: 1 at the threshold, grows as security falls, shrinks as it rises,
        /// limited to [Risk.Bandits.MinSecurityFactor, MaxSecurityFactor].
        /// </summary>
        private static float SecurityFactor(float security)
        {
            var threshold = StatecraftConfig.Risks.BanditSecurityThreshold;
            var min = StatecraftConfig.Risks.BanditMinSecurityFactor;
            var max = StatecraftConfig.Risks.BanditMaxSecurityFactor;
            if (threshold <= 0) return min;
            var factor = 1f + (threshold - security) / threshold;
            return Math.Max(min, Math.Min(max, factor));
        }

        private float Param(IVillageEventContext ctx, string id, float neutral) =>
            Parameters.Any(p => p.Id == id) ? ctx.GetParameter(id) : neutral;

        public override string ToString() => $"{Id} ({Handler}, {SourceFile})";
    }
}
