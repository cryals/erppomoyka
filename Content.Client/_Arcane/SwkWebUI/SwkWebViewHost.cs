using System.Collections.Concurrent;
using System.IO;
using System.Net;
using System.Text;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.WebView;
using Robust.Shared.Configuration;
using Robust.Shared.ContentPack;
using Robust.Shared.Log;
using Robust.Shared.Maths;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._Arcane.SwkWebUI;

/// <summary>
/// Embeds a locked-down CEF WebViewControl serving the SPACE-WEB-KIT SPA from Resources/SwkWebUI,
/// masks cold starts and resizes until the matching browser frame is ready, and coalesces state updates.
/// </summary>
public sealed partial class SwkWebViewHost : Control
{
    public const string HostName = "swk.local";
    public const string EntryUrl = "http://swk.local/index.html";
    private const float ReadyTimeoutSeconds = 10f;
    private const float PaintFallbackRevealSeconds = 0.65f;
    private const float ResizeQuietSeconds = 0.22f;

    [Dependency] private IResourceManager _res = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private ILogManager _logManager = default!;

    private readonly ISawmill _sawmill;
    private readonly PanelContainer _backdrop;
    private readonly StyleBoxFlat _backdropStyle;
    private WebViewControl? _webView;
    private readonly SwkSkeletonOverlay _skeleton;
    private readonly SwkSpriteCaptureControl _spriteCapture;
    private readonly ConcurrentQueue<BridgeMessage> _incoming = new();
    private readonly ConcurrentDictionary<string, int> _entitySpriteVersions = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, int> _protoSpriteVersions = new(StringComparer.Ordinal);
    private readonly HashSet<string> _pushedProtoKeys = new(StringComparer.Ordinal);
    private readonly string _viewName;

    private bool _isReady;
    private int _paintGeneration;
    private float _resizeRemaining;
    private bool _awaitingPaint;
    private float _awaitingPaintElapsed;
    private bool _needsFreshWebView;
    private bool _fallbackTriggered;
    private bool _disposed;
    private bool _subscribed;
    private float _elapsedSinceStart;
    private string? _pendingStateJson;
    private bool _stateDirty;
    private string? _lastSentStateJson;

    public event Action<string, SwkJsonNode>? OnAction;
    public event Action? OnCloseRequested;
    public event Action<string>? OnFallbackRequested;

    private readonly record struct BridgeMessage(string Action, string PayloadJson);

    public SwkWebViewHost(string viewName)
    {
        IoCManager.InjectDependencies(this);
        _sawmill = _logManager.GetSawmill("swk.webui");
        _viewName = viewName;

        HorizontalExpand = true;
        VerticalExpand = true;
        RectClipContent = true;

        _backdropStyle = new StyleBoxFlat { BackgroundColor = ResolveCanvasColor() };
        _backdrop = new PanelContainer
        {
            HorizontalExpand = true,
            VerticalExpand = true,
            MouseFilter = MouseFilterMode.Ignore,
            PanelOverride = _backdropStyle,
        };

        _skeleton = new SwkSkeletonOverlay { ReservesSpace = true };
        _skeleton.ShowImmediately();

        _spriteCapture = new SwkSpriteCaptureControl();
        _spriteCapture.OnEntitySpriteCaptured += OnEntitySpriteCaptured;
        _spriteCapture.OnProtoSpriteCaptured += OnProtoSpriteCaptured;

        AddChild(_backdrop);
        AddChild(_spriteCapture);
        AddChild(_skeleton);
    }

    private void AttachFreshWebView()
    {
        if (_disposed || _webView != null)
            return;

        _webView = new WebViewControl
        {
            HorizontalExpand = true,
            VerticalExpand = true,
            Url = $"{EntryUrl}?view={EscapeQueryValue(_viewName)}",
        };
        _webView.AddBeforeBrowseHandler(HandleBeforeBrowse);
        _webView.AddResourceRequestHandler(HandleResourceRequest);
        AddChild(_webView);
        // Place directly above _backdrop and below _spriteCapture/_skeleton.
        _webView.SetPositionInParent(1);
    }

    private void DetachWebView()
    {
        if (_webView == null)
            return;

        var old = _webView;
        _webView = null;

        old.RemoveBeforeBrowseHandler(HandleBeforeBrowse);
        old.RemoveResourceRequestHandler(HandleResourceRequest);
        if (old.Parent == this)
            RemoveChild(old);

        // If old was already outside the UI tree when removed, ensure CEF CloseBrowser() is definitely invoked.
        if (!old.IsInsideTree)
            old.AlwaysActive = false;
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();

        if (_disposed)
            return;

        SubscribePreferences();
        // Defer WebViewControl creation/mount to the end of the UI frame (outside DoFrameUpdateRecursive
        // AND outside Simulation.Tick prediction rollbacks). If a predicted BUI opens and is immediately
        // disposed during client prediction rollback/replay, ZERO Chromium browsers are spawned!
        UserInterfaceManager.DeferAction(SyncWebViewLifecycle);
    }

    protected override void ExitedTree()
    {
        base.ExitedTree();
        UnsubscribePreferences();

        // CRITICAL: Do NOT call RemoveChild(_webView) synchronously here!
        // Control._propagateExitTree() sets Root = null BEFORE calling ExitedTree(), then iterates
        // children to call _webView._propagateExitTree() -> WebViewControl.ExitedTree() -> CloseBrowser().
        // Deferring SyncWebViewLifecycle until after _propagateExitTree() completes ensures:
        //   1) CloseBrowser() always runs exactly once (zero zombie CEF browsers),
        //   2) RemoveChild(old) runs while IsInsideTree == false (zero double CloseBrowser() crash on reopen),
        //   3) Reopening later mounts a fresh WebViewControl (Size == 0) via EnteredTree()!
        _needsFreshWebView = true;
        _isReady = false;
        _awaitingPaint = false;
        _paintGeneration++;
        _resizeRemaining = 0f;
        _elapsedSinceStart = 0f;
        _lastSentStateJson = null;
        _stateDirty = _pendingStateJson != null;
        _pushedProtoKeys.Clear();
        while (_incoming.TryDequeue(out _)) { }
        _skeleton.ShowImmediately();

        UserInterfaceManager.DeferAction(SyncWebViewLifecycle);
    }

    private void SyncWebViewLifecycle()
    {
        if (_disposed)
        {
            DetachWebView();
            return;
        }

        if (_needsFreshWebView)
        {
            _needsFreshWebView = false;
            DetachWebView();
        }

        if (IsInsideTree && _webView == null)
        {
            AttachFreshWebView();
        }
    }

    public void RequestEntitySprite(string key, EntityUid entity, Direction direction = Direction.South)
    {
        if (!_disposed)
            _spriteCapture.RequestCapture(key, entity, direction);
    }

    public void RequestIcon(string key, SpriteSpecifier icon)
    {
        if (!_disposed)
            _spriteCapture.RequestIcon(key, icon);
    }

    public void RequestPrototypeSprite(string protoId)
    {
        if (!_disposed)
            _spriteCapture.RequestPrototypeCapture(protoId);
    }

    public void ClearEntitySprite(string key)
    {
        if (!_disposed)
            _spriteCapture.RemoveSprite(key);
    }

    public void SendState(string stateJson)
    {
        // Coalesce state pushes to once per render frame in FrameUpdate() so rapid client prediction
        // rollback/replay ticks inside GameController.Tick() never spam intermediate flicker states to CEF.
        _pendingStateJson = stateJson;
        _stateDirty = true;
    }

    public void PushPreferences()
    {
        _backdropStyle.BackgroundColor = ResolveCanvasColor();

        if (!_isReady || _disposed)
            return;

        PushRawMessage(SwkWebUiSupport.BuildPreferencesJson(_cfg));
    }

    protected override void Resized()
    {
        base.Resized();
        _paintGeneration++;
        _awaitingPaint = false;
        _skeleton.ShowImmediately();
        _resizeRemaining = _isReady ? ResizeQuietSeconds : 0f;
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);

        if (_disposed)
            return;

        if (!_isReady && !_fallbackTriggered)
        {
            _elapsedSinceStart += args.DeltaSeconds;
            if (_elapsedSinceStart >= ReadyTimeoutSeconds)
            {
                _sawmill.Warning($"SWK WebUI view '{_viewName}' timed out waiting for SPA handshake after {ReadyTimeoutSeconds:0}s; falling back to Legacy UI.");
                TriggerFallback("WebView ready timeout");
                return;
            }
        }

        if (_resizeRemaining > 0f)
        {
            _resizeRemaining -= args.DeltaSeconds;
            if (_resizeRemaining <= 0f)
                RequestJsPaintAck();
        }
        else if (_awaitingPaint)
        {
            _awaitingPaintElapsed += args.DeltaSeconds;
            if (_awaitingPaintElapsed >= PaintFallbackRevealSeconds)
            {
                _awaitingPaint = false;
                _skeleton.BeginFadeOut();
            }
        }

        while (_incoming.TryDequeue(out var msg))
        {
            switch (msg.Action)
            {
                case "__ready":
                    _isReady = true;
                    _lastSentStateJson = null;
                    _pushedProtoKeys.Clear();
                    PushPreferences();
                    if (_pendingStateJson != null)
                    {
                        _lastSentStateJson = _pendingStateJson;
                        _stateDirty = false;
                        PushRawMessage(_pendingStateJson);
                    }
                    FlushCapturedSprites();
                    RequestJsPaintAck();
                    break;
                case "__painted":
                    if (!_awaitingPaint || SwkJsonParser.Parse(msg.PayloadJson).GetInt("generation", -1) != _paintGeneration)
                        break;

                    _awaitingPaint = false;
                    _skeleton.BeginFadeOut();
                    break;
                case "__close":
                    UserInterfaceManager.DeferAction(() =>
                    {
                        if (!_disposed)
                            OnCloseRequested?.Invoke();
                    });
                    return;
                case "__fallback":
                    var reason = SwkJsonParser.Parse(msg.PayloadJson).GetString("reason", "User switched to Legacy UI");
                    TriggerFallback(reason);
                    return;
                default:
                    // Dispatch actions via DeferAction (which executes at the end of THIS SAME FrameUpdate
                    // pass after DoFrameUpdateRecursive completes - zero frame latency, and safe when an
                    // action opens/closes another SS14 window and mutates WindowRoot.Children!).
                    var actionName = msg.Action;
                    var parsedPayload = SwkJsonParser.Parse(msg.PayloadJson);
                    UserInterfaceManager.DeferAction(() =>
                    {
                        if (_disposed || !IsInsideTree)
                            return;

                        OnAction?.Invoke(actionName, parsedPayload);
                        // Local actions can publish state after the regular frame flush.
                        if (!_disposed && IsInsideTree)
                            FlushState();
                    });
                    break;
            }
        }

        FlushState();
    }

    private void FlushState()
    {
        if (_isReady && _stateDirty && _pendingStateJson != null)
        {
            _stateDirty = false;
            if (!string.Equals(_pendingStateJson, _lastSentStateJson, StringComparison.Ordinal))
            {
                _lastSentStateJson = _pendingStateJson;
                PushRawMessage(_pendingStateJson);
            }
        }
    }

    private Color ResolveCanvasColor()
    {
        var isLight = string.Equals(
            SwkUiCVars.NormalizeColorMode(_cfg.GetCVar(SwkUiCVars.ColorMode)),
            SwkUiCVars.ColorLight,
            StringComparison.OrdinalIgnoreCase);

        if (isLight)
            return Color.FromHex("#f2f4f8");

        var isCyan = string.Equals(
            SwkUiCVars.NormalizePalette(_cfg.GetCVar(SwkUiCVars.Palette)),
            SwkUiCVars.PaletteCyan,
            StringComparison.OrdinalIgnoreCase);

        return isCyan ? Color.FromHex("#131619") : Color.FromHex("#1e1e22");
    }

    private void OnEntitySpriteCaptured(string key, int version)
    {
        _entitySpriteVersions[key] = version;
        if (!_isReady || _disposed)
            return;

        PushSpriteEvent("sprite", "key", key, version);
    }

    private void OnProtoSpriteCaptured(string protoId, int version)
    {
        _protoSpriteVersions[protoId] = version;
        if (!_isReady || _disposed)
            return;

        if (!_pushedProtoKeys.Add(protoId))
            return;

        PushSpriteEvent("proto_sprite", "id", protoId, version);
    }

    private void FlushCapturedSprites()
    {
        foreach (var (key, version) in _entitySpriteVersions)
            PushSpriteEvent("sprite", "key", key, version);

        foreach (var (protoId, version) in _protoSpriteVersions)
        {
            if (_pushedProtoKeys.Add(protoId))
                PushSpriteEvent("proto_sprite", "id", protoId, version);
        }
    }

    private void PushSpriteEvent(string type, string fieldName, string id, int version)
    {
        var w = new SwkJsonWriter(128);
        w.StartObject()
            .Prop("type", type)
            .Prop(fieldName, id)
            .Prop("v", version)
        .EndObject();
        PushRawMessage(w.ToString());
    }

    private void RequestJsPaintAck()
    {
        if (!_isReady || _disposed || _webView == null)
            return;

        try
        {
            _awaitingPaint = true;
            _awaitingPaintElapsed = 0f;
            _webView.ExecuteJavaScript($"window.__swkRequestPaintAck?.({_paintGeneration});");
        }
        catch
        {
            // Ignore
        }
    }

    private void TriggerFallback(string reason)
    {
        if (_fallbackTriggered)
            return;

        _fallbackTriggered = true;
        UserInterfaceManager.DeferAction(() => OnFallbackRequested?.Invoke(reason));
    }

    private void PushRawMessage(string json)
    {
        if (_disposed || _webView == null || !_webView.IsInsideTree)
            return;

        try
        {
            var script = $"if(window.__swkReceive){{window.__swkReceive({SwkJsonWriter.QuoteForJs(json)});}}";
            _webView.ExecuteJavaScript(script);
        }
        catch (Exception ex)
        {
            _sawmill.Warning($"Failed to execute SWK bridge JS for '{_viewName}': {ex.Message}");
        }
    }

    private void HandleBeforeBrowse(IBeforeBrowseContext context)
    {
        if (!TryParseSwkUrl(context.Url, out var path, out _) ||
            !string.Equals(path, "/index.html", StringComparison.Ordinal))
        {
            context.DoCancel();
        }
    }

    private void HandleResourceRequest(IRequestHandlerContext context)
    {
        if (context.IsDownload)
        {
            context.DoCancel();
            return;
        }

        if (!TryParseSwkUrl(context.Url, out var path, out var query))
        {
            context.DoCancel();
            return;
        }

        if (!string.Equals(context.Method, "GET", StringComparison.OrdinalIgnoreCase))
        {
            context.DoCancel();
            return;
        }

        if (string.Equals(path, "/__swk__/msg", StringComparison.Ordinal))
        {
            HandleBridgeMessageRequest(context, query);
            return;
        }

        if (string.Equals(path, "/__swk__/sprite", StringComparison.Ordinal))
        {
            HandleCapturedSpriteRequest(context, query);
            return;
        }

        if (string.Equals(path, "/__swk__/proto", StringComparison.Ordinal))
        {
            HandleCapturedProtoRequest(context, query);
            return;
        }

        var font = path switch
        {
            "/__swk__/font/DSEG7Classic-Regular.ttf" => "/Fonts/_Arcane/DSEG/DSEG7Classic-Regular.ttf",
            "/__swk__/font/NotoSansDisplay-Regular.ttf" => "/Fonts/NotoSansDisplay/NotoSansDisplay-Regular.ttf",
            "/__swk__/font/NotoSansDisplay-Bold.ttf" => "/Fonts/NotoSansDisplay/NotoSansDisplay-Bold.ttf",
            _ => null,
        };
        if (font != null)
        {
            if (_res.TryContentFileRead(new ResPath(font), out var fontStream))
            {
                context.DoRespondStream(fontStream, "font/ttf", HttpStatusCode.OK);
                return;
            }
            RespondNotFound(context);
            return;
        }

        if (string.Equals(path, "/__swk__/asset", StringComparison.Ordinal))
        {
            HandleTextureAssetRequest(context, query);
            return;
        }

        ServeStaticBundleFile(context, path);
    }

    private void HandleBridgeMessageRequest(IRequestHandlerContext context, string query)
    {
        var (action, dataB64) = ParseBridgeQuery(query);
        if (!string.IsNullOrEmpty(action))
        {
            var payload = string.IsNullOrEmpty(dataB64) ? "{}" : DecodeBase64UrlUtf8(dataB64);
            _incoming.Enqueue(new BridgeMessage(action, payload));
        }

        context.DoRespondStream(new MemoryStream(new byte[] { (byte) '1' }, writable: false), "text/plain", HttpStatusCode.OK);
    }

    private void HandleCapturedSpriteRequest(IRequestHandlerContext context, string query)
    {
        var key = UnescapePercent(ExtractQueryParam(query, "key"));
        if (!string.IsNullOrEmpty(key) && _spriteCapture.TryGetEntityPng(key, out var png))
        {
            context.DoRespondStream(new MemoryStream(png, writable: false), "image/png", HttpStatusCode.OK);
            return;
        }

        RespondNotFound(context);
    }

    private void HandleCapturedProtoRequest(IRequestHandlerContext context, string query)
    {
        var protoId = UnescapePercent(ExtractQueryParam(query, "id"));
        if (!string.IsNullOrEmpty(protoId) && SwkSpriteCaptureControl.TryGetProtoPng(protoId, out var png))
        {
            context.DoRespondStream(new MemoryStream(png, writable: false), "image/png", HttpStatusCode.OK);
            return;
        }

        RespondNotFound(context);
    }

    private void HandleTextureAssetRequest(IRequestHandlerContext context, string query)
    {
        var rawPath = ExtractQueryParam(query, "path");
        if (string.IsNullOrEmpty(rawPath))
        {
            RespondNotFound(context);
            return;
        }

        var decoded = UnescapePercent(rawPath).Replace('\\', '/');
        if (!decoded.StartsWith("/Textures/", StringComparison.Ordinal) ||
            !decoded.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ||
            ContainsTraversal(decoded))
        {
            context.DoCancel();
            return;
        }

        if (_res.TryContentFileRead(new ResPath(decoded), out var stream))
        {
            context.DoRespondStream(stream, "image/png", HttpStatusCode.OK);
            return;
        }

        RespondNotFound(context);
    }

    private void ServeStaticBundleFile(IRequestHandlerContext context, string rawPath)
    {
        var decodedPath = UnescapePercent(rawPath);
        if (string.IsNullOrEmpty(decodedPath) || decodedPath == "/")
            decodedPath = "/index.html";

        if (string.Equals(decodedPath, "/favicon.ico", StringComparison.OrdinalIgnoreCase))
        {
            context.DoRespondStream(new MemoryStream(Array.Empty<byte>()), "image/x-icon", HttpStatusCode.NoContent);
            return;
        }

        if (ContainsTraversal(decodedPath))
        {
            context.DoCancel();
            return;
        }

        var resPath = new ResPath("/SwkWebUI" + decodedPath);
        if (_res.TryContentFileRead(resPath, out var stream))
        {
            context.DoRespondStream(stream, GetMimeType(resPath.Extension), HttpStatusCode.OK);
            return;
        }

        RespondNotFound(context);
    }

    private static bool TryParseSwkUrl(string? url, out string path, out string query)
    {
        path = string.Empty;
        query = string.Empty;
        if (string.IsNullOrEmpty(url))
            return false;

        const string prefix = "http://swk.local";
        if (!url.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            return false;

        var rest = url.AsSpan(prefix.Length);
        if (rest.Length == 0)
        {
            path = "/";
            return true;
        }

        if (rest[0] != '/' && rest[0] != '?')
            return false;

        var hashIdx = rest.IndexOf('#');
        if (hashIdx >= 0)
            rest = rest[..hashIdx];

        var qIdx = rest.IndexOf('?');
        if (qIdx >= 0)
        {
            path = qIdx == 0 ? "/" : rest[..qIdx].ToString();
            query = rest[qIdx..].ToString();
        }
        else
        {
            path = rest.ToString();
        }

        return true;
    }

    private static string EscapeQueryValue(string value)
    {
        var bytes = Encoding.UTF8.GetBytes(value);
        var sb = new StringBuilder(bytes.Length);
        foreach (var b in bytes)
        {
            if ((b >= 'a' && b <= 'z') || (b >= 'A' && b <= 'Z') || (b >= '0' && b <= '9') ||
                b is (byte) '-' or (byte) '_' or (byte) '.' or (byte) '~')
            {
                sb.Append((char) b);
            }
            else
            {
                sb.Append('%');
                sb.Append(b.ToString("X2"));
            }
        }
        return sb.ToString();
    }

    private static string UnescapePercent(string value)
    {
        if (!value.Contains('%'))
            return value;

        var bytes = new List<byte>(value.Length);
        for (var i = 0; i < value.Length; i++)
        {
            var ch = value[i];
            if (ch == '%' && i + 2 < value.Length &&
                TryHexNibble(value[i + 1], out var hi) &&
                TryHexNibble(value[i + 2], out var lo))
            {
                bytes.Add((byte) ((hi << 4) | lo));
                i += 2;
            }
            else
            {
                foreach (var b in Encoding.UTF8.GetBytes(new[] { ch }))
                    bytes.Add(b);
            }
        }

        return Encoding.UTF8.GetString(bytes.ToArray());
    }

    private static bool TryHexNibble(char ch, out int val)
    {
        if (ch >= '0' && ch <= '9') { val = ch - '0'; return true; }
        if (ch >= 'a' && ch <= 'f') { val = ch - 'a' + 10; return true; }
        if (ch >= 'A' && ch <= 'F') { val = ch - 'A' + 10; return true; }
        val = 0;
        return false;
    }

    private static void RespondNotFound(IRequestHandlerContext context)
    {
        var ms = new MemoryStream(Encoding.UTF8.GetBytes("Not Found"));
        context.DoRespondStream(ms, "text/plain", HttpStatusCode.NotFound);
    }

    private static bool ContainsTraversal(string path)
        => path.Contains("..", StringComparison.Ordinal) ||
           path.Contains('\\') ||
           path.Contains('\0');

    private static (string Action, string Data) ParseBridgeQuery(string query)
    {
        var action = string.Empty;
        var data = string.Empty;
        if (string.IsNullOrEmpty(query))
            return (action, data);

        var span = query.AsSpan();
        if (span.Length > 0 && span[0] == '?')
            span = span[1..];

        while (!span.IsEmpty)
        {
            var ampIdx = span.IndexOf('&');
            var part = ampIdx >= 0 ? span[..ampIdx] : span;
            span = ampIdx >= 0 ? span[(ampIdx + 1)..] : ReadOnlySpan<char>.Empty;

            var eqIdx = part.IndexOf('=');
            if (eqIdx <= 0)
                continue;

            var key = part[..eqIdx];
            var val = part[(eqIdx + 1)..];
            if (key.SequenceEqual("action"))
                action = UnescapePercent(val.ToString());
            else if (key.SequenceEqual("data"))
                data = UnescapePercent(val.ToString());
        }

        return (action, data);
    }

    private static string ExtractQueryParam(string query, string targetKey)
    {
        if (string.IsNullOrEmpty(query))
            return string.Empty;

        var span = query.AsSpan();
        if (span.Length > 0 && span[0] == '?')
            span = span[1..];

        while (!span.IsEmpty)
        {
            var ampIdx = span.IndexOf('&');
            var part = ampIdx >= 0 ? span[..ampIdx] : span;
            span = ampIdx >= 0 ? span[(ampIdx + 1)..] : ReadOnlySpan<char>.Empty;

            var eqIdx = part.IndexOf('=');
            if (eqIdx <= 0)
                continue;

            if (part[..eqIdx].SequenceEqual(targetKey))
                return part[(eqIdx + 1)..].ToString();
        }

        return string.Empty;
    }

    private static string DecodeBase64UrlUtf8(string b64Url)
    {
        try
        {
            var standard = b64Url.Replace('-', '+').Replace('_', '/');
            var pad = standard.Length % 4;
            if (pad == 2)
                standard += "==";
            else if (pad == 3)
                standard += "=";

            var bytes = Convert.FromBase64String(standard);
            return Encoding.UTF8.GetString(bytes);
        }
        catch
        {
            return "{}";
        }
    }

    private static string GetMimeType(string extension)
    {
        // CefResponse.MimeType requires a bare type/subtype with NO "; charset=..." parameters!
        return extension.ToLowerInvariant() switch
        {
            "html" or "htm" => "text/html",
            "js" or "mjs" => "text/javascript",
            "css" => "text/css",
            "json" => "application/json",
            "svg" => "image/svg+xml",
            "png" => "image/png",
            "jpg" or "jpeg" => "image/jpeg",
            "webp" => "image/webp",
            "woff2" => "font/woff2",
            "woff" => "font/woff",
            "ttf" => "font/ttf",
            "ico" => "image/x-icon",
            _ => "application/octet-stream",
        };
    }

    private void SubscribePreferences()
    {
        _subscribed = true;
        _cfg.OnValueChanged(SwkUiCVars.Palette, OnStringPrefChanged);
        _cfg.OnValueChanged(SwkUiCVars.ColorMode, OnStringPrefChanged);
        _cfg.OnValueChanged(SwkUiCVars.Shape, OnStringPrefChanged);
        _cfg.OnValueChanged(SwkUiCVars.MotionProfile, OnStringPrefChanged);
        _cfg.OnValueChanged(SwkUiCVars.AnimationSpeed, OnFloatPrefChanged);
    }

    private void UnsubscribePreferences()
    {
        if (!_subscribed)
            return;

        _subscribed = false;
        _cfg.UnsubValueChanged(SwkUiCVars.Palette, OnStringPrefChanged);
        _cfg.UnsubValueChanged(SwkUiCVars.ColorMode, OnStringPrefChanged);
        _cfg.UnsubValueChanged(SwkUiCVars.Shape, OnStringPrefChanged);
        _cfg.UnsubValueChanged(SwkUiCVars.MotionProfile, OnStringPrefChanged);
        _cfg.UnsubValueChanged(SwkUiCVars.AnimationSpeed, OnFloatPrefChanged);
    }

    private void OnStringPrefChanged(string _) => PushPreferences();
    private void OnFloatPrefChanged(float _) => PushPreferences();

    protected override void Dispose(bool disposing)
    {
        if (_disposed)
            return;

        _disposed = true;
        if (disposing)
        {
            UnsubscribePreferences();
            _spriteCapture.OnEntitySpriteCaptured -= OnEntitySpriteCaptured;
            _spriteCapture.OnProtoSpriteCaptured -= OnProtoSpriteCaptured;
            DetachWebView();
        }

        base.Dispose(disposing);
    }
}
