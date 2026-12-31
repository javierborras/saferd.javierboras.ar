namespace Deco.Tmp;

public interface IRotationJournal
{
    bool IsPending { get; }
    void Begin();
    void Complete();
}
