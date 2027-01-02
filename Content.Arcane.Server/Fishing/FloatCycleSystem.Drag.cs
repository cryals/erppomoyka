using Content.Arcane.Shared.Fishing;
using Content.Goobstation.Shared.Fishing.Components;
using Content.Shared.Popups;
using Content.Shared.Verbs;

namespace Content.Arcane.Server.Fishing;

public sealed partial class FloatCycleSystem
{
    private const int MeasuredDragSteps = 8;
    private const float MaximumDemandIndex = MeasuredFloatLoadDemand.MaximumIndex;

    [Dependency] private SharedPopupSystem _dragPopups = default!;

    private void InitializeMeasuredDrag()
    {
        SubscribeLocalEvent<FishingRodComponent, GetVerbsEvent<Verb>>(OnMeasuredDragVerbs);
    }

    private void OnMeasuredDragVerbs(EntityUid uid, FishingRodComponent component, GetVerbsEvent<Verb> args)
    {
        if (!args.CanAccess || !args.CanInteract || !_sessions.TryGetValue(args.User, out var session) ||
            session.Rod != uid || session.Plan.EffectiveBalance is not { } balance ||
            session.Phase != FloatPhase.Fight || !StillValid(session, out _))
        {
            return;
        }

        AddStep(-1, "fishing-drag-decrease");
        AddStep(1, "fishing-drag-increase");

        void AddStep(int delta, string key)
        {
            var next = session.DragClick + delta;
            if (next is < 0 or > MeasuredDragSteps)
                return;
            var revision = session.DragRevision;
            args.Verbs.Add(new Verb
            {
                Text = Loc.GetString(key),
                Message = Loc.GetString("fishing-drag-step-info", ("click", session.DragClick),
                    ("steps", MeasuredDragSteps), ("drag", Math.Round(balance.DragKgf(session.DragClick, MeasuredDragSteps), 2)),
                    ("limit", Math.Round(balance.FailureLimitKgf, 2))),
                Act = () => AdjustMeasuredDrag(session, revision, delta),
            });
        }
    }

    private void AdjustMeasuredDrag(Session session, uint displayedRevision, int delta)
    {
        var next = session.DragClick + delta;
        var now = _timing.CurTime;
        if (delta is not (-1 or 1) || next is < 0 or > MeasuredDragSteps ||
            session.Phase != FloatPhase.Fight || session.Plan.EffectiveBalance is not { } balance ||
            now >= session.Deadline || now < session.NextDragAdjust || session.DragRevision != displayedRevision ||
            !IsCurrent(session) || !StillValid(session, out _) || !IsCurrent(session))
        {
            return;
        }

        session.DragClick = next;
        session.DragRevision++;
        session.NextDragAdjust = now + InputInterval;
        _dragPopups.PopupEntity(Loc.GetString("fishing-drag-step-info", ("click", next),
            ("steps", MeasuredDragSteps), ("drag", Math.Round(balance.DragKgf(next, MeasuredDragSteps), 2)),
            ("limit", Math.Round(balance.FailureLimitKgf, 2))), session.Actor, session.Actor);
    }

    /// <summary>
    /// Owner-session diagnostic for the measured path; the legacy and B2 sessions have no drag setting.
    /// </summary>
    public (int Click, FishingDragResponse? Load)? GetMeasuredDragState(EntityUid actor)
        => _sessions.TryGetValue(actor, out var session) && session.Plan.EffectiveBalance is not null
            ? (session.DragClick, session.MeasuredDrag)
            : null;

    /// <summary>
    /// Server-only live diagnostics, not networked catch identity. A pending
    /// unknown outcome or debris retains the starter scale. The displayed tension
    /// is still transmitted load / actual weakest-link limit, not raw demand.
    /// </summary>
    internal (float? Difficulty, double Scale, double DemandKgf, double MaxDemandKgf,
        double DragKgf, double FailureLimitKgf)? GetMeasuredDemandState(EntityUid actor)
        => _sessions.TryGetValue(actor, out var session) && session.Plan.EffectiveBalance is { } balance
            ? (session.MeasuredSpeciesDifficulty, session.MeasuredSpeciesScale,
                MeasuredFloatLoadDemand.Kgf(session.Tension, session.MeasuredSpeciesScale),
                MeasuredFloatLoadDemand.Kgf(MaximumDemandIndex, session.MeasuredSpeciesScale),
                balance.DragKgf(session.DragClick, MeasuredDragSteps), balance.FailureLimitKgf)
            : null;

    private bool AdvanceMeasuredDrag(Session session, FishingRigBalance balance, FloatIntent intent,
        float step, ref float distance)
    {
        // This is a fixed Arcane calibration for the pilot, not fish weight or a Wiki force curve.
        var fishPressure = session.PassiveLoad ? 0f :
            MeasuredFloatFightPressure.Advance(session.MeasuredFightPattern, ref session.MeasuredFightSeconds, step);
        session.Tension = Math.Clamp(session.Tension + fishPressure + (intent switch
        {
            FloatIntent.Pull => 0.38f,
            FloatIntent.Release => -0.5f,
            _ => -0.15f,
        }) * step, 0f, MaximumDemandIndex);
        // Fish difficulty was latched by the native bite selection. Stronger
        // physical tackle must meet that same demand rather than making it larger.
        var demand = MeasuredFloatLoadDemand.Kgf(session.Tension, session.MeasuredSpeciesScale);
        var drag = balance.ApplyDrag(demand, session.DragClick, MeasuredDragSteps);
        session.MeasuredDrag = drag;

        if (drag.Failure != FishingRodFailure.None)
        {
            var key = drag.Failure switch
            {
                FishingRodFailure.Line => "fishing-drag-failure-line",
                FishingRodFailure.Rod => "fishing-drag-failure-rod",
                _ => "fishing-drag-failure-both",
            };
            _dragPopups.PopupEntity(Loc.GetString(key), session.Actor, session.Actor);
            Abort(session, FloatOutcome.Escaped);
            return false;
        }

        if (drag.SpoolSlips && !session.NotifiedMeasuredSlip)
        {
            session.NotifiedMeasuredSlip = true;
            _dragPopups.PopupEntity(Loc.GetString("fishing-drag-slip"), session.Actor, session.Actor);
        }

        // An authored burst fish may pull line through a slipping clutch even while
        // the angler is not yielding. Reuse normal payout speed and water/line safety.
        // This is an Arcane measured-tackle movement adaptation, not a Wiki force curve.
        if (step > 0f && !session.PassiveLoad && drag.SpoolSlips &&
            session.MeasuredFightPattern == MeasuredFloatFightPattern.Burst &&
            intent is FloatIntent.Pull or FloatIntent.Neutral)
        {
            var runSecond = (long) Math.Floor(Math.Max(0d, session.MeasuredFightSeconds - step));
            var side = (runSecond & 1) == 0 ? 0.5f : -0.5f;
            if (!TryPayOut(session, step, ref distance, side))
            {
                if (IsCurrent(session))
                    Abort(session);
                return false;
            }
            // Exactly one movement per tick. Explicit Release keeps its radial behavior.
            return true;
        }

        switch (intent)
        {
            case FloatIntent.Pull when !drag.SpoolSlips:
                if (step > 0f && !TryReel(session, step, ref distance))
                {
                    if (IsCurrent(session))
                        Abort(session, FloatOutcome.Escaped);
                    return false;
                }

                if (!IsCurrent(session))
                    return false;
                if (!session.PassiveLoad)
                    session.ReelRemaining = Math.Max(0f, session.ReelRemaining - RetrieveSpeed(session) * step);
                break;
            // Easing the reel reduces a passive load; the item cannot take line by itself.
            case FloatIntent.Release when !session.PassiveLoad && step > 0f:
                if (!TryPayOut(session, step, ref distance))
                {
                    if (IsCurrent(session))
                        Abort(session);
                    return false;
                }
                break;
        }

        return true;
    }
}
