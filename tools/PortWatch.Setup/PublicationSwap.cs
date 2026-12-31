namespace PortWatch.Setup;

internal sealed class PublicationSwap(string active, string stage)
{
    private readonly string backup = active + ".previous-" + Guid.NewGuid().ToString("N");
    private bool savedPrevious;
    private bool activated;

    public void Activate()
    {
        if (Directory.Exists(active))
        {
            Directory.Move(active, backup);
            savedPrevious = true;
        }
        Directory.Move(stage, active);
        activated = true;
    }

    public void Restore()
    {
        if (activated) Directory.Move(active, stage);
        if (savedPrevious) Directory.Move(backup, active);
    }
}
