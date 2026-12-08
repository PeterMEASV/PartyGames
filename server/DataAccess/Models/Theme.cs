namespace DataAccess.Models;

/// <summary>
/// A spectrum for one round. <paramref name="LowLabel"/> describes what 0 means and
/// <paramref name="HighLabel"/> describes what 100 means. <paramref name="Pack"/> is the id of the
/// pack it belongs to (see <see cref="ThemePacks"/>), which the host can switch on or off.
/// </summary>
public sealed record Theme(string Question, string LowLabel, string HighLabel, string Pack);
