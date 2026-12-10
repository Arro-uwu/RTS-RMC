using Robust.Shared.GameStates;

namespace Content.Shared._CM14RTS.AI;

// ── Xeno Role Markers for AI targeting ───────────────────────────────────────
// These lightweight marker components are added to xeno entities by the
// RTSAIXenoRoleTagSystem at round start (or spawned via prototype)
// so the AI Commander can quickly identify unit roles without prototype lookups.

/// <summary>Marks a Xeno as a Hivelord (builder role: weeds, structures).</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class XenoHivelordComponent : Component;

/// <summary>Marks a Xeno as a Runner (fast flanker, high mobility).</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class XenoRunnerComponent : Component;

/// <summary>Marks a Xeno as a Spitter (ranged acid attacks).</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class XenoSpitterComponent : Component;

/// <summary>Marks a Xeno as a Burrower (tunnel builder, underground movement).</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class XenoBurrowerComponent : Component;

/// <summary>Marks a Xeno as a Crusher (armoured charger, frontline breaker).</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class XenoCrusherComponent : Component;

/// <summary>Marks a Xeno as a Carrier (egg/facehugger delivery).</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class XenoCarrierComponent : Component;

/// <summary>Marks a Xeno as a Boiler (long-range acid mortar).</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class XenoBoilerComponent : Component;

/// <summary>Marks a Xeno as the Queen (highest priority target, hive leader).</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class XenoQueenComponent : Component;

// ── Marine Role Markers for AI targeting ──────────────────────────────────────

/// <summary>Marks a Marine as an Engineer (sentry, barricade, fortification).</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class MarineEngineerComponent : Component;

/// <summary>Marks a Marine as a Combat Medic (healer, stimpack).</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class MarineMedicComponent : Component;

/// <summary>Marks a Marine as a Scout / Sniper (overwatch, long-range).</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class MarineSniperComponent : Component;

/// <summary>Marks a Marine as a Squad Leader (FormUp anchor).</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class MarineSquadLeaderComponent : Component;
