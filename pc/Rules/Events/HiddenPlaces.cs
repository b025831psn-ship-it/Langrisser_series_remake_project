namespace Langrisser.Rules;

// Not in the original: which places of the map still have something for the player (the user's wish, 2026-12-24).
public sealed partial class ScenarioEvents
{
    /// <summary>
    /// The small areas where a commander or soldier of the player's finds a thing, money or strength, as long as it has not
    /// been taken. Nothing is changed by looking.
    /// </summary>
    public IEnumerable<Cell> HiddenPlaces()
    {
        const int playerCommander = 0xF0, anyOfPlayer = 0xF1, mostCells = 4;
        foreach (var row in _script.Conditions)
        {
            var r = row.Values;
            if (row.Table != ConditionTable.Place || r[1] is not (playerCommander or anyOfPlayer) || Battle.Save.Progress[row.Flag])
                continue;
            int across = r[6] - r[4] + 1, down = r[7] - r[5] + 1;
            if (across > 0 && down > 0 && across * down <= mostCells && Rewards(row.Script))
                yield return new Cell(r[4] + across / 2, r[5] + down / 2);
        }
    }

    /// <summary>Whether a script comes to a gift as things stand now. Of its jumps only those for flags are followed.</summary>
    bool Rewards(int address)
    {
        const int item = 0x03, raise = 0x40, hero = 0x4A, money = 0x4E, experience = 0x24;
        const int ifNotProgress = 0x06, ifProgress = 0x07, ifNotStory = 0x09, ifStory = 0x0A, jump = 0x16;
        var (progress, story) = (Battle.Save.Progress, Battle.Save.Story);
        for (int steps = 0; steps < 200 && _script[address] != EventScript.End; steps++)
        {
            int length = _script.CommandLength(address), flag = _script[address + 1];
            if (length == 0)
                return false;
            bool jumps = false;
            switch (_script[address])
            {
                case item or raise or hero or money or experience: return true;
                case ifNotProgress: jumps = !progress[flag]; break;
                case ifProgress: jumps = progress[flag]; break;
                case ifNotStory: jumps = !story[flag]; break;
                case ifStory: jumps = story[flag]; break;
                case jump: address = _script.U16(address + 1); continue;
            }
            address = jumps ? _script.U16(address + 2) : address + length;
        }
        return false;
    }
}
