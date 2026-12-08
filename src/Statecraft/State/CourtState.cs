using System.Collections.Generic;
using Newtonsoft.Json;

namespace Statecraft.State
{
    public static class CourtKind
    {
        public const string Trial = "trial";
        public const string Petition = "petition";
    }

    public static class CourtStatus
    {
        /// <summary>Waiting for the AI answer.</summary>
        public const string Pending = "pending";
        public const string Resolved = "resolved";
        /// <summary>Dropped without effect (invalid AI answer, a party died, AI off...). See Note.</summary>
        public const string Archived = "archived";
    }

    public static class CourtVote
    {
        public const string Convict = "convict";
        public const string Acquit = "acquit";
        public const string Neutral = "neutral";
    }

    public static class CourtPenaltyKind
    {
        public const string None = "none";
        public const string Fine = "fine";
        public const string Relation = "relation";
        public const string Renown = "renown";
        /// <summary>The defendant loses a fief: the game's own vote (SettlementClaimantDecision) decides who receives it.</summary>
        public const string Fief = "fief";
        /// <summary>The defendant's clan is expelled from the kingdom (the game's vote, or directly: Court.ExpelMode).</summary>
        public const string Expel = "expel";
    }

    public static class CourtDestination
    {
        /// <summary>Fine to the ruler's purse.</summary>
        public const string Ruler = "ruler";
        /// <summary>Fine split among all houses of the kingdom (except the defendant's).</summary>
        public const string Houses = "houses";
        /// <summary>Fine to the accuser, as compensation.</summary>
        public const string Victim = "victim";
    }

    /// <summary>One court session: a trial or a petition. Stored in our save JSON only.</summary>
    public sealed class CourtCase
    {
        [JsonProperty("id")] public int Id { get; set; }
        [JsonProperty("kind")] public string Kind { get; set; } = CourtKind.Trial;
        [JsonProperty("status")] public string Status { get; set; } = CourtStatus.Pending;
        [JsonProperty("day")] public double Day { get; set; }
        [JsonProperty("kingdom")] public string KingdomId { get; set; }
        [JsonProperty("ruler")] public string RulerId { get; set; }
        [JsonProperty("accuser")] public string AccuserId { get; set; }
        [JsonProperty("defendant")] public string DefendantId { get; set; }
        /// <summary>Jury: clan ids (their leaders speak).</summary>
        [JsonProperty("jury")] public List<string> Jury { get; set; } = new List<string>();
        /// <summary>Charge as given (console/player) or as formulated by the AI.</summary>
        [JsonProperty("charge")] public string Charge { get; set; }
        [JsonProperty("lines")] public List<CourtLine> Lines { get; set; } = new List<CourtLine>();
        /// <summary>Relation changes caused by what was said (AI-judged, capped by the mod), applied when the case is resolved.</summary>
        [JsonProperty("effects")] public List<CourtEffect> Effects { get; set; } = new List<CourtEffect>();

        /// <summary>Session parts already written (CourtPart.*), in any order.</summary>
        [JsonProperty("done")] public List<string> Done { get; set; } = new List<string>();
        /// <summary>The player's seat in this case (CourtRole.*), or null.</summary>
        [JsonProperty("playerRole", NullValueHandling = NullValueHandling.Ignore)] public string PlayerRole { get; set; }
        /// <summary>The player declined to take part: the AI speaks for the defendant/ruler; a juror seat is just empty.</summary>
        [JsonProperty("abstained", DefaultValueHandling = DefaultValueHandling.Ignore)] public bool PlayerAbstained { get; set; }
        /// <summary>The player was asked whether to enter the court.</summary>
        [JsonProperty("invited", DefaultValueHandling = DefaultValueHandling.Ignore)] public bool PlayerInvited { get; set; }
        /// <summary>Part the session waits for from the player (CourtPart.*), or null.</summary>
        [JsonProperty("awaiting", NullValueHandling = NullValueHandling.Ignore)] public string Awaiting { get; set; }
        /// <summary>Opened by the AI scheduler (not by the console/player).</summary>
        [JsonProperty("auto", DefaultValueHandling = DefaultValueHandling.Ignore)] public bool Auto { get; set; }
        /// <summary>Facts the scheduler found against the defendant (motive of the accuser), given to the AI.</summary>
        [JsonProperty("grievances")] public List<string> Grievances { get; set; } = new List<string>();
        /// <summary>The AI ruler's raw decision (JSON), kept until the verdict is applied.</summary>
        [JsonProperty("rulerAi", NullValueHandling = NullValueHandling.Ignore)] public string RulerAnswer { get; set; }
        /// <summary>The player already read the outcome (court screen / notification).</summary>
        [JsonProperty("seen", DefaultValueHandling = DefaultValueHandling.Ignore)] public bool Seen { get; set; }

        [JsonProperty("juryVerdict", NullValueHandling = NullValueHandling.Ignore)] public string JuryVerdict { get; set; }
        [JsonProperty("verdict", NullValueHandling = NullValueHandling.Ignore)] public string Verdict { get; set; }
        /// <summary>The ruler went against the jury (paid influence).</summary>
        [JsonProperty("overruled", DefaultValueHandling = DefaultValueHandling.Ignore)] public bool Overruled { get; set; }
        [JsonProperty("penalty", NullValueHandling = NullValueHandling.Ignore)] public string Penalty { get; set; }
        [JsonProperty("dest", NullValueHandling = NullValueHandling.Ignore)] public string Destination { get; set; }
        /// <summary>How many heroes received the fine.</summary>
        [JsonProperty("rcpt", DefaultValueHandling = DefaultValueHandling.Ignore)] public int Recipients { get; set; }
        /// <summary>Clan that received a compensation (destination "victim").</summary>
        [JsonProperty("victim", NullValueHandling = NullValueHandling.Ignore)] public string VictimClanId { get; set; }
        /// <summary>Penalty "fief": the town/castle taken from the defendant (settlement StringId).</summary>
        [JsonProperty("fief", NullValueHandling = NullValueHandling.Ignore)] public string FiefId { get; set; }
        /// <summary>Requested size (gold for fines, points for relation/renown), before limits.</summary>
        [JsonProperty("asked", DefaultValueHandling = DefaultValueHandling.Ignore)] public int AmountAsked { get; set; }
        /// <summary>What really happened after the mod's limits.</summary>
        [JsonProperty("applied", DefaultValueHandling = DefaultValueHandling.Ignore)] public int AmountApplied { get; set; }
        /// <summary>Human-readable outcome / why it was archived.</summary>
        [JsonProperty("note", NullValueHandling = NullValueHandling.Ignore)] public string Note { get; set; }
        [JsonProperty("src", NullValueHandling = NullValueHandling.Ignore)] public string Source { get; set; }
        /// <summary>Influence the accuser paid (refunded if the case is archived).</summary>
        [JsonProperty("paid", DefaultValueHandling = DefaultValueHandling.Ignore)] public int InfluencePaid { get; set; }

        // ── Petitions (Kind = petition): AccuserId is the petitioner, DefendantId is empty; Convict = approve, Acquit = reject ──
        /// <summary>Village the money is for (settlement StringId).</summary>
        [JsonProperty("village", NullValueHandling = NullValueHandling.Ignore)] public string VillageId { get; set; }
        /// <summary>Project the money is for, or null (any work in the village).</summary>
        [JsonProperty("project", NullValueHandling = NullValueHandling.Ignore)] public string ProjectId { get; set; }
        /// <summary>Real gold price of the project when the petition was made (0 = no project). Asking more is the "esquema".</summary>
        [JsonProperty("cost", DefaultValueHandling = DefaultValueHandling.Ignore)] public int ProjectCost { get; set; }
        /// <summary>Petitioner clan (the gold goes to its leader).</summary>
        [JsonProperty("pclan", NullValueHandling = NullValueHandling.Ignore)] public string PetitionerClanId { get; set; }
        /// <summary>After approval: PetitionGrant.* (waiting → spent | embezzled | unnoticed).</summary>
        [JsonProperty("grant", NullValueHandling = NullValueHandling.Ignore)] public string Grant { get; set; }
        /// <summary>Day by which the granted gold must be spent in the village.</summary>
        [JsonProperty("deadline", DefaultValueHandling = DefaultValueHandling.Ignore)] public double GrantDeadline { get; set; }
        /// <summary>Gold the petitioner clan has spent on works in the village since the grant.</summary>
        [JsonProperty("spent", DefaultValueHandling = DefaultValueHandling.Ignore)] public int GrantSpent { get; set; }
        /// <summary>The player's clan contribution to this petition (shown to him).</summary>
        [JsonProperty("mine", DefaultValueHandling = DefaultValueHandling.Ignore)] public int PlayerContribution { get; set; }
        /// <summary>Clan that paid the most (accuses if the money is diverted).</summary>
        [JsonProperty("topPayer", NullValueHandling = NullValueHandling.Ignore)] public string TopPayerClanId { get; set; }
        /// <summary>Trial opened from this petition (embezzlement).</summary>
        [JsonProperty("from", DefaultValueHandling = DefaultValueHandling.Ignore)] public int FromPetition { get; set; }
    }

    public static class PetitionGrant
    {
        /// <summary>Gold received; the works must start before GrantDeadline.</summary>
        public const string Waiting = "waiting";
        /// <summary>Spent on works in the village (at least the granted gold minus Court.EmbezzleTolerance).</summary>
        public const string Spent = "spent";
        /// <summary>Not spent, and someone noticed: an embezzlement trial was opened.</summary>
        public const string Embezzled = "embezzled";
        /// <summary>Not spent, and nobody noticed (or the trial could not be opened).</summary>
        public const string Unnoticed = "unnoticed";
    }

    /// <summary>Parts of a session, in speaking order.</summary>
    public static class CourtPart
    {
        public const string Opening = "opening";
        public const string Accusation = "accusation";
        public const string Defense = "defense";
        /// <summary>The AI jurors (all at once).</summary>
        public const string Jury = "jury";
        /// <summary>The player's juror seat (speaks last in the jury).</summary>
        public const string PlayerJuror = "player_juror";
        /// <summary>The ruler's verdict, penalty and pronouncement.</summary>
        public const string Ruler = "ruler";
    }

    public static class CourtRole
    {
        public const string Ruler = "ruler";
        public const string Accuser = "accuser";
        public const string Defendant = "defendant";
        public const string Juror = "juror";
    }

    /// <summary>A speaker's words hurt (or pleased) someone in the court: relation change between the two heroes.</summary>
    public sealed class CourtEffect
    {
        [JsonProperty("f")] public string FromHeroId { get; set; }
        [JsonProperty("t")] public string ToHeroId { get; set; }
        [JsonProperty("c")] public int Change { get; set; }
        [JsonProperty("w", NullValueHandling = NullValueHandling.Ignore)] public string Why { get; set; }
    }

    /// <summary>One line of the session transcript.</summary>
    public sealed class CourtLine
    {
        [JsonProperty("h")] public string HeroId { get; set; }
        [JsonProperty("r")] public string Role { get; set; }
        /// <summary>Session part (CourtPart.*): lines are shown in part order, whatever order they were written in.</summary>
        [JsonProperty("p", NullValueHandling = NullValueHandling.Ignore)] public string Part { get; set; }
        [JsonProperty("t")] public string Text { get; set; }
        [JsonProperty("v", NullValueHandling = NullValueHandling.Ignore)] public string Vote { get; set; }
        /// <summary>1 (mild) .. 3 (strong).</summary>
        [JsonProperty("s", DefaultValueHandling = DefaultValueHandling.Ignore)] public int Strength { get; set; }
    }
    /// <summary>Kinds of CourtFact. Strings in the save, so new kinds never break old saves.</summary>
    public static class CourtFactKind
    {
        public const string Execution = "execution";
        public const string FiefLost = "fiefLost";
        public const string Rebellion = "rebellion";
        public const string Rumor = "rumor";
    }

    /// <summary>
    /// Something that happened and can become a grievance in court (Court/CourtFacts): an execution, a fief lost to a
    /// siege or a rebellion, a tavern rumor (ChatAi's world events). Kept for
    /// Court.FactDays; a fact used in a trial is marked and not used again.
    /// </summary>
    public sealed class CourtFact
    {
        [JsonProperty("k")] public string Kind { get; set; }
        [JsonProperty("d")] public double Day { get; set; }
        /// <summary>Who did it (the possible defendant).</summary>
        [JsonProperty("h")] public string HeroId { get; set; }
        /// <summary>Who was harmed (the executed hero), if anyone.</summary>
        [JsonProperty("vi", NullValueHandling = NullValueHandling.Ignore)] public string VictimId { get; set; }
        /// <summary>Third hero involved, if any.</summary>
        [JsonProperty("o", NullValueHandling = NullValueHandling.Ignore)] public string OtherId { get; set; }
        /// <summary>Kingdom of the culprit when it happened: the fact only counts there.</summary>
        [JsonProperty("kg", NullValueHandling = NullValueHandling.Ignore)] public string KingdomId { get; set; }
        [JsonProperty("s", NullValueHandling = NullValueHandling.Ignore)] public string SettlementId { get; set; }
        /// <summary>World event id (ChatAi), so the same event is never read twice.</summary>
        [JsonProperty("src", NullValueHandling = NullValueHandling.Ignore)] public string SourceId { get; set; }
        /// <summary>English sentence for the prompt.</summary>
        [JsonProperty("t")] public string Text { get; set; }
        /// <summary>Case that used it (0 = still unused).</summary>
        [JsonProperty("u", DefaultValueHandling = DefaultValueHandling.Ignore)] public int UsedInCase { get; set; }
    }
}
