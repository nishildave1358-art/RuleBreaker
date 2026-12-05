namespace RuleBreaker.Core.Model;

/// <summary>
/// The five V1 game modes from the GDD ("GAME MODES", principles 72–74).
/// Classic, Memory, and Hardcore consume hand-crafted level sequences; Endless
/// and Chaos use the procedural instruction generator.
/// </summary>
public enum GameMode
{
    Classic,
    Endless,
    Memory,
    Chaos,
    Hardcore,
}
