using FreeSql.DataAnnotations;

namespace ThuInfoWeb.DBModels;

public sealed class HarmonyStoreVersion
{
    [Column(IsPrimary = true)]
    public int Id { get; init; } = 1;

    public string VersionName { get; init; } = string.Empty;

    public long VersionCode { get; init; }

    public DateTime CheckedAt { get; init; }
}
