using Content.Shared._Arcane.MassMedia;

namespace Content.Client.MassMedia.Ui;

public sealed partial class NewsWriterBoundUserInterface
{
    protected override void ReceiveMessage(BoundUserInterfaceMessage message)
    {
        base.ReceiveMessage(message);
        if (message is NewsDiscussionUpdateMessage discussion)
        {
            _swk?.UpdateDiscussion(discussion);
            _menu?.UpdateDiscussion(discussion);
        }
    }
}
