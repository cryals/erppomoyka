using System.Numerics;
using Content.Arcane.Shared.Fishing;
using Content.Client.Physics;
using Content.Goobstation.Shared.Fishing.Components;
using Content.Shared.Physics;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Maths;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Arcane.Client.Fishing;

/// <summary>
/// Adds two short, owner-local float reactions without moving the fishing entity or its physical joint.
/// </summary>
public sealed partial class FloatLureReactionSystem : EntitySystem
{
    private static readonly TimeSpan DipDuration = TimeSpan.FromSeconds(0.30);
    private static readonly TimeSpan PullDuration = TimeSpan.FromSeconds(0.36);

    [Dependency] private FloatCycleClientSystem _cycle = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IEyeManager _eye = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private SpriteSystem _sprites = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private uint? _nonce;
    private TimeSpan? _dipAt;
    private TimeSpan? _pullAt;
    private Vector2? _pullDirection;
    private float _remainingDip;
    private EntityUid? _drawnLure;
    private Vector2 _baseOffset;
    private Vector2 _lastOffset;

    /// <inheritdoc />
    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        if (_cycle.CurrentView is not { } view)
        {
            Reset();
            return;
        }

        if (_nonce != view.Nonce)
        {
            Reset();
            _nonce = view.Nonce;
        }

        var now = _timing.RealTime;
        if (view.Phase == FloatPhase.Nibble)
            _dipAt ??= now;

        if (_cycle.StrikeAcceptedAt != null && _pullAt == null)
        {
            // The one-shot acknowledgement, not the transient Strike view, triggers the tug.
            _pullAt = now;
            _remainingDip = SampleDip(now);
        }

        var dip = _pullAt == null ? SampleDip(now) : 0f;
        var pullTime = _pullAt is { } began ? Progress(now, began, PullDuration) : 1f;
        if ((dip == 0f && pullTime >= 1f) ||
            !TryResolve(view, out var lure, out var sprite, out var lureXform, out var rodXform))
        {
            Restore();
            return;
        }

        // Lure sprites use NoRotation. A dip is downward in sprite space; a tug first follows the rod
        // in world space, then converts to the same sprite-space delta used by the line renderer.
        var spriteDisplacement = new Vector2(0f, -dip);
        if (pullTime < 1f)
        {
            var towardRod = _transform.GetWorldPosition(rodXform) - _transform.GetWorldPosition(lureXform);
            var towardRodLength = towardRod.Length();
            _pullDirection ??= towardRodLength > 0.001f
                ? towardRod / towardRodLength * Math.Min(towardRodLength, 0.16f)
                : Vector2.Zero;
            var settle = (1f - Ease(Math.Min(1f, pullTime / 0.45f))) * _remainingDip;
            spriteDisplacement = _eye.CurrentEye.Rotation.RotateVec(_pullDirection.Value) * SamplePull(pullTime) -
                new Vector2(0f, settle);
        }

        Apply(lure, sprite, spriteDisplacement);
    }

    /// <inheritdoc />
    public override void Shutdown()
    {
        Reset();
        base.Shutdown();
    }

    private bool TryResolve(FloatCycleViewEvent view, out EntityUid lure, out SpriteComponent sprite,
        out TransformComponent lureXform, out TransformComponent rodXform)
    {
        lure = default;
        sprite = default!;
        lureXform = default!;
        rodXform = default!;
        if (_player.LocalEntity is not { } actor || view.Actor != GetNetEntity(actor) ||
            !TryGetEntity(view.Rod, out var rod) || rod is not { } rodUid ||
            !TryComp<FishingRodComponent>(rodUid, out var rodComp) || rodComp.FishingLure is not { } lureUid ||
            !TryComp<FishingLureComponent>(lureUid, out var fishingLure) ||
            !fishingLure.ExternalCycle || fishingLure.FishingRod != rodUid || fishingLure.Fisher != actor ||
            !TryComp<JointVisualsComponent>(lureUid, out var rope) || rope.Target != rodUid ||
            !TryComp<SpriteComponent>(lureUid, out var lureSprite) || !lureSprite.NoRotation ||
            lureSprite.GranularLayersRendering ||
            !TryComp(lureUid, out MetaDataComponent? meta) || meta.EntityPaused || TerminatingOrDeleted(lureUid, meta) ||
            !TryComp(lureUid, out TransformComponent? lureTransform) ||
            !TryComp(rodUid, out TransformComponent? rodTransform) ||
            lureTransform.MapID != rodTransform.MapID)
        {
            return false;
        }

        lure = lureUid;
        sprite = lureSprite;
        lureXform = lureTransform;
        rodXform = rodTransform;
        return true;
    }

    private void Apply(EntityUid lure, SpriteComponent sprite, Vector2 displacement)
    {
        if (_drawnLure != lure)
        {
            Restore();
            _drawnLure = lure;
            _baseOffset = sprite.Offset;
        }
        else if (sprite.Offset != _lastOffset)
        {
            // If another visual replaced the sprite offset, compose from its new baseline.
            _baseOffset = sprite.Offset;
        }

        _lastOffset = _baseOffset + displacement;
        _sprites.SetOffset((lure, sprite), _lastOffset);
        EnsureComp<JointVisualsRenderOffsetComponent>(lure).SpriteDisplacement = displacement;
    }

    private void Restore()
    {
        if (_drawnLure is not { } lure)
            return;

        _drawnLure = null;
        if (TerminatingOrDeleted(lure))
            return;

        if (TryComp<SpriteComponent>(lure, out var sprite) && sprite.Offset == _lastOffset)
            _sprites.SetOffset((lure, sprite), _baseOffset);
        if (HasComp<JointVisualsRenderOffsetComponent>(lure))
            RemComp<JointVisualsRenderOffsetComponent>(lure);
    }

    private void Reset()
    {
        Restore();
        _nonce = null;
        _dipAt = null;
        _pullAt = null;
        _pullDirection = null;
        _remainingDip = 0f;
    }

    private float SampleDip(TimeSpan now)
    {
        if (_dipAt is not { } began)
            return 0f;

        var t = Progress(now, began, DipDuration);
        return 0.10f * (t < 0.28f ? Ease(t / 0.28f) : 1f - Ease((t - 0.28f) / 0.72f));
    }

    private static float SamplePull(float t)
    {
        if (t < 0.25f)
            return Ease(t / 0.25f);
        if (t < 0.72f)
            return 1f - 1.18f * Ease((t - 0.25f) / 0.47f);
        return -0.18f * (1f - Ease((t - 0.72f) / 0.28f));
    }

    private static float Progress(TimeSpan now, TimeSpan began, TimeSpan duration)
    {
        return (float) Math.Clamp((now - began) / duration, 0.0, 1.0);
    }

    private static float Ease(float fraction)
    {
        return fraction * fraction * (3f - 2f * fraction);
    }
}
