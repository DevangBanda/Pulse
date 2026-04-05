namespace BadLogicProject;

// This file intentionally violates the determinism rules so the BannedApiAnalyzer fires.
// It must NEVER compile successfully when the solution's BannedSymbols.txt is enforced.
public class BadLogic
{
    public DateTime GetWallClock() => DateTime.UtcNow;
}
