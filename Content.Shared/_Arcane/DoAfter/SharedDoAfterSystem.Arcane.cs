namespace Content.Shared.DoAfter;

public abstract partial class SharedDoAfterSystem
{
    /// <summary>
    /// Sets the delay from an unmodified duration, applying the user's current delay modifiers once.
    /// </summary>
    public void SetDelay(DoAfterArgs args, TimeSpan delay)
    {
        if (args.MultiplyDelay)
        {
            _modifyEv.Multiplier = 1f;
            RaiseLocalEvent(args.User, _modifyEv);
            delay *= _modifyEv.Multiplier;
        }

        args.Delay = delay;
    }
}
