using System;
using System.Collections.Generic;
using System.Linq;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Actions;
using C = Statecraft.Config.StatecraftConfig.Court;

namespace Statecraft.Court
{
    /// <summary>
    /// Takes gold from clans without ever ruining them (fines now, petitions later).
    ///  - Each lord keeps Court.LordReserve; of what is above it, at most Court.MaxSpareFraction can be taken in one charge.
    ///  - Inside a clan, each lord pays in proportion to his spare gold: the richest pay the most, the poor almost nothing.
    ///  - Between clans (petitions): equal shares with a cap; what a clan cannot pay is passed on to those that still can.
    /// Gold goes from each lord straight to the recipients (GiveGoldAction), so it is visible in the game's own ledger.
    /// </summary>
    public static class Treasury
    {
        /// <summary>Adult lords of the clan that hold gold (leader included).</summary>
        public static IEnumerable<Hero> Payers(Clan clan) =>
            clan?.Heroes.Where(h => h != null && h.IsAlive && !h.IsChild && (h.IsLord || h == clan.Leader)) ?? Enumerable.Empty<Hero>();

        public static int Spare(Hero hero)
        {
            if (hero == null) return 0;
            var above = hero.Gold - Math.Max(0, C.LordReserve);
            return above <= 0 ? 0 : (int)(above * Clamp01(C.MaxSpareFraction));
        }

        public static int Capacity(Clan clan) => Payers(clan).Sum(Spare);

        /// <summary>Who pays what inside a clan for <paramref name="amount"/> (capped at the clan's capacity).</summary>
        public static List<(Hero hero, int amount)> PlanClan(Clan clan, int amount, Hero except = null)
        {
            var spare = Payers(clan).Where(h => h != except).Select(h => (hero: h, spare: Spare(h))).Where(x => x.spare > 0).OrderByDescending(x => x.spare).ToList();
            var total = spare.Sum(x => (long)x.spare);
            var result = new List<(Hero, int)>();
            if (amount <= 0 || total <= 0) return result;
            amount = (int)Math.Min(amount, total);

            var given = 0;
            foreach (var (hero, s) in spare)
            {
                var part = (int)Math.Floor((double)amount * s / total);
                result.Add((hero, part));
                given += part;
            }
            // Rounding leftovers: richest first, never above their spare.
            for (var i = 0; given < amount && i < result.Count; i++)
            {
                var room = spare[i].spare - result[i].Item2;
                var add = Math.Min(room, amount - given);
                result[i] = (result[i].Item1, result[i].Item2 + add);
                given += add;
            }
            return result.Where(x => x.Item2 > 0).ToList();
        }

        /// <summary>
        /// Equal shares between clans, each capped at its capacity; the unpaid rest is passed on to clans with room
        /// ("water-filling"). The sum can be below <paramref name="total"/> if everyone is at the cap.
        /// </summary>
        public static List<(Clan clan, int amount)> PlanHouses(IEnumerable<Clan> clans, int total)
        {
            var open = clans.Where(c => c != null).Distinct().Select(c => (clan: c, cap: Capacity(c))).Where(x => x.cap > 0).ToList();
            var paid = open.ToDictionary(x => x.clan, x => 0);
            var left = total;
            while (left > 0 && open.Count > 0)
            {
                var share = Math.Max(1, left / open.Count);
                var next = new List<(Clan clan, int cap)>();
                foreach (var (clan, cap) in open)
                {
                    if (left <= 0) break;
                    var room = cap - paid[clan];
                    var take = Math.Min(Math.Min(share, room), left);
                    paid[clan] += take;
                    left -= take;
                    if (cap - paid[clan] > 0) next.Add((clan, cap));
                }
                open = next;
            }
            return paid.Where(x => x.Value > 0).Select(x => (x.Key, x.Value)).ToList();
        }

        /// <summary>Equal split of <paramref name="total"/> between recipients (the first ones get the rounding).</summary>
        public static List<(Hero hero, int amount)> SplitEqually(IList<Hero> recipients, int total)
        {
            var list = recipients.Where(h => h != null && h.IsAlive).Distinct().ToList();
            if (list.Count == 0 || total <= 0) return new List<(Hero, int)>();
            var each = total / list.Count;
            var rest = total - each * list.Count;
            return list.Select((h, i) => (h, each + (i < rest ? 1 : 0))).Where(x => x.Item2 > 0).ToList();
        }

        /// <summary>Moves gold from payers to recipients, streaming one into the other. Returns the gold moved.</summary>
        public static int Move(List<(Hero hero, int amount)> from, List<(Hero hero, int amount)> to)
        {
            int i = 0, j = 0, moved = 0;
            var owe = from.Select(x => x.amount).ToArray();
            var due = to.Select(x => x.amount).ToArray();
            while (i < from.Count && j < to.Count)
            {
                var giver = from[i].hero;
                var receiver = to[j].hero;
                var amount = Math.Min(Math.Min(owe[i], due[j]), giver.Gold); // the plan is fresh, but never trust it blindly
                if (amount > 0 && giver != receiver)
                {
                    GiveGoldAction.ApplyBetweenCharacters(giver, receiver, amount, disableNotification: true);
                    moved += amount;
                }
                owe[i] -= amount; due[j] -= amount;
                if (owe[i] <= 0 || giver.Gold <= 0) i++;
                if (due[j] <= 0) j++;
            }
            return moved;
        }

        private static float Clamp01(float v) => v < 0 ? 0 : v > 1 ? 1 : v;
    }
}
