// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

namespace DK2.Data.Model;

/// <summary>
/// The verified gameplay fields from one 579-byte TRAPS(130) record.
/// Runtime fields are mapped through the loader in docs/research/traps.md.
/// </summary>
public sealed record TrapDef
{
    /// <summary>The editor name stored in the record's first 32 bytes.</summary>
    public required string Name { get; init; }

    /// <summary>The stable record id; the shipped table contains 1 through 16.</summary>
    public required byte TrapId { get; init; }

    /// <summary>Keeper strength contribution; record +0x1EA, descriptor +0x8C.
    /// See computer-keeper-threat.md section 2.</summary>
    public ushort Threat { get; init; }

    /// <summary>Initial health of a placed trap.</summary>
    public required ushort Health { get; init; }

    /// <summary>Gold price shown by the original manual and stored in the record.</summary>
    public required ushort GoldCost { get; init; }

    /// <summary>The crate object a Workshop makes for this trap (ADR-0203): every shipped trap with a
    /// crate matches its own crate object here. 0 when it has none.</summary>
    public byte CrateObjectId { get; init; }

    /// <summary>Workshop manufacture work required to produce the trap.</summary>
    public required ushort ManufactureRequired { get; init; }

    /// <summary>Id of the SHOTS record emitted by this trap, or zero for entries which emit no
    /// shot.
    /// <para><b>A record id, not a row index, and the two differ by one.</b> SHOTS carries its own
    /// id byte at <c>+0xBE</c>, running 1..65 across the 65 shipped records, and every trap's value
    /// matches one of them: Gas Trap 58 is <i>Gas Trap Cloud</i>, Boulder Trap 26 is <i>Boulder</i>,
    /// Jack In The Box 64 is <i>Jack In The Box</i>. Index the table by row instead and Gas Trap
    /// fires <i>Lightning Trap Shot</i>. Asserted in
    /// <c>DoorsAndTrapsDefinitionsOnRealDataTests</c>; SHOTS parses into definitions keyed by this
    /// id.</para></summary>
    public required byte ShotTypeId { get; init; }

    /// <summary>Standing mana drain measured per game second, or zero.</summary>
    public required ushort ManaUpkeepPerSecond { get; init; }

    public uint Flags { get; init; }
    public byte TriggerType { get; init; }
    public int RangeTiles { get; init; }
    public int RechargeSecondsRaw { get; init; }
    public int ChargeSecondsRaw { get; init; }
    public int ThreatSecondsRaw { get; init; }
    public int ManaCostToFire { get; init; }
    public int ShotData1 { get; init; }
    public int ShotData2 { get; init; }
    public int ShotOffsetX { get; init; }
    public int ShotOffsetY { get; init; }
    public int ShotOffsetZ { get; init; }
    public short HealthGain { get; init; }

    /// <summary>Text.str id of the trap's name, record offset 0x208, runtime <c>def+0xA8</c>
    /// (loader <c>0x004AA440</c>); the hover status <c>0x004A9B70</c> and popup <c>0x0042D4A0</c> read it.</summary>
    public ushort NameStringId { get; init; }

    /// <summary>Text.str id of the workshop panel's description, record offset 0x1FC, runtime <c>def+0xAA</c> (<c>0x004AA97E</c>).</summary>
    public ushort DescriptionStringId { get; init; }

    /// <summary>The trap's height in 12.12, record offset 0x1C4, runtime <c>def+0xA0</c>: how far its status icon is lifted (<c>0x005955C0</c>).</summary>
    public ushort Height { get; init; }

    /// <summary>The status icon's picture, the fourth art resource (record offset 0x11C, runtime <c>def+0x1B</c>), as
    /// <c>Gui\Moods\...</c>; empty when the record has none.</summary>
    public string StatusIcon { get; init; } = string.Empty;

    /// <summary>The fifth art resource (record offset 0x170, runtime <c>def+0x51</c>), which a shot installs
    /// (<c>0x004A8314</c>): its type, 6 for an animated mesh.</summary>
    public byte FiringArtType { get; init; }

    /// <summary>An animated firing mesh's frame count; other types keep other data there.</summary>
    public ushort FiringFrames { get; init; }

    /// <summary>Its frames a second.</summary>
    public ushort FiringFramesPerSecond { get; init; }

    /// <summary>The sound category every sound of this trap is requested in: the 32-byte name at record offset
    /// <c>0x20F</c> (<c>TRAP_GAS</c> ...), runtime <c>def+0xB0</c> (loader <c>0x004AA440</c>). Empty for the Magic Door and
    /// the spare door, which have none.</summary>
    public string SoundCategory { get; init; } = string.Empty;

    /// <summary>Record byte <c>0x22F</c>, runtime <c>def+0xBF</c> (loader <c>0x004AA440</c>, intermediate <c>+0x2D7</c>): the surface byte the
    /// swing's impact lookup (<c>0x004998A0</c>) picks the weapon sound by when this trap is struck.</summary>
    public byte ImpactKind { get; init; }

    /// <summary>Optional death effect id from record offset <c>0x1F8</c>; zero means no effect.</summary>
    public ushort DeathEffectId { get; init; }

    /// <summary>Record offset <c>0x1F4</c>, runtime <c>+0xB7</c>: the effect asked for when the keeper cannot pay
    /// the shot's mana (traps.md); zero means none.</summary>
    public ushort NoManaEffectId { get; init; }
}
