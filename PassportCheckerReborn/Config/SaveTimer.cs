namespace PassportCheckerReborn.Config;

public struct SaveTimer
{
    private const long Delay = 250;
    private const long MaxDelay = 2_000;

    private long firstChange;
    private long lastChange;

    public bool Pending { get; private set; }

    public void Mark(long now)
    {
        if (!Pending)
        {
            Pending = true;
            firstChange = now;
        }

        lastChange = now;
    }

    public bool TryTake(long now, bool force)
    {
        if (!Pending || (!force && now - lastChange < Delay && now - firstChange < MaxDelay))
        {
            return false;
        }

        Pending = false;
        return true;
    }
}
