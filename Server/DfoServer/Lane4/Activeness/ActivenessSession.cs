using System.Security.Cryptography;
using DfoServer.Game.Accounts;
using DfoServer.Game.Activeness;
using DfoServer.Game.Currency;

namespace DfoServer.Game.Activeness
{
    internal interface IActivityStore
    {
        (ActivityView View, AccountWallet? Wallet) SettleActivity(AccountOwners.Lease owner, ushort character,
            ulong generation, ActivityRequest request);
    }
    internal sealed record ActivityResult(ActivityStatus Status, ActivityView? View, AccountWallet? Wallet,
        ushort Character, ulong Generation);
}

namespace DfoServer.Game.Session
{
    internal sealed partial class GameSession
    {
        long activitySelection = -1;
        ulong activityGeneration;

        public ActivityResult Activeness(IActivityStore store, ActivityRequest request) => owner.Execute(() =>
        {
            if (Selected is not { } selected || !Ready)
                return new ActivityResult(ActivityStatus.Owner, null, null, 0, 0);
            if (activitySelection != SelectionEpoch)
            {
                do { activityGeneration = BitConverter.ToUInt64(RandomNumberGenerator.GetBytes(8)); }
                while (activityGeneration == 0);
                activitySelection = SelectionEpoch;
            }
            try
            {
                var (view, wallet) = store.SettleActivity(owner, selected.Id, activityGeneration, request);
                if (wallet != null && !selected.Inventory.AccountWallet.Same(wallet)) Selected = selected with { Inventory = selected.Inventory with { AccountWallet = wallet } };
                return new ActivityResult(ActivityStatus.Ok, view, wallet, selected.Id, activityGeneration);
            }
            catch (ActivityException error)
            {
                return new ActivityResult(error.Status, null, null, selected.Id, activityGeneration);
            }
            catch (Exception error) when (error is InvalidDataException or OverflowException)
            {
                return new ActivityResult(ActivityStatus.Failed, null, null, selected.Id, activityGeneration);
            }
        });

        public bool CanPublishActiveness(ActivityResult result) => owner.IsCurrent && owner.Execute(() =>
            result.Character == 0 ? Selected == null || !Ready : Selected?.Id == result.Character &&
            activitySelection == SelectionEpoch && activityGeneration == result.Generation);
    }
}
