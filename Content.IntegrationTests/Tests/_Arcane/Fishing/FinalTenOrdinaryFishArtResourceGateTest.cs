#nullable enable

using System.Linq;
using System.Security.Cryptography;
using Content.Client.Sprites;
using Content.Goobstation.Shared.Fishing.Components;
using Content.IntegrationTests.Fixtures;
using Content.Shared.EntityTable;
using Content.Shared.EntityTable.EntitySelectors;
using Robust.Client.GameObjects;
using Robust.Client.ResourceManagement;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Markdown.Value;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._Arcane.Fishing;

/// <summary>
/// Selected final sprite assets must load, with exactly eight isolated physical identities and no catch pool exposure.
/// </summary>
public sealed class FinalTenOrdinaryFishArtResourceGateTest : GameTest
{
    private static readonly ResPath RelativeRsi = new("_Arcane/Objects/Specific/Fishing/final_ten_ordinary_fish.rsi");
    [SidedDependency(Side.Client)] private IResourceCache _resources = default!;

    private static readonly string[] States =
    [
        "african_big_eye_catfish",
        "alligator_gar",
        "burbot",
        "chinook_salmon",
        "crucian_carp",
        "florida_gar",
        "steelhead",
        "striped_marlin",
        "vundu_catfish",
        "wels_catfish",
    ];

    private static readonly Dictionary<string, string> Admitted = new(StringComparer.Ordinal)
    {
        ["ArcaneFishAfricanBigEyeCatfish"] = "african_big_eye_catfish",
        ["ArcaneFishBurbot"] = "burbot",
        ["ArcaneFishChinookSalmon"] = "chinook_salmon",
        ["ArcaneFishCrucianCarp"] = "crucian_carp",
        ["ArcaneFishFloridaGar"] = "florida_gar",
        ["ArcaneFishSteelhead"] = "steelhead",
        ["ArcaneFishVunduCatfish"] = "vundu_catfish",
        ["ArcaneFishWelsCatfish"] = "wels_catfish",
    };

    private static readonly (string File, string Sha256)[] ExactFiles =
    [
        ("african_big_eye_catfish.png", "493D5B4134ABBD53CEB984C3D37BE98CFBD889E0C60C350673BFCB0ECBAF71B0"),
        ("alligator_gar.png", "910928B47987A1E0196BFEB755B9D4770E33E5C0C3273FA8E00F3880598FBE2A"),
        ("burbot.png", "350461D5AE225D3DF1C6542CA5063030FBA9392474B03E2C77D0F819D33C5B94"),
        ("chinook_salmon.png", "5446EEACB753195828DAE7E51F69AC3D0713739D0A1322B7F2333A6FB763B989"),
        ("crucian_carp.png", "06CAE47EB6046BE5A1C6F26CCCA2CD025EB15D1E0FF941B25F83ABE6A51CBAC2"),
        ("florida_gar.png", "CA783FAB940DEA5D1D04461F80496DB439FC6A3B66E412BB71156F8268B44A04"),
        ("steelhead.png", "DA179A005FE448E8A2E95666E3846BA6DAACBE6BA81517A5D491327FCC442D35"),
        ("striped_marlin.png", "A193102C5BEE9F87F1467588E0A542B9BEDCBD23B23E8D7F85B6C321750C970A"),
        ("vundu_catfish.png", "73B47DC69E61A50D9E1FFEE89899D963FBC5FD1756A20E798A5778849736FF3C"),
        ("wels_catfish.png", "7D1B22F6DFD0FE0CD46F9114EF8DFC0829B4AFCDF5A281487C75F16ABB74855E"),
        ("meta.json", "C3E39122C54E44491805D3566560E0C800231D4C4C3211FA2CEB17879273B034"),
    ];

    [Test]
    public async Task SelectedArtLoadsAndOnlyEightIsolatedPhysicalIdentitiesAreBound()
    {
        await Client.WaitAssertion(() =>
        {
            var path = SpriteSystem.TextureRoot / RelativeRsi;
            // Bind the actual mounted files to the recovery manifest, not just a similarly named atlas.
            foreach (var (file, sha) in ExactFiles)
            {
                using var stream = _resources.ContentFileRead(path / file);
                Assert.That(Convert.ToHexString(SHA256.HashData(stream)), Is.EqualTo(sha), file);
            }

            var rsi = _resources.GetResource<RSIResource>(path, useFallback: false).RSI;
            Assert.That(rsi.Path, Is.EqualTo(path));
            Assert.That(rsi.Size, Is.EqualTo(new Vector2i(32, 32)));
            Assert.That(rsi.Select(state => state.StateId.Name), Is.EquivalentTo(States));
            foreach (var name in States)
            {
                Assert.That(rsi.TryGetState(name, out var state), Is.True, name);
                Assert.That(state!.RSI, Is.SameAs(rsi), name);
                Assert.That(state.Size, Is.EqualTo(new Vector2i(32, 32)), name);
                Assert.That(state.DelayCount, Is.EqualTo(1), name);
                Assert.That(state.Icons, Has.Length.EqualTo(1), name);
                Assert.That(state.Icons[0], Has.Length.EqualTo(1), name);
                Assert.That(state.Frame0.Size, Is.EqualTo(new Vector2i(32, 32)), name);
            }

            // Every atlas reference must belong to exactly one of the eight approved physical IDs.
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var proto in CProtoMan.EnumeratePrototypes<EntityPrototype>())
            {
                var admitted = Admitted.TryGetValue(proto.ID, out var expectedState);
                if (admitted)
                {
                    Assert.That(proto.Abstract, Is.False, proto.ID);
                    seen.Add(proto.ID);
                }
                Assert.That(IsCandidateId(proto.ID), Is.EqualTo(admitted), proto.ID);
                Assert.That(PrototypeSpriteHelpers.EnumerateRsiPaths(CProtoMan, proto).Any(IsArtRsi),
                    Is.EqualTo(admitted), $"Sprite binding: {proto.ID}");
                var data = CProtoMan.GetPrototypeData(proto);
                var itemReferencesAtlas = false;
                if (data.TryGetValue("Item", out var item) &&
                    item.TryGet<ValueDataNode>("sprite", out var itemSprite) &&
                    !string.IsNullOrWhiteSpace(itemSprite.Value))
                    itemReferencesAtlas = IsArtRsi(new ResPath(itemSprite.Value));
                Assert.That(itemReferencesAtlas, Is.EqualTo(admitted), $"Item binding: {proto.ID}");

                if (admitted)
                {
                    Assert.That(data.TryGetValue("Sprite", out var sprite), Is.True, proto.ID);
                    Assert.That(sprite!.TryGet<ValueDataNode>("state", out var state), Is.True, proto.ID);
                    Assert.That(state!.Value, Is.EqualTo(expectedState), $"State binding: {proto.ID}");
                }
            }
            Assert.That(seen, Is.EquivalentTo(Admitted.Keys));
        });

        await Server.WaitAssertion(() =>
        {
            var tables = SEntMan.System<EntityTableSystem>();
            void AssertNoCandidate(EntityTableSelector? selector, string source)
            {
                foreach (var (leaf, _) in tables.ListSpawns(selector))
                    Assert.That(IsCandidateId(leaf.Id), Is.False, $"Catch exposure: {source}: {leaf.Id}");
            }

            var admittedServers = new HashSet<string>(StringComparer.Ordinal);
            foreach (var proto in SProtoMan.EnumeratePrototypes<EntityPrototype>())
            {
                var admitted = Admitted.ContainsKey(proto.ID);
                Assert.That(IsCandidateId(proto.ID), Is.EqualTo(admitted), proto.ID);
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
        });
    }

    private static bool IsArtRsi(ResPath path) =>
        path == RelativeRsi || path == SpriteSystem.TextureRoot / RelativeRsi;

    private static string Normalize(string value) =>
        string.Concat(value.Where(char.IsLetterOrDigit)).ToLowerInvariant();

    private static bool IsCandidateId(string id) =>
        States.Any(state => Normalize(id).EndsWith(Normalize(state), StringComparison.Ordinal));
}
