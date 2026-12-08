namespace DataAccess.Rooms;

/// <summary>
/// Game id → its rules, so the shared room layer can hydrate and repair a room without knowing
/// which game it is for.
///
/// Populated after the container is built rather than injected, because each game's rules depend
/// on <see cref="RoomSessionService"/> and it would otherwise be a cycle. See Program.cs.
/// </summary>
public sealed class GameRules
{
    private readonly Dictionary<string, IGameRules> _byId = new(StringComparer.Ordinal);

    public void Register(IGameRules rules) => _byId[rules.GameId] = rules;

    public IGameRules For(string game) =>
        _byId.TryGetValue(game, out var rules)
            ? rules
            : throw new InvalidOperationException(
                $"No rules registered for game '{game}'. Register it in Program.cs — see docs/ADDING_A_GAME.md.");
}
