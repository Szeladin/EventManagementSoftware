namespace UbbEvents.Application.Offers;

public interface ICommentSignals
{
    void Notify(int offerId);

    IDisposable Subscribe(int offerId, Action added);
}
