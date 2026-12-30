using ScreenTime.Core.View;

namespace ScreenTime.Core.Query;

/// <summary>
/// What the shared pages ask of a device, whether it is this PC
/// (<see cref="UsageQueries"/>) or a phone (<see cref="PhoneQueries"/>).
/// </summary>
/// <remarks>
/// The two count different things and must never be added: the PC's headline
/// is the sum of its app spans (the sampler partitions time), a phone's is
/// screen-on time, which its app sessions cover only about three quarters of.
/// So each device answers for itself, in the same models.
/// </remarks>
public interface IDeviceQueries
{
    string DatabasePath { get; }

    bool DatabaseExists { get; }

    /// <summary>The phone's device id, the key of its renames, colours, hides and merges; null for this PC.</summary>
    string? Phone { get; }

    OverviewData Overview(Scope scope);

    List<(string Date, long Total)> HeatmapDays();

    /// <summary>The app used the longest each day, hidden ones left out, for the heat map's tooltip.</summary>
    Dictionary<string, (string Name, long Total)> TopApps();

    long RowCount();

    ByAppData ByApp(Scope scope);

    AppDetail? AppDetailFor(string key, Scope scope);

    bool AppExists(string key);

    string? MergedInto(string key);

    HashSet<string> AppKeys();

    Dictionary<string, (string Name, string Base)> AppNamesByKey();

    Dictionary<string, string> ColorMap();

    Dictionary<string, string> ColorOverrideMap();

    (string? Date, long Ms) Latest();
}
