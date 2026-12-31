public class ProcessExecutionTests
{
    [Fact]
    public void DrainsOutputAndTimesOut()
    {
        SafeRD.ProcessExecution.Run("cmd.exe", "/d /c for /L %i in (1,1,10000) do @echo output", TimeSpan.FromSeconds(10));
        Assert.Throws<TimeoutException>(() => SafeRD.ProcessExecution.Run("cmd.exe",
            "/d /c for /L %i in (1,1,1000000) do @echo output", TimeSpan.FromMilliseconds(100)));
    }
}
