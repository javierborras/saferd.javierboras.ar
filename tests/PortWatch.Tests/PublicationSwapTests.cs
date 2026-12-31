using PortWatch.Setup;

public class PublicationSwapTests
{
    [Fact]
    public void RestoresPreviousPublicationAfterFailedHealthCheck()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var active = dir.CreateSubdirectory("active").FullName;
            var stage = dir.CreateSubdirectory("stage").FullName;
            File.WriteAllText(Path.Combine(active, "version"), "old");
            File.WriteAllText(Path.Combine(stage, "version"), "new");
            var swap = new PublicationSwap(active, stage);
            swap.Activate();
            Assert.Equal("new", File.ReadAllText(Path.Combine(active, "version")));
            swap.Restore();
            Assert.Equal("old", File.ReadAllText(Path.Combine(active, "version")));
        }
        finally { dir.Delete(true); }
    }
}
