namespace Deco.Tmp;

public sealed class FileRotationJournal(string path) : IRotationJournal
{
    public bool IsPending
    {
        get
        {
            try { File.GetAttributes(path); return true; }
            catch (FileNotFoundException) { return false; }
        }
    }

    public void Begin()
    {
        using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
        stream.WriteByte(1);
        stream.Flush(flushToDisk: true);
    }

    public void Complete() => File.Delete(path);
}
