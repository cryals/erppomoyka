using System.Collections.Concurrent;
using System.IO;
using System.Numerics;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Shared.Log;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using Color = Robust.Shared.Maths.Color;

namespace Content.Client._Arcane.SwkWebUI;

/// <summary>
/// Captures live SS14 entity sprites (including dynamic beaker liquid layers &amp; colors) AND entity prototype sprites
/// (for vending machines &amp; lathes, globally cached across windows) into in-memory PNGs via Clyde RenderInRenderTarget
/// and asynchronous GPU PBO readback (<see cref="IRenderTarget.CopyPixelsToMemory{T}"/>).
/// </summary>
public sealed partial class SwkSpriteCaptureControl : Control
{
    private static readonly ConcurrentDictionary<string, byte[]> GlobalProtoPngCache = new(StringComparer.Ordinal);

    [Dependency] private IClyde _clyde = default!;
    [Dependency] private IEntityManager _entityManager = default!;
    [Dependency] private IPrototypeManager _prototypeManager = default!;
    [Dependency] private ILogManager _logManager = default!;

    private readonly ISawmill _sawmill;
    private readonly Queue<CaptureRequest> _pendingEntities = new();
    private readonly Queue<string> _pendingProtoIds = new();
    private readonly HashSet<string> _queuedProtoIds = new(StringComparer.Ordinal);
    private readonly List<(string ProtoId, EntityUid TempEntity)> _stagedProtos = [];
    private readonly List<EntityUid> _toDelete = [];
    private readonly HashSet<IRenderTexture> _inflightTargets = [];
    private readonly ConcurrentDictionary<string, byte[]> _entityPngCache = new(StringComparer.Ordinal);

    private SpriteSystem? _spriteSystem;
    private int _versionCounter;
    private bool _disposed;

    public event Action<string, int>? OnEntitySpriteCaptured;
    public event Action<string, int>? OnProtoSpriteCaptured;

    private readonly record struct CaptureRequest(string Key, EntityUid Entity, Direction Direction, SpriteSpecifier? Icon = null);

    public SwkSpriteCaptureControl()
    {
        IoCManager.InjectDependencies(this);
        _sawmill = _logManager.GetSawmill("swk.sprites");
        MouseFilter = MouseFilterMode.Ignore;
        // Keep non-zero 1x1 size so UserInterfaceManager never culls Draw() on this offscreen capture helper.
        MinSize = Vector2.One;
        SetSize = Vector2.One;
        HorizontalAlignment = HAlignment.Left;
        VerticalAlignment = VAlignment.Top;
    }

    public void RequestCapture(string key, EntityUid entity, Direction direction = Direction.South)
    {
        if (_disposed || entity == EntityUid.Invalid || _entityManager.Deleted(entity))
            return;

        _pendingEntities.Enqueue(new CaptureRequest(key, entity, direction));
    }

    public void RequestIcon(string key, SpriteSpecifier icon)
    {
        if (!_disposed)
            _pendingEntities.Enqueue(new CaptureRequest(key, EntityUid.Invalid, Direction.South, icon));
    }

    public void RequestPrototypeCapture(string protoId)
    {
        if (_disposed || string.IsNullOrEmpty(protoId))
            return;

        if (GlobalProtoPngCache.ContainsKey(protoId))
        {
            OnProtoSpriteCaptured?.Invoke(protoId, 1);
            return;
        }

        if (_queuedProtoIds.Add(protoId))
            _pendingProtoIds.Enqueue(protoId);
    }

    public void RemoveSprite(string key)
    {
        _entityPngCache.TryRemove(key, out _);
    }

    public bool TryGetEntityPng(string key, out byte[] pngBytes)
    {
        return _entityPngCache.TryGetValue(key, out pngBytes!);
    }

    public static bool TryGetProtoPng(string protoId, out byte[] pngBytes)
    {
        return GlobalProtoPngCache.TryGetValue(protoId, out pngBytes!);
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);

        if (_disposed)
            return;

        // Clean up temporary prototype entities spawned on the previous frame
        if (_toDelete.Count > 0)
        {
            foreach (var uid in _toDelete)
            {
                if (!_entityManager.Deleted(uid))
                    _entityManager.DeleteEntity(uid);
            }
            _toDelete.Clear();
        }

        if (_pendingProtoIds.Count == 0 || _stagedProtos.Count > 0)
            return;

        _spriteSystem ??= _entityManager.System<SpriteSystem>();

        var batch = 0;
        while (batch < 8 && _pendingProtoIds.TryDequeue(out var protoId))
        {
            if (GlobalProtoPngCache.ContainsKey(protoId))
            {
                OnProtoSpriteCaptured?.Invoke(protoId, 1);
                continue;
            }

            if (!_prototypeManager.HasIndex<EntityPrototype>(protoId))
                continue;

            try
            {
                var temp = _entityManager.Spawn(protoId);
                _spriteSystem.ForceUpdate(temp);
                _stagedProtos.Add((protoId, temp));
                batch++;
            }
            catch (Exception ex)
            {
                _sawmill.Debug($"Skipping client prototype sprite spawn for '{protoId}': {ex.Message}");
            }
        }
    }

    protected override void Draw(IRenderHandle renderHandle)
    {
        base.Draw(renderHandle);

        if (_disposed)
            return;

        _spriteSystem ??= _entityManager.System<SpriteSystem>();

        var processed = 0;
        while (processed < 12 && _pendingEntities.TryDequeue(out var req))
        {
            processed++;
            var key = req.Key;
            void Publish(byte[] png)
            {
                if (_disposed || png.Length == 0)
                    return;

                _entityPngCache[key] = png;
                OnEntitySpriteCaptured?.Invoke(key, ++_versionCounter);
            }

            if (req.Icon != null)
            {
                var texture = _spriteSystem.Frame0(req.Icon);
                BeginCapture(renderHandle, EntityUid.Invalid, Direction.South, Publish, texture.Size, null, texture);
            }
            else
                BeginCaptureEntity(renderHandle, req.Entity, req.Direction, Publish);
        }

        if (_stagedProtos.Count > 0)
        {
            foreach (var (protoId, tempEnt) in _stagedProtos)
            {
                var capturedProtoId = protoId;
                BeginCaptureEntity(renderHandle, tempEnt, Direction.South, png =>
                {
                    if (png.Length == 0)
                        return;

                    GlobalProtoPngCache[capturedProtoId] = png;
                    if (!_disposed)
                        OnProtoSpriteCaptured?.Invoke(capturedProtoId, ++_versionCounter);
                });
                _toDelete.Add(tempEnt);
            }
            _stagedProtos.Clear();
        }
    }

    protected override void ExitedTree()
    {
        base.ExitedTree();
        CleanupTempEntities();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !_disposed)
        {
            _disposed = true;
            CleanupTempEntities();

            foreach (var rt in _inflightTargets)
                rt.Dispose();
            _inflightTargets.Clear();
        }

        base.Dispose(disposing);
    }

    private void CleanupTempEntities()
    {
        foreach (var (_, uid) in _stagedProtos)
        {
            if (!_entityManager.Deleted(uid))
                _entityManager.DeleteEntity(uid);
        }
        _stagedProtos.Clear();

        foreach (var uid in _toDelete)
        {
            if (!_entityManager.Deleted(uid))
                _entityManager.DeleteEntity(uid);
        }
        _toDelete.Clear();
    }

    private void BeginCaptureEntity(
        IRenderHandle renderHandle,
        EntityUid entity,
        Direction direction,
        Action<byte[]> onCaptured)
    {
        if (_entityManager.Deleted(entity))
            return;

        var hasSprite = _entityManager.TryGetComponent<SpriteComponent>(entity, out var spriteComp);
        IconComponent? iconComp = null;
        if (!hasSprite && !_entityManager.TryGetComponent(entity, out iconComp))
            return;

        Vector2i size;
        Texture? iconTexture = null;

        if (hasSprite && spriteComp != null)
        {
            _spriteSystem!.ForceUpdate(entity);
            size = Vector2i.Zero;
            foreach (var layer in spriteComp.AllLayers)
            {
                if (!layer.Visible)
                    continue;
                size = Vector2i.ComponentMax(size, layer.PixelSize);
            }

            if (size.X <= 0 || size.Y <= 0)
                size = new Vector2i(32, 32);
        }
        else
        {
            iconTexture = _spriteSystem!.GetIcon(iconComp!);
            size = iconTexture.Size;
            if (size.X <= 0 || size.Y <= 0)
                return;
        }

        BeginCapture(renderHandle, entity, direction, onCaptured, size, spriteComp, iconTexture);
    }

    private void BeginCapture(
        IRenderHandle renderHandle,
        EntityUid entity,
        Direction direction,
        Action<byte[]> onCaptured,
        Vector2i size,
        SpriteComponent? spriteComp,
        Texture? iconTexture)
    {
        // Preserve the full display area of small standalone textures, e.g. radio job icons.
        var minimum = iconTexture == null ? 32 : 1;
        size = new Vector2i(Math.Clamp(size.X, minimum, 128), Math.Clamp(size.Y, minimum, 128));

        IRenderTexture? rt = null;
        try
        {
            rt = _clyde.CreateRenderTarget(
                size,
                new RenderTargetFormatParameters(RenderTargetColorFormat.Rgba8Srgb),
                name: "swk-sprite");

            var capturedRt = rt;
            _inflightTargets.Add(capturedRt);

            renderHandle.RenderInRenderTarget(capturedRt, () =>
            {
                // Clear parent UI scissor (SwkWebViewHost.RectClipContent) and screen offset transform
                // so the sprite draws dead-center in the offscreen render target.
                renderHandle.SetScissor(null);
                renderHandle.DrawingHandleScreen.SetTransform(Matrix3x2.Identity);

                if (spriteComp != null)
                {
                    var offset = -(spriteComp.Offset * new Vector2(1, -1) * EyeManager.PixelsPerMeter);
                    var center = (Vector2) capturedRt.Size / 2f + offset;
                    renderHandle.DrawEntity(
                        entity,
                        center,
                        Vector2.One,
                        Angle.Zero,
                        overrideDirection: direction,
                        sprite: spriteComp);
                }
                else if (iconTexture != null)
                {
                    var dest = UIBox2.FromDimensions(Vector2.Zero, capturedRt.Size);
                    renderHandle.DrawingHandleScreen.DrawTextureRect(iconTexture, dest);
                }
            }, Color.Transparent);

            // CopyPixelsToMemory uses async GPU PBO fence readback on modern OpenGL drivers:
            // keep the render target alive until the callback executes!
            capturedRt.CopyPixelsToMemory<Rgba32>(image =>
            {
                byte[]? pngBytes = null;
                try
                {
                    using (image)
                    {
                        using var ms = new MemoryStream(1024);
                        image.SaveAsPng(ms);
                        pngBytes = ms.ToArray();
                    }
                }
                catch (Exception ex)
                {
                    _sawmill.Warning($"Failed to encode SWK sprite PNG: {ex.Message}");
                }
                finally
                {
                    _inflightTargets.Remove(capturedRt);
                    capturedRt.Dispose();
                }

                if (pngBytes is { Length: > 0 })
                    onCaptured(pngBytes);
            });
        }
        catch (Exception ex)
        {
            _sawmill.Warning($"Failed to capture SWK sprite for {entity}: {ex.Message}");
            if (rt != null)
            {
                _inflightTargets.Remove(rt);
                rt.Dispose();
            }
        }
    }
}
