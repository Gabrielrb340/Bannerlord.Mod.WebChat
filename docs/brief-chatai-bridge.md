Subject: Permission request: optional Statecraft ⇄ ChatAi bridge

Hi [author name],

I'm [your name / Nexus username], a ChatAi player and a Bannerlord modder (C# developer by trade). I'm building a mod called **Statecraft** and I'd like your permission, and your preferences, before I build a small optional bridge between it and ChatAi. I won't publish anything that touches ChatAi without your OK.

## What Statecraft is

Statecraft lets clans invest gold and influence in their villages:
- **Projects:** mills, markets, wells, palisades, fishing ports, festivals and more. Each has a build time, a gold return that declines over time, upkeep, side effects and an estimated payback.
- **Risks:** villages face cold winters, bandit raids, floods, droughts and fires, and projects can mitigate them.
- **AI lords:** lords invest in their own villages by rules weighted by their traits. A calculating lord wants a fast return, while a generous or honorable lord accepts slower projects.
- **Technical:** everything is configurable through XML and MCM, other mods are soft dependencies, and the mod can be removed from an existing save.

## What I'd like the bridge to do

**1. Give ChatAi's NPCs context about investments.**
If I fund a mill in one of Rhagaea's villages, Rhagaea should know it when we talk. A lord who funded a market last season should be able to mention it.

To be transparent: to see how this could fit, I looked at ChatAi's public members and a decompiled copy of the DLL. I used it **only to understand the integration points**. No ChatAi code is or will be copied into my mods.

The cleanest option I found is your public `WorldEventTracker.Instance.AddEventForRecipientsWithStableId(stableId, npcIds, description)`. It is the same mechanism ChatAi uses for its own world events. The bridge would call it, through reflection with no hard reference, with ids like `statecraft:invest:<n>` and short English descriptions sent only to the heroes involved.

A second option is a separate block in each NPC's `npc_prompt.txt`. I saw ChatAi only replaces its own `[CURRENT SITUATION]` region and keeps the rest of the file:

```
[VILLAGE INVESTMENTS]
- Gabriel funded a Mill in Sagora (your village) 20 days ago; it is ready and paying ~680 denars a week.
- You funded a Weekly Market in Amicon last season; it should pay for itself in about 1.7 years.
[VILLAGE INVESTMENTS END]
```

The bridge would never touch ChatAi's own blocks, `context.json`, `thoughts.json` or the message history. It would update the block at most once a day, and remove it when the bridge is uninstalled.

**2. Let a conversation trigger an investment.**
If the player convinces a lord in chat to fund a project in a village, the bridge would turn that into a request to Statecraft. Statecraft would then apply its normal checks: owner, gold, limits and cooldowns. The AI's text could never bypass those rules.

I can't do this part cleanly without something from ChatAi, which is the main reason I'm writing.

## Questions for you

1. Are you OK with a bridge like this existing?
2. May I rely on `WorldEventTracker.AddEventForRecipientsWithStableId` and `AddEventForRecipients`, and do you expect them to stay stable?
   - Each hero only sees the last 5 events addressed to them, so investment news would compete with war and capture news.
   - Is the `npc_prompt.txt` block acceptable for longer-lived facts? Both mods rewrite the whole file, so a write at the same moment could lose one of the changes.
   - Would you consider a small provider hook instead, e.g. `RegisterContextProvider(heroId => string)`?
3. For part 2, ChatAi's actions are a closed enum (`AIActionEvaluator.Action`), so another mod can't add one. Would you consider exposing a hook? Some options:
   - a C# event when an NPC reply is parsed;
   - a way for another mod to register an action the model can choose, e.g. `invest:village=<id>,project=<id>`.

   If not, is there a convention you'd accept? For example, the NPC writes a tag that the bridge reads.

   To be upfront, I'm prototyping exactly that, as an experimental option that is off by default. A short `StaticStats` entry tells a lord which projects he could fund, and asks him to write `Statecraft: invest village=<id> project=<id>` in `internal_thoughts` when he commits (Planning Step on). Statecraft then **reads** `thoughts.json` (never writes it), validates the deal with its own rules and asks the player to confirm. If you'd rather I didn't read that file, or you'd prefer a different signal, tell me and I'll change it or drop it.
4. Any requirements on naming, credits or how the bridge is described on Nexus?

## What I commit to

- **No changes to ChatAi:** no Harmony patches on ChatAi, no redistributing any of its files, and no reuse of its code.
- **Both mods keep working alone:** the bridge is a separate optional module that only activates when ChatAi and Statecraft are both loaded. If either is missing or changes, it switches itself off.
- **Keys and costs:** the bridge never reads, stores or logs API keys, and it adds no AI requests of its own.
- **Support and credit:** bug reports about the bridge come to me, not to you. You get credit and a link, and I'll take the bridge down if you ever ask.
- **Previews:** I'm happy to share the source and test builds with you before release.

Thanks for your time, and for ChatAi.

[your name]
[link to Statecraft page / repository, when available]
