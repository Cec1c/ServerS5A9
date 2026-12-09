using System.Data.Common;
using DfoServer.Persistence;
using Microsoft.Data.Sqlite;

namespace DfoServer.Xiaoyue;

public sealed record StatsIdentity(string Account,long CharacterId,long OwnerGeneration,long SelectionEpoch);
public sealed class StatsConnection
{
    internal long Serial;
    internal long? Last;
    internal bool Busy;
    internal (StatsIdentity Identity,int Version,DateOnly Day,long Tick,byte[] Payload)? Cache;
}

public sealed class XiaoyueService(Func<DbConnection> open,TimeProvider clock,SemaphoreSlim slots)
{
    // Inject this same instance into the host ranking module.
    public static readonly SemaphoreSlim QuerySlots = new(4,4);

    public Task HandleAsync(StatsConnection state,StatsRequest request,StatsIdentity identity,
        Func<bool> stillSelected,Action<byte[],Func<bool>> post,CancellationToken stop)
    {
        if(stop.IsCancellationRequested || !stillSelected()) return Task.CompletedTask;
        var at=clock.GetUtcNow();
        var day=XiaoyueStore.ServiceDay(at);
        long tick=clock.GetTimestamp(), serial;
        byte[]? immediate=null;
        lock(state)
        {
            if(state.Last is long last && clock.GetElapsedTime(last,tick)<TimeSpan.FromSeconds(1)) return Task.CompletedTask;
            state.Last=tick;
            serial=++state.Serial;
            if(state.Cache is { } c && c.Identity==identity && c.Version==request.Version && c.Day==day &&
               clock.GetElapsedTime(c.Tick,tick)<TimeSpan.FromSeconds(5))
                immediate=StatsWire.Reply(request,0,c.Payload);
            else if(state.Busy || !slots.Wait(0)) immediate=StatsWire.Reply(request,2);
            else state.Busy=true;
        }
        bool Valid() => !stop.IsCancellationRequested && Volatile.Read(ref state.Serial)==serial && stillSelected();
        if(immediate is not null)
        {
            post(immediate,Valid);
            return Task.CompletedTask;
        }

        return Task.Run(() =>
        {
            try
            {
                byte[] reply;
                using var timeout=CancellationTokenSource.CreateLinkedTokenSource(stop);
                timeout.CancelAfter(TimeSpan.FromSeconds(3));
                try
                {
                    using var db=open();
                    if (db is SqliteConnection sqliteDb) sqliteDb.DefaultTimeout=2;
                    using var cancellation=db.RegisterInterrupt(timeout.Token);
                    timeout.Token.ThrowIfCancellationRequested();
                    var snap=XiaoyueStore.Read(db,identity.Account,identity.CharacterId,at);
                    reply=StatsWire.Success(request,snap);
                    timeout.Token.ThrowIfCancellationRequested();
                }
                catch(Exception ex) when(DbErrors.IsDatabaseException(ex) || ex is InvalidDataException or OverflowException or
                        OperationCanceledException or InvalidOperationException or ArgumentException or IOException)
                { reply=StatsWire.Reply(request,4); }
                if(!Valid()) return;
                if(StatsWire.Status(reply,request)==0)
                {
                    lock(state)
                        if(state.Serial==serial) state.Cache=(identity,request.Version,day,clock.GetTimestamp(),reply[20..]);
                }
                post(reply,Valid);
            }
            finally
            {
                lock(state) state.Busy=false;
                slots.Release();
            }
        });
    }
}
