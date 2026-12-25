#if TOOLS
using System.Linq;
using Content.Client.Verbs;
using Content.Shared.Hands;
using Content.Shared.Input;
using Content.Shared.PDA;
using Content.Shared.Verbs;
using Robust.Client.GameObjects;
using Robust.Client.Input;
using Robust.Client.Player;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Console;
using Robust.Shared.Input;
using Robust.Shared.Log;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.Client._Arcane.SwkWebUI;

/// <summary>
/// Debug-only client console command for background SWK WebUI QA automation.
/// </summary>
public sealed partial class SwkQaCommand : LocalizedCommands
{
    [Dependency] private IEntityManager _entMan = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IUserInterfaceManager _ui = default!;
    [Dependency] private ILogManager _logMan = default!;
    [Dependency] private IInputManager _inputManager = default!;
    [Dependency] private IGameTiming _timing = default!;

    public override string Command => "swk_qa";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        var log = _logMan.GetSawmill("swk.qa");
        if (args.Length == 0)
        {
            log.Info("Usage: swk_qa close | drop | useinhand | verbs <proto> | verb <proto> [filter] | e <proto> | click <proto> | pda_ringtone <proto>");
            return;
        }

        var sub = args[0].ToLowerInvariant();
        if (sub == "close")
        {
            var closed = 0;
            foreach (var child in _ui.WindowRoot.Children.ToList())
            {
                if (child is BaseWindow win && win.IsOpen)
                {
                    win.Close();
                    closed++;
                }
            }
            log.Info($"Closed {closed} windows.");
            return;
        }

        if (_player.LocalEntity is not { } user)
        {
            log.Warning("No local entity.");
            return;
        }

        if (sub == "useinhand")
        {
            _entMan.RaisePredictiveEvent(new RequestUseInHandEvent());
            log.Info("Sent RequestUseInHandEvent.");
            return;
        }

        if (sub == "drop")
        {
            DispatchPointerInput(ContentKeyFunctions.Drop, user, EntityUid.Invalid);
            log.Info("Dispatched Drop.");
            return;
        }

        if (args.Length < 2)
            return;

        var protoId = args[1];
        var target = FindNearestByProto(user, protoId);
        if (target == null)
        {
            log.Warning($"No entity with prototype '{protoId}' found.");
            return;
        }

        if (sub == "e")
        {
            DispatchPointerInput(ContentKeyFunctions.ActivateItemInWorld, user, target.Value);
            log.Info($"Dispatched ActivateItemInWorld on {protoId} ({target.Value}).");
            return;
        }

        if (sub == "click")
        {
            DispatchPointerInput(EngineKeyFunctions.Use, user, target.Value);
            log.Info($"Dispatched Use on {protoId} ({target.Value}).");
            return;
        }

        if (sub == "pda_ringtone")
        {
            var uiSys = _entMan.System<SharedUserInterfaceSystem>();
            uiSys.ClientSendUiMessage(target.Value, PdaUiKey.Key, new PdaShowRingtoneMessage());
            log.Info($"Sent PdaShowRingtoneMessage on {protoId} ({target.Value}).");
            return;
        }

        var verbSys = _entMan.System<VerbSystem>();
        var verbs = verbSys.GetLocalVerbs(target.Value, user, Verb.VerbTypes);

        if (sub == "verbs")
        {
            var list = string.Join(" | ", verbs.Select(v => $"[{VerbKind(v)}] {v.Category?.Text ?? ""}/{v.Text} (disabled={v.Disabled})"));
            log.Info($"Verbs for {protoId} ({target.Value}): {list}");
            return;
        }

        if (sub == "verb")
        {
            var filter = args.Length >= 3 ? string.Join(" ", args.Skip(2)).ToLowerInvariant() : "activate";
            Verb? chosen = null;

            if (filter == "activate")
            {
                chosen = verbs.FirstOrDefault(v => v is ActivationVerb && !v.Disabled)
                         ?? verbs.FirstOrDefault(v => v is InteractionVerb && !v.Disabled);
            }
            else if (filter == "interact")
            {
                chosen = verbs.FirstOrDefault(v => v is InteractionVerb && !v.Disabled);
            }
            else if (filter == "alt")
            {
                chosen = verbs.FirstOrDefault(v => v is AlternativeVerb && !v.Disabled);
            }
            else
            {
                chosen = verbs.FirstOrDefault(v => !v.Disabled && (
                    v.Text.ToLowerInvariant().Contains(filter) ||
                    (v.Category?.Text.ToLowerInvariant().Contains(filter) ?? false)));
            }

            if (chosen == null)
            {
                var list = string.Join(" | ", verbs.Select(v => $"[{VerbKind(v)}] {v.Category?.Text ?? ""}/{v.Text}"));
                log.Warning($"No matching verb '{filter}' for {protoId}. Available: {list}");
                return;
            }

            var netTarget = _entMan.GetNetEntity(target.Value);
            verbSys.ExecuteVerb(netTarget, chosen);
            log.Info($"Executed [{VerbKind(chosen)}] '{chosen.Text}' on {protoId} ({netTarget}).");
        }
    }

    private void DispatchPointerInput(BoundKeyFunction func, EntityUid user, EntityUid target)
    {
        var inputSys = _entMan.System<InputSystem>();
        var coords = target.IsValid() && _entMan.TryGetComponent<TransformComponent>(target, out var tx)
            ? tx.Coordinates
            : _entMan.GetComponent<TransformComponent>(user).Coordinates;
        var funcId = _inputManager.NetworkBindMap.KeyFunctionID(func);
        var msgDown = new ClientFullInputCmdMessage(_timing.CurTick, _timing.TickFraction, funcId, coords, new ScreenCoordinates(0, 0, default), BoundKeyState.Down, target);
        inputSys.HandleInputCommand(_player.LocalSession, func, msgDown);
        var msgUp = new ClientFullInputCmdMessage(_timing.CurTick, _timing.TickFraction, funcId, coords, new ScreenCoordinates(0, 0, default), BoundKeyState.Up, target);
        inputSys.HandleInputCommand(_player.LocalSession, func, msgUp);
    }

    private static string VerbKind(Verb v)
    {
        if (v is ActivationVerb)
            return "Activation";
        if (v is InteractionVerb)
            return "Interaction";
        if (v is AlternativeVerb)
            return "Alternative";
        return "Verb";
    }

    private EntityUid? FindNearestByProto(EntityUid user, string protoId)
    {
        var xformQuery = _entMan.GetEntityQuery<TransformComponent>();
        if (!xformQuery.TryGetComponent(user, out var userXform))
            return null;

        var userPos = userXform.Coordinates;
        EntityUid? best = null;
        var bestDist = float.MaxValue;

        var query = _entMan.EntityQueryEnumerator<MetaDataComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var meta, out var xform))
        {
            if (meta.EntityPrototype?.ID != protoId)
                continue;

            if (xform.MapID != userXform.MapID)
                continue;

            var dist = xform.Coordinates.TryDistance(_entMan, userPos, out var d) ? d : float.MaxValue;
            if (dist < bestDist)
            {
                bestDist = dist;
                best = uid;
            }
        }

        return best;
    }
}
#endif
