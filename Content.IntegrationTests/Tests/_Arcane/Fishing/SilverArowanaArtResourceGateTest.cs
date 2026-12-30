#nullable enable

using System.Linq;
using System.Security.Cryptography;
using Content.Arcane.Shared.Bitrunning.Prototypes;
using Content.Client.Sprites;
using Content.Goobstation.Shared.Fishing.Components;
using Content.IntegrationTests.Fixtures;
using Content.Shared.EntityTable;
using Content.Shared.EntityTable.EntitySelectors;
using Robust.Client.GameObjects;
using Robust.Client.ResourceManagement;
using Robust.Shared.Serialization.Markdown.Mapping;
using Robust.Shared.Serialization.Markdown.Sequence;
using Robust.Shared.Serialization.Markdown.Value;

namespace Content.IntegrationTests.Tests._Arcane.Fishing;

/// <summary>One exact original state of a shared public South American atlas, with only the closed physical identity and no catch exposure.</summary>
public sealed class SilverArowanaArtResourceGateTest : GameTest
{
    private const string CandidateId = "ArcaneFishSilverArowana";
    private static readonly ResPath RelativeRsi = new("_Arcane/Objects/Specific/Fishing/maku_maku_last_resident_fish.rsi");
    [SidedDependency(Side.Client)] private IResourceCache _resources = default!;

    private static readonly Dictionary<string, string> Admitted = new(StringComparer.Ordinal)
    {
        [CandidateId] = "silver_arowana",
    };

    private static readonly (string File, string Sha256)[] ExactFiles =
    [
        ("silver_arowana.png", "14DA4C15EBB0E00D2BA59B0E0C87F4591ACB24904CE2BBFD7BA1833737CC8E6F"),
        ("meta.json", "9FE43FF409938D5D30243E74BED04D9B031F14F26656DA05F8CDB8B72AF5C6E4"),
    ];

    [Test]
    public async Task OriginalStateHasExactlyOneClosedPhysicalIdentity()
    {
        await Client.WaitAssertion(() =>
        {
            var path = SpriteSystem.TextureRoot / RelativeRsi;
            foreach (var (file, sha) in ExactFiles)
            {
                using var stream = _resources.ContentFileRead(path / file);
                Assert.That(Convert.ToHexString(SHA256.HashData(stream)), Is.EqualTo(sha), file);
            }

            var rsi = _resources.GetResource<RSIResource>(path, useFallback: false).RSI;
            Assert.That(rsi.Path, Is.EqualTo(path));
            Assert.That(rsi.Size, Is.EqualTo(new Vector2i(32, 32)));
            foreach (var name in Admitted.Values)
            {
                Assert.That(rsi.TryGetState(name, out var state), Is.True, name);
                Assert.That(state!.RSI, Is.SameAs(rsi), name);
                Assert.That(state.Size, Is.EqualTo(new Vector2i(32, 32)), name);
                Assert.That(state.DelayCount, Is.EqualTo(1), name);
                Assert.That(state.Icons, Has.Length.EqualTo(1), name);
                Assert.That(state.Icons[0], Has.Length.EqualTo(1), name);
                Assert.That(state.Frame0.Size, Is.EqualTo(new Vector2i(32, 32)), name);
            }

            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var proto in CProtoMan.EnumeratePrototypes<EntityPrototype>())
            {
                var admitted = Admitted.TryGetValue(proto.ID, out var expectedState);
                Assert.That(IsCandidate(CProtoMan, proto.ID), Is.EqualTo(admitted), proto.ID);
                var states = SelectedSpriteStates(CProtoMan, proto).ToArray();
                if (!admitted)
                {
                    Assert.That(states, Is.Empty, $"Unapproved selected state alias: {proto.ID}");
                    continue;
                }

                Assert.That(proto.Abstract, Is.False, proto.ID);
                Assert.That(proto.Parents, Does.Contain("BaseFish"), proto.ID);
                seen.Add(proto.ID);
                Assert.That(states, Is.EquivalentTo(new[] { expectedState }), proto.ID);
                Assert.That(PrototypeSpriteHelpers.EnumerateRsiPaths(CProtoMan, proto).Any(IsArtRsi),
                    Is.True, proto.ID);
                var data = CProtoMan.GetPrototypeData(proto);
                Assert.That(data.TryGetValue("Sprite", out var sprite), Is.True, proto.ID);
                Assert.That(sprite!.TryGet<ValueDataNode>("state", out var state), Is.True, proto.ID);
                Assert.That(state!.Value, Is.EqualTo(expectedState), proto.ID);
                Assert.That(data.TryGetValue("Item", out var item), Is.True, proto.ID);
                Assert.That(item!.TryGet<ValueDataNode>("sprite", out var itemSprite), Is.True, proto.ID);
                Assert.That(IsArtRsi(new ResPath(itemSprite!.Value)), Is.True, proto.ID);
            }
            Assert.That(seen, Is.EquivalentTo(Admitted.Keys));
        });

        await Server.WaitAssertion(() =>
        {
            var tables = SEntMan.System<EntityTableSystem>();
            void AssertNoCandidate(EntityTableSelector? selector, string source)
            {
                foreach (var (leaf, _) in tables.ListSpawns(selector))
                    Assert.That(IsCandidate(SProtoMan, leaf.Id), Is.False, $"Catch exposure: {source}: {leaf.Id}");
            }

            var admittedServers = new HashSet<string>(StringComparer.Ordinal);
            foreach (var proto in SProtoMan.EnumeratePrototypes<EntityPrototype>())
            {
                var admitted = Admitted.ContainsKey(proto.ID);
                Assert.That(IsCandidate(SProtoMan, proto.ID), Is.EqualTo(admitted), proto.ID);
                if (admitted)
                {
                    Assert.That(proto.Abstract, Is.False, proto.ID);
                    admittedServers.Add(proto.ID);
                }
                if (proto.TryComp<FishingSpotComponent>(out var spot, SEntMan.ComponentFactory))
                    AssertNoCandidate(spot.FishList, proto.ID);
            }
            Assert.That(admittedServers, Is.EquivalentTo(Admitted.Keys));
            foreach (var table in SProtoMan.EnumeratePrototypes<EntityTablePrototype>())
                AssertNoCandidate(table.Table, table.ID);
            var live = SEntMan.AllEntityQueryEnumerator<FishingSpotComponent>();
            while (live.MoveNext(out var uid, out var spot))
                AssertNoCandidate(spot.FishList, $"live FishingSpot {uid}");
            foreach (var domain in SProtoMan.EnumeratePrototypes<BitrunningVirtualDomainPrototype>())
            {
                foreach (var closed in new[] { "makumaku", "marron", "amazon" })
                {
                    Assert.That(Normalize(domain.ID).Contains(closed, StringComparison.Ordinal) ||
                        Normalize(domain.MapPath.ToString()).Contains(closed, StringComparison.Ordinal),
                        Is.False, $"No {closed} gameplay domain is enabled by the physical-only specimen.");
                }
            }
        });
    }

    private static bool IsArtRsi(ResPath path) =>
        path == RelativeRsi || path == SpriteSystem.TextureRoot / RelativeRsi;

    private static string Normalize(string value) =>
        string.Concat(value.Where(char.IsLetterOrDigit)).ToLowerInvariant();

    private static bool IsCandidate(IPrototypeManager prototypes, string id)
    {
        if (Admitted.Values.Any(state => Normalize(id).Contains(Normalize(state), StringComparison.Ordinal)))
            return true;
        HashSet<string> visited = new(StringComparer.OrdinalIgnoreCase);
        Queue<string> pending = new();
        pending.Enqueue(id);
        while (pending.TryDequeue(out var current))
        {
            if (string.Equals(current, CandidateId, StringComparison.OrdinalIgnoreCase))
                return true;
            if (!visited.Add(current))
                continue;
            if (prototypes.TryIndex<EntityPrototype>(current, out var prototype) && prototype.Parents is not null)
            {
                foreach (var parentId in prototype.Parents)
                    pending.Enqueue(parentId);
                continue;
            }
            if (!prototypes.TryGetMapping<EntityPrototype>(current, out var mapping) ||
                !mapping.TryGet("parent", out var parents))
                continue;
            if (parents is ValueDataNode parent)
                pending.Enqueue(parent.Value);
            else if (parents is SequenceDataNode sequence)
                foreach (var item in sequence.OfType<ValueDataNode>())
                    pending.Enqueue(item.Value);
        }
        return false;
    }

    // Only the selected state is restricted. Other legitimate species already use this shared atlas.
    private static IEnumerable<string> SelectedSpriteStates(IPrototypeManager prototypes, EntityPrototype prototype)
    {
        if (!prototypes.GetPrototypeData(prototype).TryGetValue("Sprite", out var sprite))
            yield break;
        var baseRsi = PrototypeSpriteHelpers.GetBaseRsiPath(prototypes, prototype);
        if (baseRsi is { } basePath && IsArtRsi(basePath) &&
            sprite.TryGet<ValueDataNode>("state", out var baseState) && Admitted.Values.Contains(baseState.Value))
            yield return baseState.Value;
        if (!sprite.TryGet<SequenceDataNode>("layers", out var layers))
            yield break;
        foreach (var node in layers)
        {
            if (node is not MappingDataNode layer || !layer.TryGet<ValueDataNode>("state", out var layerState) ||
                !Admitted.Values.Contains(layerState.Value))
                continue;
            var layerRsi = layer.TryGet<ValueDataNode>("sprite", out var layerAtlas) &&
                           !string.IsNullOrWhiteSpace(layerAtlas.Value)
                ? new ResPath(layerAtlas.Value)
                : baseRsi;
            if (layerRsi is { } layerPath && IsArtRsi(layerPath))
                yield return layerState.Value;
        }
    }
}
