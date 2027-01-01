// SPDX-License-Identifier: AGPL-3.0-or-later
namespace Content.Arcane.Shared.Fishing;

// Pair-local fixture markers contain no permission or serialized runtime state.
// A server must independently bind the exact physical UID, definition and owner.
[RegisterComponent]
public sealed partial class PrivateEmeraldE3TargetComponent : Component;

[RegisterComponent]
public sealed partial class PrivateEmeraldE3TransitComponent : Component;

[RegisterComponent]
public sealed partial class PrivateEmeraldE3CacheComponent : Component;
