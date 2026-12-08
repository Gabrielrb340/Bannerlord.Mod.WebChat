Statecraft - AI prompt templates
===================================
These are the default prompts. Do not edit them here: mod updates replace this folder.

To customize:
  1. In the game console: statecraft.ai prompts export
     (copies these files to Documents\Mount and Blade II Bannerlord\Configs\Statecraft\prompts)
  2. Edit the copies there. Keep the setting "Use custom prompts" (7. External AI) on.
  3. statecraft.ai prompts reload   (no restart needed)
  4. statecraft.ai preview profile <clan>   shows the final prompt without sending it.

Variables are written {LIKE_THIS} (capital letters only). Other braces, such as JSON, are kept as they are.

clan_profile.*  variables: {LANGUAGE} {CLANS} {SCHEMA} {MAX_SUMMARY_WORDS} {LEADER_WEIGHT} {MEMBER_WEIGHT} {TRAIT_MIN} {TRAIT_MAX}
  The answer must stay a JSON object with "clans": [...] and the field names of clan_profile.schema.json;
  anything invalid falls back to the rules profile (setting "Automatic fallback").

court_trial.*  variables: {LANGUAGE} {CASE} {SCHEMA} {SPEECH_MAX_WORDS} {JURY_SIZE} {MAX_FINE} {MAX_RELATION} {MAX_RENOWN} {HEAVY_PENALTIES} {FINE_DESTINATION_RULE} {MAX_RELATION_EFFECT} {PARTS}
  The answer must keep the field names of court_trial.schema.json. The mod validates everything: unknown jurors are ignored,
  amounts are capped, and the fine never goes below each lord's reserve. An unreadable answer archives the case with no effect.
  Preview without sending: statecraft.court preview <accuser> <defendant> [charge]

court_petition.*  variables: {LANGUAGE} {CASE} {SCHEMA} {SPEECH_MAX_WORDS} {JURY_SIZE} {MAX_GRANT} {MAX_RELATION_EFFECT} {PARTS}
  Petitions (a lord asks the houses for gold for a village). Keep the field names of court_petition.schema.json.
  Votes are "approve" / "reject" / "neutral". The mod caps the amount, splits it between the houses without ruining
  anyone, and checks later whether the gold was really spent in the village.
