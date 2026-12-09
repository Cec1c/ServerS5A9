using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;

namespace DfoServer.Game.Woodpecker;

internal sealed record WoodpeckerPlayer(string Account, long AuthRevision, ushort Id, long Generation, long Epoch);
internal sealed record WoodpeckerQuota(int Used, DateTimeOffset? ResetAt, long ResetInSec)
{
    public int Limit => 5;
    public int Remaining => Math.Max(0, Limit - Used);
}
internal sealed record WoodpeckerClear(string CompletionHash, string AccountId, string CharacterId, string CharacterName,
    string DungeonName, int DungeonId, int Difficulty, DateTimeOffset StartedAt, DateTimeOffset FinishedAt,
    long? FatigueSpent, int DailyClearCount, long? Fame, string Profession, int Level, bool IsSelf, bool AlreadyReportedByMe)
{
    public long DurationMs => (long)(FinishedAt - StartedAt).TotalMilliseconds;
    public string DifficultyLabel => Difficulty switch { 0 => "普通", 1 => "冒险", 2 => "勇士", 3 => "王者", 4 => "噩梦", _ => $"难度{Difficulty}" };
}
internal sealed record WoodpeckerReportResult(JsonObject Report, uint Gold);
internal sealed record WoodpeckerPage(List<JsonObject> Reports, Dictionary<string,long> Counts, long Total, bool HasMore);
internal sealed class WoodpeckerError(int status, string message, object? detail = null) : Exception(message)
{
    public int Status => status;
    public object? Detail => detail;
    public static WoodpeckerError Login() => new(401, "请在游戏中选好角色后重新登录");
}
internal static class WoodpeckerRules
{
    public const uint Fee = 1_000_000;
    public static readonly TimeSpan ChinaOffset = TimeSpan.FromHours(8);
    public static bool Status(string? value) => value is "pending" or "confirmed" or "rewarded" or "dismissed";
    public static string Trim(string? value, int runes) =>
        string.Concat((value ?? "").Trim().EnumerateRunes().Take(runes).Select(r => r.ToString()));
    public static string Id(long id) => id.ToString(CultureInfo.InvariantCulture);
}
internal interface IWoodpeckerStore
{
    void Authorize(WoodpeckerPlayer player);
    object Meta(WoodpeckerPlayer player, DateTimeOffset now);
    object Clears(WoodpeckerPlayer player, string dungeon, string sort, string range, DateTimeOffset now);
    WoodpeckerReportResult Report(WoodpeckerPlayer player, long revision, uint gold, ushort suspect, string hash, string reason, DateTimeOffset now);
    WoodpeckerPage List(string status, string search, int limit, int offset);
    JsonObject Review(long id, string status, string note, string reviewer, DateTimeOffset now);
}
