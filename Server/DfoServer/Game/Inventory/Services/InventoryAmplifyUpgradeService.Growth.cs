using System.Collections.Immutable;
using DfoServer.Game.Characters;
using DfoServer.Game.Currency;
using DfoServer.Game.Inventory.Models;
using DfoServer.GameWorld.Items;

namespace DfoServer.Game.Inventory.Services;

internal sealed partial class InventoryAmplifyUpgradeService
{
    internal InventoryResult Reinforce(Character character, EnhancementRequest request, InventoryItem target,
        out EnhancementReceipt? receipt)
    {
        receipt = null;
        var bag = character.Inventory;
        var now = (clock ?? TimeProvider.System).GetUtcNow();
        var def = items.Get(target.Core.ItemId);
        byte old = target.Core.Upgrade;
        bool growth = GrowthTicketService.IsTicket(def.Id);
        if (request.Mode != EnhancementMode.Reinforce || old >= 31 ||
            target.Core.Kind != ItemKind.Equipment || def.Kind != target.Core.Kind || target.Uid <= 0 ||
            target.Core.IsRental || target.Core.EquipmentLockId != 0 || target.IsExpired(now.ToUnixTimeSeconds()) ||
            target.Core.Durability != def.Durability ||
            growth && (!GrowthTicketService.TrainingAllowed(target, def, now.ToUnixTimeSeconds()) ||
                target.Position is not { List: InventoryListType.Main, Index: >= 9 and <= 64 } || def.EquipmentSlot != 12) ||
            target.Core.AmplifyType != 0 || request.TargetItemId != def.Id || target.Position != request.Target ||
            target.Position.List is not (InventoryListType.Main or InventoryListType.Equipment) ||
            !ItemSlotBoundService.Allows(bag, target.Position, ItemKind.Equipment) ||
            def.EquipmentSlot is not (12 or >= 14 and <= 23 or 25) || !enhancements.Allows(def.Id, EnhancementMode.Reinforce) ||
            request.AuxiliarySlot0 != -1 || request.AuxiliarySlot1 != -1 || request.ProtectionSlot != -1)
            return InventoryResult.Reject(RejectCode);
        var source = bag.Find(new(InventoryListType.Main, request.MaterialSlot));
        var use = source is null ? null : upgrades.GrowthUse(source.Core.ItemId);
        bool portable = use?.Kind == AmplifyUseKind.Portable;
        if (portable && !InventoryAvatarPackageService.SourceEligible(character, source!, items.Get(source!.Core.ItemId)))
            return InventoryResult.Reject(RejectCode);
        if (!growth && !portable || use is not null && (!portable || use.PendingRule is not null || !AllowsUse(use, character, target, def)))
            return InventoryResult.Reject(RejectCode);
        var normal = upgrades.GrowthReinforcement;
        var rules = normal.Base;
        if (old >= rules.Steps.Length || rules.MaximumLevels.TryGetValue(def.Rarity, out int max) && old >= max)
            return InventoryResult.Reject(RejectCode);
        var step = def.EquipmentSlot == 12 ? rules.Steps[old] : normal.NonWeaponSteps[old];
        int cost = portable ? 0 : normal.Gold(def, old);
        if (bag.Gold < cost) return InventoryResult.Reject(RejectCode);
        int count = portable ? 1 : step.MaterialCount;
        InventoryResult spent;
        int remaining;
        if (!portable && CurrencyWallet.RewardKind(step.MaterialId) is { } currency)
        {
            if (source is not null || ItemSlotBoundService.CurrencySlot(currency) != request.MaterialSlot)
                return InventoryResult.Reject(RejectCode);
            spent = CurrencyService.Spend(bag, currency, count);
            remaining = spent.Accepted ? checked((int)CurrencyWallet.Get(spent.Plan!.After, currency)) : 0;
        }
        else
        {
            if (source is null || source.Uid <= 0 || source.Uid == target.Uid || (!portable && source.Core.ItemId != step.MaterialId) || !source.Core.IsStackable ||
                source.Core.EquipmentLockId != 0 || source.IsExpired(now.ToUnixTimeSeconds()) ||
                source.Core.Count < count || items.Get(source.Core.ItemId).UseForbidden ||
                !ItemSlotBoundService.Allows(bag, source.Position, source.Core.Kind)) return InventoryResult.Reject(RejectCode);
            spent = InventoryDeleteService.Plan(bag, source.Position, source.Core.ItemId, count);
            remaining = source.Core.Count - count;
        }
        if (!spent.Accepted) return InventoryResult.Reject(RejectCode);
        var paid = spent.Plan!.After with { Gold = bag.Gold - (uint)cost };
        int failure = AdjustedFailureWeight(step.FailureWeight, use?.SuccessBonusWeight ?? 0);
        byte penalty = rules.DestroyLevels.TryGetValue(def.Rarity, out int threshold) && threshold >= 0 && old >= threshold
            ? (byte)3 : step.PenaltyType;
        var rng = random ?? Random.Shared;
        InventoryItem? protect = null;
        int retain = 0;
        InventorySnapshot? destroyed = null;
        ImmutableArray<EnhancementRefund> refunds = [];
        if (penalty == 3 && failure > 0)
        {
            bool unresolvedProtection = false;
            foreach (var item in bag.Items.Where(i => i.Position.List == InventoryListType.Main &&
                i.Core.IsStackable && i != source && i.Core.EquipmentLockId == 0 && !i.IsExpired(now.ToUnixTimeSeconds()))
                .OrderBy(i => i.Position.Index))
            {
                if (upgrades.GrowthUse(item.Core.ItemId) is not { Kind: AmplifyUseKind.Protection } rule) continue;
                if (rule.PendingRule is not null) { unresolvedProtection = true; continue; }
                if (!AllowsUse(rule, character, target, def) || items.Get(item.Core.ItemId).UseForbidden) continue;
                protect = item;
                retain = rule.RetainLevel;
                break;
            }
            if (protect is null)
            {
                if (unresolvedProtection) return InventoryResult.Reject(RejectCode);
                var released = paid with { Items = paid.Items.Remove(target) };
                var rewards = DisjointResultCalculator.Calculate(disjoint, def, rng).ToList();
                if (rules.Bonus.Count(def, old) is > 0 and var bonus) rewards.Add(new(rules.Bonus.ItemId, bonus));
                foreach (var group in rewards.GroupBy(row => row.ItemId))
                    if (CurrencyWallet.RewardKind(group.Key) is { } rewardCurrency &&
                        CurrencyWallet.Get(released, rewardCurrency) + group.Sum(row => (long)row.Count) > int.MaxValue)
                        return InventoryResult.Reject(RejectCode);
                var grant = InventoryRewardGrantService.TryGrantBatch(character with { Inventory = released }, rewards,
                    items, goldLimits, pieces, now);
                if (!grant.Accepted) return InventoryResult.Reject(RejectCode);
                destroyed = grant.Plan!.After;
                refunds = RefundRows(released, destroyed, rewards);
                if (refunds.Length > byte.MaxValue) return InventoryResult.Reject(RejectCode);
            }
        }
        var outcome = Outcome(old, rng.Next(100000) >= failure, penalty, step.PenaltyValue);
        short terminal = -1;
        int protectRemaining = 0;
        if (outcome.Code == 3 && protect is not null)
        {
            paid = InventoryDeleteService.Plan(paid, protect.Position, protect.Core.ItemId, 1).Plan!.After;
            terminal = protect.Position.Index;
            protectRemaining = protect.Core.Count - 1;
            outcome = (2, (byte)Math.Min(old, retain));
        }
        var after = outcome.Code == 3 ? destroyed! : paid with { Items = paid.Items.Replace(target, target with
            { Core = target.Core with { Attr = (byte)((target.Core.Attr & 0xe0) | outcome.Level) } }) };
        after.Validate(allocating: true);
        var deadline = new[] { target.ExpireTime, source?.ExpireTime ?? 0, terminal >= 0 ? protect!.ExpireTime : 0 }
            .Where(x => x > 0).Select(x => (long?)x).Min();
        receipt = new(request.Mode, target.Position, request.MaterialSlot, remaining, old, outcome.Level, outcome.Code == 0)
        { InPlace = true, GoldCost = cost, OutcomeCode = outcome.Code, TerminalSlot = terminal,
            TerminalRemaining = protectRemaining, Refunds = outcome.Code == 3 ? refunds : [] };
        return new(true, 0, new(bag, after, growth ? "growth_reinforce" : "equipment_reinforcement_portable", new(character, deadline, clock)));
    }
}
