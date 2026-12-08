# Generates Statecraft/docs/FEATURES.pt-BR.md and FEATURES.en.md.
# Tables (settings, projects, events) come straight from Module/ModuleData/*.xml; prose is written per language.
import sys, re, xml.etree.ElementTree as ET
root = sys.argv[1]
md = root + '/Module/ModuleData/'
strip = lambda s: re.sub(r'^\{=[^}]*\}', '', s or '')

S = ET.parse(md + 'statecraft_settings.xml').getroot()
P = ET.parse(md + 'village_projects.xml').getroot()
E = ET.parse(md + 'village_events.xml').getroot()

# ───────────── English texts for settings (name, description) ─────────────
EN = {
'General.Enabled': ('Enable mod', 'Turns all of the mod\'s gameplay on/off. When off, existing investments are frozen (nothing is lost).'),
'General.Mode': ('Lord decision mode', 'Offline: local rules only, no network. AI: uses the external provider (group 7), falling back to the rules if it fails. *External AI is not implemented yet (step 5): today the rules are always used.*'),
'General.CostCurrency': ('Cost currency', 'Gold: everything in gold. Influence: everything in influence. Both: gold + influence (converted from gold when the project has no influence cost of its own).'),
'General.InfluencePerThousandGold': ('Influence per 1000 gold', 'Conversion rate used when the currency requires influence and the project only has a gold cost (and vice versa).'),
'General.CostMultiplier': ('Global cost multiplier', 'Multiplies the cost of every project.'),
'General.GainMultiplier': ('Global gain multiplier', 'Multiplies the BENEFICIAL effects of projects (upkeep and risks are not affected). Applies to projects started after the change.'),
'General.DaysPerYear': ('Days per year', 'How many campaign days make one year for the mod (Bannerlord default: 84 = 4 seasons of 21 days). Every duration, yearly gain, chance and interval is written for an 84-day year and converted by this ratio, keeping the same fraction of the year. Projects already started keep the dates computed when they started.'),
'General.DelayMultiplier': ('Global delay multiplier', 'Multiplies construction days and return delays (after the days-per-year conversion).'),
'General.ShowNotifications': ('Show notifications', 'Corner messages for events and income of your villages.'),
'General.DebugLog': ('Debug log', 'Forces Debug level in Statecraft.log (overrides the Extensibility group\'s level).'),
'Prosperity.HearthMin': ('Minimum Hearth', 'The mod never lowers a village\'s Hearth below this value.'),
'Prosperity.HearthMax': ('Maximum Hearth', 'The mod never raises a village\'s Hearth above this value (the game\'s natural growth is not capped).'),
'Prosperity.TownBonusEnabled': ('Direct bonus to town/castle', 'Besides the natural effect of Hearth, adds directly to the Prosperity of the settlement the village is bound to.'),
'Prosperity.TownBonusFactor': ('Town bonus factor', 'Fraction of each Hearth change also applied to the bound town/castle\'s Prosperity.'),
'Prosperity.HealthRecoveryPerDay': ('Health recovery per day', 'Health points (0-100) a village recovers per day after risks and catastrophes.'),
'Prosperity.LowHealthHearthPenalty': ('Low health penalty', 'Hearth lost per day at health 0; proportional to the missing health (health 50 = half).'),
'Welfare.Enabled': ('Enable welfare', 'Well cared-for villages produce more, grow more and are more loyal; neglected villages, the opposite.'),
'Welfare.Neutral': ('Neutral index', 'Welfare with no effect. Above it there are bonuses; below it, penalties.'),
'Welfare.WeightHealth': ('Weight: health', 'Weight of the village\'s health (diseases, disasters) in the index.'),
'Welfare.WeightSecurity': ('Weight: security', 'Weight of the effective security (town + palisade, militia...) in the index.'),
'Welfare.WeightFood': ('Weight: food', 'Weight of the bound town\'s food stocks in the index.'),
'Welfare.WeightInfrastructure': ('Weight: infrastructure', 'Weight of the projects operating in the village in the index.'),
'Welfare.WeightTrauma': ('Weight: recent trauma', 'Weight of recent raids and catastrophes in the index.'),
'Welfare.FoodGoodStock': ('Plentiful food', 'Bound town food stock that counts as 100 in the food factor.'),
'Welfare.DefaultProjectPoints': ('Points per project (default)', 'Infrastructure points of an operating project with no welfare value of its own in the XML.'),
'Welfare.TraumaDays': ('Trauma duration (days)', 'Days (84-day year) until a raid or catastrophe stops weighing on welfare.'),
'Welfare.DisasterTraumaFactor': ('Catastrophe vs. raid weight', 'How much a catastrophe traumatizes compared to a raid (1 = the same).'),
'Welfare.ProductionEnabled': ('Affect production (Harmony)', 'Welfare changes the village\'s goods and food production. Requires Bannerlord.Harmony; without it, only this effect is off.'),
'Welfare.MaxProductionBonus': ('Max production bonus', 'Extra production at welfare 100.'),
'Welfare.MaxProductionPenalty': ('Max production penalty', 'Production lost at welfare 0.'),
'Welfare.MaxHearthBonus': ('Max growth bonus', 'Extra Hearth, as a fraction of the game\'s natural daily change, at welfare 100.'),
'Welfare.MaxHearthPenalty': ('Max growth penalty', 'Hearth lost, as a fraction of the game\'s natural daily change, at welfare 0.'),
'Welfare.LoyaltyPerWeekAtMax': ('Loyalty per week (max)', 'Loyalty of the bound town per week at welfare 100 (negative below neutral).'),
'Welfare.RelationIntervalDays': ('Relation interval (days)', 'Every how many days (84-day year) the village notables adjust their relation with the owner. 0 = off.'),
'Welfare.RelationChange': ('Relation change', 'Relation points gained/lost by the notables each interval.'),
'Welfare.RelationHigh': ('Welfare to gain relation', 'From this index up, notables like the owner more.'),
'Welfare.RelationLow': ('Welfare to lose relation', 'Up to this index, notables start to resent the owner.'),
'Return.DelayDays': ('Base delay (days)', 'Days (84-day year) after construction before the gold return starts. Added to the project\'s own delay. Default: 1 week.'),
'Return.DecayPerYear': ('Return decay per year', 'How much a project\'s income drops each year (0.3 = -30%/year). With the default, income projects pay for themselves in ~1.7 to 2.3 years and return ~2 to 2.8x their cost over their life. 0 = constant income.'),
'Return.Frequency': ('Payment frequency', 'Daily: weekly amount divided by 7, every day. Weekly: full amount once a week.'),
'Return.MinPayout': ('Minimum payout', 'When the (weekly) payment falls below this, the project\'s return ends.'),
'Return.Recipient': ('Who receives the return', 'Owner: the clan that owns the village at payment time. Investor: the clan that paid for the project.'),
'Risk.AffectAllVillages': ('Risks in all villages', 'When off, risks only hit villages that have had some project.'),
'Risk.Cold.Enabled': ('Enabled', 'Cold reduces Hearth in the seasons checked below.'),
'Risk.Cold.DailyChance': ('Daily chance', 'Base chance, per village, per day.'),
'Risk.Cold.Severity': ('Severity', 'Base Hearth loss per occurrence.'),
'Risk.Cold.Intensity': ('Intensity', 'Multiplies chance and severity.'),
'Risk.Cold.CooldownDays': ('Minimum interval (days)', 'Minimum days between two occurrences in the same village.'),
'Risk.Cold.Season.Spring': ('Spring', 'Cold can happen in this season.'),
'Risk.Cold.Season.Summer': ('Summer', 'Cold can happen in this season.'),
'Risk.Cold.Season.Autumn': ('Autumn', 'Cold can happen in this season.'),
'Risk.Cold.Season.Winter': ('Winter', 'Cold can happen in this season.'),
'Risk.Bandits.Enabled': ('Enabled', 'Bandit attacks reduce Hearth and health.'),
'Risk.Bandits.DailyChance': ('Daily chance', 'Base chance, per village, per day.'),
'Risk.Bandits.Severity': ('Severity', 'Base Hearth loss per occurrence.'),
'Risk.Bandits.Intensity': ('Intensity', 'Multiplies chance and severity.'),
'Risk.Bandits.CooldownDays': ('Minimum interval (days)', 'Minimum days between two occurrences in the same village.'),
'Risk.Bandits.SecurityThreshold': ('Security threshold', 'Below this effective security the risk grows proportionally; above it, it drops.'),
'Risk.Bandits.NearbyRadius': ('Nearby parties radius', 'Map distance within which bandit parties count as nearby.'),
'Risk.Bandits.ChancePerParty': ('Extra chance per party', 'Added to the daily chance for each nearby bandit party.'),
'Risk.Bandits.MinSecurityFactor': ('Min security factor', 'With high security the risk is multiplied by at least this value.'),
'Risk.Bandits.MaxSecurityFactor': ('Max security factor', 'With low security the risk is multiplied by at most this value.'),
'Risk.Disaster.Enabled': ('Enabled', 'Floods, droughts, fires, diseases and storms. Rare.'),
'Risk.Disaster.DailyChance': ('Daily chance', 'Base chance of SOME catastrophe per village/day; the type is drawn by the weights (Projects and events screen).'),
'Risk.Disaster.Severity': ('Severity', 'Base Hearth loss per occurrence.'),
'Risk.Disaster.Intensity': ('Intensity', 'Multiplies chance and severity.'),
'Risk.Disaster.CooldownDays': ('Minimum interval (days)', 'Minimum days between two occurrences in the same village.'),
'LordAi.Enabled': ('NPC lords invest', 'When off, only the player invests.'),
'LordAi.MinGoldReserve': ('Minimum gold reserve', 'A clan never invests if its leader\'s gold would fall below this.'),
'LordAi.MaxWeeklySpendFraction': ('Max weekly spend', 'Fraction of the gold ABOVE the reserve a clan may spend per week.'),
'LordAi.DecisionIntervalDays': ('Decision interval (days)', 'Every how many days lords re-evaluate investments.'),
'LordAi.MaxProjectsPerDecision': ('Projects per decision', 'Maximum projects a clan starts in each decision.'),
'LordAi.MinInfluenceReserve': ('Minimum influence reserve', 'A clan never spends influence if it would fall below this.'),
'LordAi.MinScore': ('Minimum score to invest', 'Projects scoring below this are ignored. Base weight ~1; a met condition doubles it. Higher = pickier lords.'),
'LordAi.ConditionBonus': ('Condition bonus', 'When the village matches the project\'s condition (e.g. low security → palisade), the score is multiplied by 1 + this value.'),
'LordAi.TraitInfluence': ('Trait influence', 'How much each trait level (-2 to +2) changes the score of projects with the tags that trait prefers.'),
'LordAi.TargetPaybackYears': ('Desired payback (years)', 'Payback time a "neutral" lord accepts. Income projects that pay back faster score higher; slower, lower. Traits change this target (below).'),
'LordAi.PaybackHardLimit': ('Payback limit (x target)', 'A lord never invests in an income project that takes longer than (lord\'s target × this value) to pay back, nor in one that never does.'),
'LordAi.ReturnWeight': ('Financial return weight', 'Importance of payback time in the score of income projects. 0 = ignored.'),
'LordAi.Randomness': ('Randomness', 'Random score variation (0.2 = ±20%), so lords don\'t all decide the same.'),
'LordAi.IncludeMinorFactions': ('Minor factions invest', 'Lets minor-faction clans (mercenaries etc.) that own villages invest too.'),
'LordAi.NotifyPlayerKingdom': ('Notify kingdom investments', 'Shows a message when a clan of your kingdom starts a project.'),
'LordAi.TraitWeight.Calculating': ('Calculating', 'Calculating lords prefer return per cost (income).'),
'LordAi.TraitWeight.Generosity': ('Generosity', 'Generous lords prefer Hearth, food and loyalty.'),
'LordAi.TraitWeight.Valor': ('Valor', 'Valorous lords prefer defense and militia.'),
'LordAi.TraitWeight.Mercy': ('Mercy', 'Merciful lords prefer health and climate.'),
'LordAi.TraitWeight.Honor': ('Honor', 'Honorable lords prefer loyalty and long-term projects.'),
}
for t in ('Calculating', 'Generosity', 'Valor', 'Mercy', 'Honor'):
    EN['LordAi.TraitPayback.' + t] = (t, 'Years added to the desired payback per trait level (-2 to +2). Negative = wants to recover faster; positive = willing to wait longer.')
    EN['LordAi.TraitTags.' + t] = (t, 'Project tags (comma-separated) this trait favors. Tags: income, trade, growth, food, climate, defense, military, loyalty, health, long_term, prestige.')
EN.update({
'Projects.MaxActivePerVillage': ('Active projects per village', 'Maximum projects under construction/operating at the same time in one village.'),
'Projects.AllowForeignVillages': ('Invest in other clans\' villages', 'Allows investing in villages that are not your clan\'s (the return follows "Who receives the return").'),
'Projects.PauseWhenRaided': ('Pause effects in raided village', 'While the village is being raided or recovering from it, the projects\' daily effects stop.'),
'Projects.UnpaidUpkeepSuspends': ('Unpaid upkeep suspends', 'If the payer lacks gold/influence for upkeep, the project\'s benefits stop until it is paid.'),
'Projects.HistoryPerVillage': ('History per village', 'How many finished/cancelled projects are kept per village in the save.'),
'Ai.Enabled': ('Enable external AI', 'Turns on the connection to the provider (needs a key). Each AI feature (clan profiles, etc.) has its own switch; AI-driven lord decisions also need "External AI" mode (group 1), *not implemented yet (step 5)*.'),
'Ai.Provider': ('Provider', 'AI provider.'),
'Ai.BaseUrl': ('Base URL', 'OpenAI-compatible API address.'),
'Ai.Model': ('Model', 'Model identifier at the provider.'),
'Ai.ApiKey': ('API key', 'Never written to the log. **Stored in plain text** by MCM (see "Security").'),
'Ai.TimeoutSeconds': ('Timeout (s)', 'Maximum time of a call before falling back to the rules.'),
'Ai.BatchSize': ('Batch size', 'How many clans go in a single call.'),
'Ai.CacheEnabled': ('Use cache', 'Reuses answers for similar states.'),
'Ai.CacheTtlDays': ('Cache lifetime (game days)', '0 = no cache.'),
'Ai.FrequencyDays': ('Frequency (days)', 'Every how many game days the batch call is made.'),
'Ai.UseNarrative': ('Use narrative', 'Asks the AI for narrative texts for events and reports.'),
'Ai.AutoFallback': ('Automatic fallback', 'If the AI fails, uses the rules silently (log only).'),
'Ui.ShowCost': ('Show cost', 'Column in the project list.'),
'Ui.ShowGain': ('Show gain', 'Column in the project list.'),
'Ui.ShowAiRule': ('Show AI rule', 'Column in the project list.'),
'Ui.ShowPositive': ('Show positive bonuses', 'Column in the project list.'),
'Ui.ShowNegative': ('Show negative bonuses', 'Column in the project list.'),
'Ui.SortBy': ('Sort by', 'Order of the project list.'),
'Ui.SortDescending': ('Descending order', 'Reverses the sorting.'),
'Ui.MaxRows': ('Max list size', 'Rows shown on the projects screen.'),
'Ext.AllowThirdPartyProjects': ('Allow third-party projects', 'Projects from other mods (C# or village_projects.xml). MCM entries refresh when a campaign loads.'),
'Ext.AllowThirdPartyEvents': ('Allow third-party events', 'Events from other mods. MCM entries refresh when a campaign loads.'),
'Ext.StrictValidation': ('Strict validation', 'On: any warning rejects the project/event. Off: only errors reject.'),
'Ext.LogLevel': ('Log level', 'Detail of Documents\\Mount and Blade II Bannerlord\\Configs\\Statecraft\\Statecraft.log.'),
'ChatAi.Enabled': ('Tell ChatAi NPCs', 'If ChatAi is installed, the lords and notables involved learn about the village\'s investments and events (shown in their recent events; requires World Events on in ChatAi).'),
'ChatAi.NotifyLordInvestments': ('Include lords\' investments', 'Also report investments made by the lord AI, not only yours.'),
'ChatAi.NotifyCompletion': ('Report finished works', 'Report when a project is ready.'),
'ChatAi.NotifyVillageEvents': ('Report village events', 'Tell the owner and notables about cold, bandits, catastrophes and good harvests.'),
'ChatAi.IncludeNotables': ('Include village notables', 'Besides the investor and the owner, the village notables (headman etc.) also learn about it.'),
'ChatAi.PublicNewsMinCost': ('Cost to become public news', 'Investments from this value up become a rumor every NPC hears. 0 = never.'),
'ChatAi.Dossier': ('Village dossier on NPCs', 'Once a day, each owning lord, notable, benefactor or wrongdoer gets in their ChatAi sheet a summary of the villages that concern them. Only NPCs you have already talked to. Turning it off removes the summary.'),
'ChatAi.DossierMaxVillages': ('Villages per dossier', 'Maximum villages detailed in a lord\'s summary (those with the most recent happenings first).'),
'ChatAi.DossierMaxRelations': ('Memories from other villages', 'Maximum lines about how other villages see the NPC (benefactor or wrongdoer).'),
'ChatAi.DossierMaxChars': ('Max dossier size', 'Maximum characters (goes into every prompt of the NPC: more text = more cost).'),
'ChatAi.Deals': ('Chat deals (experimental)', 'A lord convinced in a ChatAi conversation can fund a project in one of his villages. Requires ChatAi\'s Planning Step on. The AI only suggests: the mod checks owner, gold, limits and (optionally) the lord\'s traits.'),
'ChatAi.DealsConfirm': ('Confirm deals', 'Asks before executing a deal detected in the conversation (protects against AI misreads).'),
'ChatAi.DealsRespectTraits': ('Deals respect traits', 'Refuses projects the lord would find too slow to pay back (same rule as the lord AI).'),
'ChatAi.DealsMaxOptions': ('Options in the lord\'s sheet', 'How many possible projects (with cost and payback) the lord\'s sheet lists so he can negotiate.'),
'ChatAi.DealsCooldownDays': ('Interval between deals (days)', 'Days (84-day reference year) before the same lord accepts another deal. 0 = no limit.'),
'ChatAi.DealsScanIntervalHours': ('Check deals every (hours)', 'Every how many game hours the mod reads ChatAi\'s new conversations.'),
'Ai.MaxCallsPerDay': ('Max calls per day', 'AI call limit per game day, across all features. 0 = no limit.'),
'Ai.MaxParallelRequests': ('Parallel calls', 'How many calls may be in flight at the same time.'),
'Ai.UseCustomPrompts': ('Use custom prompts', 'Uses the files in Configs/Statecraft/prompts when they exist (console: statecraft.ai prompts export). Otherwise, the mod defaults.'),
'Ai.LogTraffic': ('Log AI conversations', 'Writes full prompts and answers to Configs/Statecraft/ai_traffic.log, for tuning prompts. The key is never written.'),
'Ai.JsonMode': ('JSON mode', 'Asks the provider for JSON-only answers (response_format). Fewer unreadable answers, but not every model accepts it: if calls start failing with HTTP 400, turn it off.'),
'AiProfiles.Enabled': ('Generate clan profiles', 'Political profile of each clan (greed, mercy, honor, loyalty to the ruler, daring, allies and enemies), used by kingdom votes. Without AI it is computed from traits.'),
'AiProfiles.UseAi': ('Use the external AI', 'Asks the AI for the profile (needs the external AI on, with a key). Off or no AI: rules profile.'),
'AiProfiles.AiOnlyPlayerKingdom': ('AI only in the player kingdom', 'Full profile (all members, AI) only for clans of the player kingdom. The others get a rules profile, with no tokens spent. If the player joins another kingdom, profiles are remade.'),
'AiProfiles.OthersLeaderOnly': ('Other kingdoms: leader only', 'For clans outside the full profile, only the leader personality counts.'),
'AiProfiles.IntervalDays': ('Interval (days)', 'Every how many days (84-day year) a clan profile is remade.'),
'AiProfiles.RegenerateOnLeaderChange': ('Remake on new leader', 'When the clan leader changes, the profile is remade without waiting for the interval.'),
'AiProfiles.LeaderWeight': ('Leader weight', 'Weight of the leader in the clan blend.'),
'AiProfiles.MemberWeight': ('Member weight', 'Weight of each other adult member. 0 = only the leader counts.'),
'AiProfiles.MaxMembers': ('Members per clan', 'How many members (leader first, then the oldest) enter the profile.'),
'AiProfiles.BioMaxChars': ('Biography length', "Characters of each member's biography sent to the AI. 0 = traits only."),
'AiProfiles.UseChatAiBio': ('ChatAi biography', 'Uses the biography generated by ChatAi (biography.txt, read-only) when there is one.'),
'AiProfiles.UseEncyclopedia': ('Encyclopedia text', 'Without a ChatAi biography, uses the game encyclopedia text.'),
'AiProfiles.HistoryEntries': ('Recent deeds', 'How many recent village records (investments, raids, unpaid upkeep) of the clan enter the profile.'),
'AiProfiles.RelationCandidates': ('Clans for allies/enemies', 'How many clans of the kingdom (strongest relations, for or against) the AI considers for allies and enemies.'),
'AiProfiles.RelationThreshold': ('Relation for ally/enemy', 'Without AI: relation from which a clan is an ally (or, negative, an enemy). Also the scale of loyalty to the ruler.'),
'AiProfiles.IncludeMinorFactions': ('Include minor factions', 'Also profiles minor factions without a kingdom.'),
'AiProfiles.RequestsPerDay': ('Calls per day', 'Maximum profile batches asked of the AI per game day (the general AI limit also applies).'),
'AiProfiles.Model': ('Model', 'Model for profiles only. Empty = the external AI model.'),
'AiProfiles.Temperature': ('Temperature', 'Creativity of the answer. Low = closer to the traits.'),
'AiProfiles.MaxTokens': ('Answer tokens', 'Maximum tokens of the answer for one batch.'),
'AiProfiles.SummaryMaxWords': ('Summary words', 'Requested length of each clan summary.'),
'AiProfiles.SummaryMaxChars': ('Summary limit', 'Characters kept from the summary (the rest is cut).'),
'AiProfiles.Language': ('Language', 'Language of the summary and values. English uses fewer tokens.'),
'Court.Enabled': ('Court active', 'Kingdom court sessions (trials). Only works with the external AI connected.'),
'Court.JurySize': ('Houses in the jury', "How many houses the ruler draws to give their opinion (not counting accuser, defendant and the ruler's clan)."),
'Court.AutoScope': ('AI lords accusations', 'Where AI lords open trials by themselves. Each kingdom holds a session every interval; there is a case only if the rules find a strong motive (no motive, no AI call). Kingdoms without the player resolve by themselves.'),
'Court.SessionIntervalDays': ('Session interval (days)', 'Every how many days (84-day year) the court of each kingdom meets. At most one case per session.'),
'Court.MinMotive': ('Minimum motive', 'Minimum strength of a grievance for a lord to accuse. Sum of the facts (execution, lost fief, rebellion, misrule, raid, unpaid upkeep, rumor), adjusted by the accuser role, traits and relation. Higher = fewer trials.'),
'Court.MotiveUnpaid': ('Weight: unpaid upkeep', 'How much each recent unpaid-upkeep record adds to the motive against the clan.'),
'Court.MotiveRaid': ('Weight: raid on own kingdom', 'How much each recent raid on a village of its own kingdom adds to the motive against the clan.'),
'Court.FactDays': ('Grievance memory (days)', 'For how many days (84-day year) a fact (execution, lost fief, rebellion, rumor) can still become an accusation.'),
'Court.GrudgeOnly': ('Grudge is enough', 'On: a bad relation alone is a motive (old behavior). Off: a fact is needed; relation only raises or lowers the will to accuse.'),
'Court.RelationFactor': ('Relation weight', 'How much relation changes the motive: relation -50 or worse multiplies by (1 + this value); +50 or better by (1 - this value).'),
'Court.TraitWeight': ('Trait weight', 'Each level of the trait tied to the fact (mercy for executions, honor for rebellions and rumors...) multiplies the accuser motive by (1 + this value).'),
'Court.RoleVictim': ('Role: victim', 'Multiplier when the accuser is the offended house (raided village, executed member of its own house).'),
'Court.RoleKin': ('Role: kin', 'Multiplier when the accuser is a relative of the victim (parent, spouse, child, sibling) in another house.'),
'Court.RoleRuler': ('Role: ruler', 'Multiplier when the accuser is the ruler (offenses against the realm: lost fief, rebellion, misrule).'),
'Court.RoleThird': ('Role: third party', 'Multiplier when the accuser is a house with no link to the fact, moved by its traits.'),
'Court.MotiveExecution': ('Weight: execution', 'Base motive when a lord executes someone.'),
'Court.MotiveFiefLost': ('Weight: lost fief', 'Base motive when a lord loses a town or castle to a siege.'),
'Court.MotiveRebellion': ('Weight: rebellion', 'Base motive when a fief rebels against its lord.'),
'Court.MotiveMisrule': ('Weight: misrule', 'Base motive when a fief spends many days with low loyalty or security, or without food.'),
'Court.MotiveRumor': ('Weight: rumor', 'Base motive of a ChatAi tavern rumor that names the lord. Alone it rarely suffices; it becomes evidence quoted in the charge.'),
'Court.MotiveHoard': ('Weight: fief hoarding', 'Base motive against a lord with many fiefs, for houses with none.'),
'Court.MisruleLoyalty': ('Misrule: loyalty', 'Below this loyalty the day counts as misrule.'),
'Court.MisruleSecurity': ('Misrule: security', 'Below this security the day counts as misrule. Empty food stocks also count (outside sieges).'),
'Court.MisruleDays': ('Misrule: days in a row', 'How many days in a row (84-day year) of misrule become a grievance.'),
'Court.HoardMinFiefs': ('Hoarding: minimum fiefs', 'From how many fiefs a clan is seen as a hoarder.'),
'Court.WorldEvents': ('Read ChatAi world events', 'Reads ChatAi world_events.json (read only, no AI) for tavern rumors.'),
'Court.RumorCount': ('Rumors read', 'How many of the latest ChatAi rumors are considered. 0 = none.'),
'Court.RumorMaxPerCase': ('Rumors per case', 'At most how many rumors add to the motive of one case.'),
'Court.PlayerCanBeAccused': ('Player can be accused', 'AI lords may accuse you. You write your defense on the court screen.'),
'Court.PlayerMaxChars': ('Your speech length', 'Maximum characters of each of your speeches in the court.'),
'Court.ViewHotkey': ('Court key', 'On the map: opens the case you take part in, or the latest trial of your kingdom, to read. Also: statecraft.court view.'),
'Court.ViewHotkeyCtrl': ('Require Ctrl', 'The court key only works with Ctrl held.'),
'Court.ExcludePlayerFromJury': ('Player out of the jury', 'The player clan is never drawn for the jury. Off: when drawn, you speak last in the jury, on the court screen (the AI never votes for you).'),
'Court.AccuseInfluenceCost': ('Influence to accuse', 'Cost paid by the accuser clan to open the case.'),
'Court.OverruleInfluenceCost': ('Influence to overrule the jury', 'Cost paid by the ruler to give a verdict different from the jury. Without enough influence, the jury decides.'),
'Court.ImmunityDays': ('Immunity after a trial (days)', 'Days (84-day year) during which the defendant cannot be tried again.'),
'Court.FineDestination': ('Fine destination', "Where fine gold goes. Default: split equally among all houses of the kingdom (except the defendant's). 'AI choice' lets the ruler decide in the trial."),
'Court.AllowCompensation': ('Compensation to one house', "With the 'All houses' destination: in rare cases of a personal offense against one house (adultery, harm to a relative, robbing the clan), the ruler may give the whole fine to the injured house, stating why."),
'Court.FineMax': ('Maximum fine', 'Absolute cap of a fine. It also never exceeds what the clan can pay without touching the reserve.'),
'Court.LordReserve': ('Reserve of each lord', 'Gold each lord always keeps: fines and contributions only come out of what is above it.'),
'Court.MaxSpareFraction': ('Max share of the surplus', 'Of the gold above the reserve, how much can be taken at once.'),
'Court.KingdomButton': ('Kingdom screen button', 'Shows the "Kingdom court" button on the kingdom screen (K key): accuse a lord, make a petition or read the last case.'),
'Court.ButtonMarginLeft': ('Button: distance from the left', 'Position of the "Kingdom court" button on the kingdom screen, in pixels from the bottom-left corner.'),
'Court.ButtonMarginBottom': ('Button: distance from the bottom', 'Vertical position of the "Kingdom court" button, in pixels from the bottom.'),
'Court.PetitionEnabled': ('Support petitions', 'Lords (and the player) can ask the court for gold for a village or project. If approved, the houses of the kingdom contribute in equal shares, never close to bankruptcy.'),
'Court.PetitionInfluenceCost': ('Petition influence cost', 'Influence the petitioner pays to bring the petition to court (refunded if the case is archived).'),
'Court.PetitionMin': ('Minimum petition', 'Smallest amount that can be asked.'),
'Court.PetitionMax': ('Maximum petition', 'Largest amount that can be asked (and granted).'),
'Court.PetitionCooldownDays': ('Days between petitions', 'Days (84-day year) until the same clan can ask again, approved or not.'),
'Court.PetitionPlayerPays': ('Your clan contributes', "When another clan's petition is approved, your clan pays its share too (with a notice). Off: your clan is left out of the split."),
'Court.PetitionSpendDays': ('Deadline to spend (days)', 'Days (84-day year) for the petitioner to spend the gold on works in the village. AI lords try to start the work at once.'),
'Court.EmbezzleTolerance': ('Embezzlement tolerance', 'Share of the granted gold that may be left unspent without counting as embezzlement. E.g. 0.2 = spend at least 80%. Asking more than the work costs and pocketing the rest counts as embezzlement.'),
'Court.EmbezzleDetectChance': ('Chance to detect embezzlement', 'At the deadline, chance that someone notices the embezzlement. If detected, the house that paid the most opens an embezzlement trial (the player can be the defendant too).'),
'Court.AutoPetitions': ('AI lords petitions', 'At automatic sessions, AI lords without gold for a work they want may petition the court.'),
'Court.PetitionChance': ('Petition chance per session', 'At each automatic session, chance that the agenda is a petition (if some lord has one) instead of an accusation.'),
'Court.PetitionGreedMarkup': ('Greedy markup', 'Greedy or devious lords (clan profile) ask up to this share above what the work costs.'),
'Court.RelationPenaltyMax': ('Maximum relation penalty', 'Largest relation loss between the defendant and the ruler.'),
'Court.RenownPenaltyMax': ('Maximum renown penalty', 'Largest renown loss of the defendant clan (the clan tier does not drop).'),
'Court.FiefPenalty': ('Penalty: lose a fief', "For grave faults in governing a fief (neglect, starving people). If convicted, the fief goes to the game's own vote on who receives it; the defendant's clan is left out."),
'Court.FiefPenaltyKeepLast': ('Protect the last fief', 'A clan with a single fief cannot lose it through the court.'),
'Court.ExpelMode': ('Penalty: expulsion from the kingdom', "For treason or very grave faults. Vote: the conviction opens the game's own expulsion vote, and the clan leaves if it passes. Direct: the court expels at once."),
'Court.ConvictRelation': ('Defendant-accuser relation on conviction', 'Relation change between defendant and accuser on conviction.'),
'Court.AcquitRelation': ('Defendant-accuser relation on acquittal', 'Relation change between defendant and accuser on acquittal.'),
'Court.JurorVoteRelation': ('Relation from the vote (defendant/petitioner)', 'Whoever defends the defendant (acquit) gains this relation with him, and whoever asks for conviction loses it. In petitions, supporters gain it with the petitioner. Your own vote counts too.'),
'Court.JurorVoteRelationAccuser': ('Relation from the vote (accuser)', 'Whoever votes with the accuser gains this relation with him, and whoever votes against loses it. In petitions, those who reject lose it with the petitioner.'),
'Court.SpeechRelationMax': ('Relation from words (max)', 'The AI points out speeches that offend or please someone (a jab at the ruler, praise for the defendant). Each effect changes the relation between the two by at most this much. 0 = off.'),
'Court.MaxStoredCases': ('Stored cases', 'How many trials stay in the save for reading (statecraft.court).'),
'Court.NotifyChatAi': ('Tell ChatAi', 'Sends the outcome as a World Event to the participants (needs the ChatAi integration).'),
'Court.PublicNews': ('Public news in ChatAi', "The outcome becomes news every ChatAi NPC knows (ChatAi puts the 5 most recent public news in each NPC's prompt). Participants get the event either way."),
'Court.ShowResult': ('Result window', 'When the court decides, shows a window with the verdict and the penalty, with a button to read the session. Cases you take part in always show (except with Off). It appears when the map is free.'),
'Court.HistoryEntries': ('Deeds in the dossier', 'How many recent village records of the defendant clan go to the AI as facts.'),
'Court.BioMaxChars': ('Biography in the dossier', 'Characters of the defendant and accuser biography (ChatAi or encyclopedia). 0 = traits only.'),
'Court.SpeechMaxWords': ('Words per speech', 'Length of each speech in the session.'),
'Court.Language': ('Speech language', 'Language the AI writes the session in.'),
'Court.Model': ('Model', 'Model for the court only. Empty = the external AI model.'),
'Court.Temperature': ('Temperature', 'Creativity of the speeches.'),
'Court.MaxTokens': ('Answer tokens', 'Maximum tokens of the answer for one session.'),
'Dossier.MaxEntries': ('Entries per village', 'How many happenings (investments, raids, unpaid upkeep, events) each village keeps; the oldest are forgotten.'),
'Dev.PanelEnabled': ('Development panel', 'Side panel (WebView2) with the mod\'s logs and activity. Requires Microsoft Edge WebView2 Runtime (ships with Windows 10/11). Does not work in exclusive fullscreen: use windowed or borderless.'),
'Dev.PanelHotkey': ('Panel key', 'Opens and closes the panel. Also: console command statecraft.panel.'),
'Dev.PanelHotkeyCtrl': ('Require Ctrl', 'The panel key only works with Ctrl held (avoids conflicts with game and mod shortcuts).'),
'Dev.PanelWidthPercent': ('Panel width (%)', 'Panel width as a percentage of the game window; it sticks to the right edge.'),
'Dev.LogBufferSize': ('Log lines in panel', 'How many recent lines the panel keeps in memory (includes Debug, even if the log file is at Info).'),
'Dev.RefreshMs': ('Refresh (ms)', 'How often the panel fetches new lines and activity.'),
})
GROUP_EN = {'General': '1. General', 'Prosperity': '2. Prosperity', 'Welfare': '2.1 Welfare', 'Return': '3. Investment return',
            'Risks': '4. Risks', 'Cold': 'Cold', 'Bandits': 'Bandits', 'Disaster': 'Natural catastrophes', 'LordAi': '5. Lord AI',
            'Traits': 'Trait weights', 'TraitPayback': 'Payback patience per trait', 'TraitTags': 'Preferred tags per trait',
            'Projects': '6. Projects', 'Ai': '7. External AI', 'AiProfiles': '7.1 AI - Clan profiles', 'Court': '7.2 AI - Court', 'Ui': '8. Interface', 'Ext': '9. Extensibility',
            'ChatAi': '9.1 ChatAi integration', 'Dossier': '9.2 Village history', 'Dev': '10. Development'}
OPT_EN = {'Offline': 'Offline (rules)', 'Ai': 'External AI', 'Gold': 'Gold', 'Influence': 'Influence', 'Both': 'Both', 'Daily': 'Daily',
          'Weekly': 'Weekly', 'Owner': 'Village owner', 'Investor': 'Investor', 'NanoGPT': 'NanoGPT', 'Houses': 'All houses', 'Ruler': 'Ruler', 'Victim': 'Accuser (compensation)', 'AiChoice': 'AI choice', 'All': 'All trials', 'Convictions': 'Convictions only', 'Off': 'Off', 'Vote': 'Kingdom vote', 'Direct': 'Direct (court decision)', 'PlayerKingdom': 'Player kingdom only', 'Name': 'Name', 'Cost': 'Cost', 'Gain': 'Gain',
          'Debug': 'Debug', 'Info': 'Info', 'Warning': 'Warning', 'Error': 'Error', 'None': 'None', 'F9': 'F9', 'F10': 'F10', 'F11': 'F11', 'F12': 'F12'}

missing = [s.get('id') for s in S.iter('Setting') if s.get('id') not in EN]
assert not missing, missing

def fmt_default(s, en):
    d = s.get('default') or ''
    if s.get('type') == 'bool':
        return ('on' if d == 'true' else 'off') if en else ('ligado' if d == 'true' else 'desligado')
    if s.get('type') == 'option':
        opts = [(o.get('value') or o.get('id'), strip(o.get('name') or o.text)) for o in s]
        lab = dict(opts).get(d, d)
        return OPT_EN.get(d, d) if en else lab
    if s.get('type') == 'string':
        return f'`{d}`' if d else ('(empty)' if en else '(vazio)')
    if (s.get('format') or '').endswith('%'):
        try: return f'{float(d)*100:g}%'
        except ValueError: pass
    return d

def options_text(s, en):
    if s.get('type') != 'option': return ''
    opts = [(o.get('value') or o.get('id'), strip(o.get('name') or o.text)) for o in s]
    return ' ' + ('Options: ' if en else 'Opções: ') + ', '.join(OPT_EN.get(v, v) if en else n for v, n in opts) + '.'

def ptnum(t):
    # 6,000 -> 6.000 ; 0.5 -> 0,5 (only inside numbers)
    t = re.sub(r'(?<=\d),(?=\d{3}\b)', '#THOUSAND#', t)
    t = re.sub(r'(?<=\d)\.(?=\d)', ',', t)
    return t.replace('#THOUSAND#', '.')

def cell(t): return (t or '').replace('|', '\\|').replace('\n', ' ')

def settings_tables(en):
    out = []
    for g in S.iter('Group'):
        gid = g.get('id')
        out.append(f'\n#### {GROUP_EN.get(gid, gid) if en else strip(g.get("name"))}\n')
        out.append('| ID | ' + ('Name | Default | Range | Scope | Description' if en else 'Nome | Padrão | Faixa | Escopo | Descrição') + ' |')
        out.append('|---|---|---|---|---|---|')
        for s in g.findall('Setting'):
            sid = s.get('id')
            name, desc = EN[sid] if en else (strip(s.get('name')), strip(s.get('hint')))
            rng = f"{s.get('min')} – {s.get('max')}" if s.get('min') is not None else '—'
            scope = ('per save' if en else 'por save') if s.get('perSave') == 'true' else 'global'
            extra = ''
            if s.get('requiresRestart') == 'true': extra += ' ' + ('*(requires restart)*' if en else '*(exige reiniciar)*')
            dflt = fmt_default(s, en)
            if not en and s.get('type') in ('int', 'float'): dflt, rng = ptnum(dflt), ptnum(rng)
            out.append(f'| `{sid}` | {cell(name)} | {cell(dflt)} | {rng} | {scope} | {cell(desc + options_text(s, en) + extra)} |')
    return '\n'.join(out)

# ───────────── projects / events ─────────────
PROJ_EN = {'granary': 'Reinforced granary', 'mill': 'Mill', 'well_aqueduct': 'Well and aqueduct', 'firewood_heating': 'Firewood and heating',
           'palisade': 'Palisade', 'watchtower': 'Watchtower', 'militia': 'Local militia', 'weekly_market': 'Weekly market', 'paved_road': 'Paved road',
           'smithy': 'Smithy', 'pastures': 'Pastures and livestock', 'irrigation': 'Irrigation', 'chapel': 'Chapel', 'inn': 'Inn', 'healer': 'Healer',
           'dikes': 'Flood dikes', 'reforestation': 'Reforestation', 'mine': 'Local mine', 'river_port': 'Fishing port', 'festival': 'Annual festival'}
KIND = {  # kind: (en, pt)
 'GoldPerWeek': ('{a} gold/week', '{a} ouro/semana'), 'InfluencePerWeek': ('{a} influence/week', '{a} influência/semana'),
 'HearthPerWeek': ('{a} Hearth/week', '{a} Hearth/semana'), 'ProsperityPerWeek': ('{a} town prosperity/week', '{a} prosperidade da cidade/semana'),
 'LoyaltyPerWeek': ('{a} town loyalty/week', '{a} lealdade da cidade/semana'), 'FoodPerWeek': ('{a} town food/week', '{a} comida da cidade/semana'),
 'MilitiaPerWeek': ('{a} militia/week', '{a} milícia/semana'), 'SecurityFlat': ('{a} security', '{a} segurança'),
 'ColdMitigation': ('-{p} cold damage', '-{p} dano do frio'), 'BanditMitigation': ('-{p} bandit damage', '-{p} dano de bandidos'),
 'BanditAttraction': ('+{p} bandit chance/day', '+{p} chance de bandidos/dia'), 'DisasterMitigation': ('-{p} {tag} damage', '-{p} dano de {tag}'),
 'DisasterRisk': ('+{p} {tag} chance/day', '+{p} chance de {tag}/dia'), 'RenownOnComplete': ('{a} renown on completion', '{a} renome ao concluir'),
}
TAG_PT = {'drought': 'seca', 'flood': 'enchente', 'disease': 'doença', 'storm': 'tempestade', 'accident': 'acidente', 'fire': 'incêndio'}

def eff(e, en):
    k = e.get('kind')
    if k == 'Note':
        return None
    a = e.get('amount') or '0'
    try:
        af = float(a); sa = f'{af:+g}' if k not in ('SecurityFlat',) else f'{af:+g}'
    except ValueError:
        sa = a
    tag = e.get('tag') or ''
    p = f'{float(a)*100:g}%' if k in ('ColdMitigation', 'BanditMitigation', 'DisasterMitigation', 'BanditAttraction', 'DisasterRisk') else ''
    t = KIND[k][0 if en else 1].format(a=sa.lstrip('+') if k == 'BanditAttraction' or k == 'DisasterRisk' else sa, p=p, tag=tag if en else TAG_PT.get(tag, tag))
    extra = []
    if e.get('delayDays'): extra.append(('starts after ' if en else 'começa após ') + e.get('delayDays') + (' days' if en else ' dias'))
    if e.get('durationDays'): extra.append(('for ' if en else 'por ') + e.get('durationDays') + (' days' if en else ' dias'))
    return t + (f' ({", ".join(extra)})' if extra else '')

def projects_table(en):
    out = ['| ' + ('Project | Cost | Build | Main gain | Side bonuses | Drawbacks / upkeep | Welfare | Notes' if en else
                   'Projeto | Custo | Obra | Ganho principal | Bônus extras | Desvantagens / manutenção | Bem-estar | Observações') + ' |',
           '|---|---|---|---|---|---|---|---|']
    for p in P:
        if not isinstance(p.tag, str): continue
        short = p.get('id').split('.')[-1]
        name = PROJ_EN.get(short, short) if en else strip(p.get('name'))
        c = p.find('Cost')
        cost = f"{int(c.get('gold')):,}" + (f" + {c.get('influence')} inf" if c.get('influence') else '')
        gain = eff(p.find('Gain'), en) or '—'
        pos = '; '.join(x for x in (eff(e, en) for e in p.findall('Positive')) if x) or '—'
        neg = '; '.join(x for x in (eff(e, en) for e in p.findall('Negative')) if x)
        notes_neg = [strip(e.get('text')) for e in p.findall('Negative') if e.get('kind') == 'Note']
        notes = []
        if p.get('requiresTerrain'): notes.append('coastal villages only' if en else 'só vilas perto do mar')
        if p.get('repeatable') == 'true': notes.append((f"repeatable every {p.get('repeatCooldownDays')} days" if en else f"repetível a cada {p.get('repeatCooldownDays')} dias"))
        if notes_neg and not en: notes += notes_neg
        if notes_neg and en: notes.append({'Custo inicial alto': 'high upfront cost', 'Custo muito alto': 'very high cost', 'Retorno lento': 'slow return',
                                           'Gasto alto, retorno curto': 'costly, short-lived'}.get(notes_neg[0], notes_neg[0]))
        if not en: cost, gain, pos, neg = ptnum(cost), ptnum(gain), ptnum(pos), ptnum(neg)
        out.append(f"| **{name}** `{short}` | {cost} | {c.get('buildDays')}{'d' if en else 'd'} | {gain} | {pos} | {neg or '—'} | {p.get('welfare') or '—'} | {', '.join(notes) or '—'} |")
    return '\n'.join(out)

EV_EN = {'cold': 'Intense cold', 'bandits': 'Bandit attack', 'flood': 'Flood', 'drought': 'Drought', 'fire': 'Fire', 'disease': 'Disease',
         'storm': 'Storm', 'accident': 'Work accident', 'good_harvest': 'Good harvest'}
SEASON = {'spring': ('spring', 'primavera'), 'summer': ('summer', 'verão'), 'autumn': ('autumn', 'outono'), 'winter': ('winter', 'inverno')}
def events_table(en):
    out = ['| ' + ('Event | Type | Seasons | Health loss | Notes' if en else 'Evento | Tipo | Estações | Perda de saúde | Observações') + ' |', '|---|---|---|---|---|']
    for e in E:
        if not isinstance(e.tag, str): continue
        short = e.get('id').split('.')[-1]
        name = EV_EN.get(short, short) if en else strip(e.get('name'))
        h = e.get('handler')
        typ = {'cold': ('risk: cold', 'risco: frio'), 'bandits': ('risk: bandits', 'risco: bandidos'), 'disaster': ('catastrophe', 'catástrofe'),
               'generic': ('opportunity', 'oportunidade')}[h][0 if en else 1]
        seasons = e.get('seasons')
        se = ', '.join(SEASON[x][0 if en else 1] for x in seasons.split(',')) if seasons else ('per Risk settings' if h == 'cold' else ('any' if en else 'qualquer'))
        if h == 'cold' and not en: se = 'conforme config. de Riscos'
        params = {x.get('id'): x.get('default') for x in e.findall('Parameter')}
        hl = params.get('health_loss') or (('+' + params['health_delta']) if params.get('health_delta') else '—')
        notes = []
        if e.get('inBasePool') == 'false': notes.append('only via projects that add this risk (mine)' if en else 'só por projetos que adicionam o risco (mina)')
        if params.get('severity_mult') and params['severity_mult'] != '1': notes.append(('severity ×' if en else 'severidade ×') + params['severity_mult'])
        if h == 'generic': notes.append((f"+{params.get('hearth_delta')} Hearth, {float(params.get('daily_chance'))*100:g}%/day, cooldown {params.get('cooldown_days')} days") if en else
                                        (f"+{params.get('hearth_delta')} Hearth, {float(params.get('daily_chance'))*100:g}%/dia, intervalo {params.get('cooldown_days')} dias"))
        if not en: notes = [ptnum(n) for n in notes]
        out.append(f'| **{name}** `{short}` | {typ} | {se} | {hl} | {", ".join(notes) or "—"} |')
    return '\n'.join(out)

# ───────────── documents ─────────────
def build(lang):
    en = lang == 'en'
    tpl = open(sys.argv[2 if en else 3], encoding='utf-8').read()
    return (tpl.replace('{{PROJECTS}}', projects_table(en))
               .replace('{{EVENTS}}', events_table(en))
               .replace('{{SETTINGS}}', settings_tables(en)))

open(root + '/docs/FEATURES.en.md', 'w', encoding='utf-8', newline='\n').write(build('en'))
open(root + '/docs/FEATURES.pt-BR.md', 'w', encoding='utf-8', newline='\n').write(build('pt'))
print('ok')
