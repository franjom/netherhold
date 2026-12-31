// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;

namespace DK2.Data.Model;

/// <summary>Room attraction: which room (and minimum size) lures this creature through the portal.</summary>
public sealed record CreatureAttraction(uint Present, ushort RoomId, ushort RoomSize);

/// <summary>A creature's innate spell slot. <c>Origin</c> is the shot's origin in the creature's frame
/// (the slot record's <c>+6</c>/<c>+0xA</c>/<c>+0xE</c> in memory, combat-spells.md §3): the Warlock's
/// (0, −1761, 1433) is 0.43 tile ahead and 0.35 up.</summary>
public sealed record CreatureSpellSlot(
    byte CreatureSpellId, byte LevelAvailable, Fp32 ShotDelay, byte PlayAnimation,
    int OriginX = 0, int OriginY = 0, int OriginZ = 0);

/// <summary>One art slot's two footstep marks, frame indices in that slot's clip (file +0x1323 + 4 x slot,
/// definition +0x7A3). Zero means none; a zero second mark takes the first (sound-effects-continuous.md section 1).</summary>
public readonly record struct FootstepMarkPair(ushort First, ushort Second)
{
    /// <summary>The mark normalized to the clip's phase (1/4096 of its length), as the animation install does
    /// (<c>0x0048C5D0</c>): the unsigned word shifted left 12 and divided by the clip's frame count.</summary>
    public static int Normalize(ushort mark, ushort frameCount)
    {
        return frameCount == 0 ? 0 : (int)(((uint)mark << 12) / frameCount);
    }
}

/// <summary>Resistance against one attack type (percentage).</summary>
public sealed record CreatureResistance(AttackType AttackType, byte Value);

/// <summary>Weighted job choice used by the mood-driven job tables.</summary>
/// <remarks>Mood and mana are signed 16-bit (<c>0x00492320</c>, Q11); no reader of either is known.</remarks>
public sealed record CreatureJobPreference(JobType Job, short MoodChange, short ManaChange, byte ChancePercent);

/// <summary>Secondary job option with mood/mana effects.</summary>
public sealed record CreatureJobAlternative(JobType Job, short MoodChange, short ManaChange);

/// <summary>
/// Gameplay-relevant creature definition parsed from CREATURES(170) records.
/// Field layout STRONGLY INFERRED from ufdada/dk2-tools creatures_struct.bt, offsets
/// self-validated against the template's own anchors and the 5449-byte record
/// size of the reference Creatures.kwd (docs/research/kwd-creatures.md).
/// Art/animation resources are intentionally reduced to their names — asset
/// resolution goes through DK2.Assets later.
/// </summary>
public sealed record CreatureDef
{
    /// <summary>CREATURES file +0xF56, the bank loaded into definition +0x6E3.</summary>
    public string SoundCategory { get; init; } = string.Empty;

    /// <summary>CREATURES file +0xF76, definition +0x685 (<c>0x00492320</c>, intermediate +0x1366): the surface byte, 1 to 7, the
    /// swing's impact lookup picks the weapon sound by when this creature is struck (sound-effects-combat.md section 5).</summary>
    public byte ImpactKind { get; init; }

    /// <summary>The footstep marks of art slots 0 to <see cref="FootstepMarkCount"/> - 1, CREATURES file +0x1323
    /// (sound-effects-continuous.md section 1). Empty for a hand-built definition.</summary>
    public IReadOnlyList<FootstepMarkPair> FootstepMarks { get; init; } = [];

    /// <summary>The file holds 48 footstep-mark pairs, indexed independently of the exposed art slots.</summary>
    public const int FootstepMarkCount = 48;

    /// <summary>The marks of <paramref name="slot"/>, or none when the slot is past <see cref="FootstepMarks"/>.</summary>
    public FootstepMarkPair FootstepMarksOf(int slot)
    {
        return slot >= 0 && slot < FootstepMarks.Count ? FootstepMarks[slot] : default;
    }

    private byte _baseCreatureId;
    public required string Name { get; init; }
    public required byte CreatureId { get; init; }

    /// <summary>The type DK2's allocator gives a creature of this definition (<c>0x004B7917</c>): the base
    /// archetype for a Unique, else its own.</summary>
    public byte BaseTypeId
    {
        get
        {
            return (Flags & CreatureFlags.IsUnique) != 0 ? _baseCreatureId : CreatureId;
        }
    }

    /// <summary>
    /// The ordinary creature archetype represented by a unique definition
    /// (CREATURES record offset <c>0xD3B</c>); zero for non-unique definitions.
    /// </summary>
    public byte UniqueBaseCreatureId
    {
        get
        {
            return _baseCreatureId;
        }

        init
        {
            _baseCreatureId = value;
        }
    }

    public required CreatureFlags Flags { get; init; }

    /// <summary>
    /// The second flag field (record offset 0x1545). Not <c>required</c>: it
    /// carries four bits, three of them unidentified, and the only one that
    /// decides behaviour today —
    /// <see cref="CreatureFlags2.AvailableViaHeroPortal"/> — is correct to
    /// default off, since a test fixture's invented creature is not something a
    /// Hero Portal generates.
    /// </summary>
    public CreatureFlags2 Flags2 { get; init; }

    /// <summary>Where a creature steps to as it finishes coming out of a portal, relative to the
    /// point it was made at, in 1/4096 tiles: record offset <c>0xE94</c> (x) and <c>0xE98</c> (y),
    /// the first of the eight runtime vectors at <c>+0x6EC</c> (loader <c>0x00493B37</c>) that
    /// state 193 adds (<c>0x00459C20</c>). Not <c>required</c>: zero leaves it where it was made.</summary>
    public int EntranceOffsetX { get; init; }

    /// <summary>The light the creature carries, file 0xD94, definition <c>+0x597</c> (<c>0x00493D16</c>). Eight shipped
    /// records have one; the others are all zero.</summary>
    public KwdLight? Light { get; init; }

    /// <inheritdoc cref="EntranceOffsetX"/>
    public int EntranceOffsetY { get; init; }

    /// <summary>The second runtime vector at <c>+0x6EC</c> (<c>def+0x6F8</c>, record offset <c>0x127B</c>,
    /// copied by the record reader at <c>0x00569B09</c> and the loader at <c>0x00493AAE</c>), in 1/4096
    /// tiles: the Temple's 105 steps <c>−y</c> ahead when a prayer ends (temple-states.md §5).</summary>
    public int PrayerStepX { get; init; }

    /// <inheritdoc cref="PrayerStepX"/>
    public int PrayerStepY { get; init; }

    /// <summary>Runtime vector 2's y component, file offset <c>0x128B</c>, in 1/4096 tiles.
    /// State 257 rotates its negation along the facing before looking for combat.</summary>
    public int GetUpStepY { get; init; }

    /// <summary>Runtime vector 3's y component, file offset <c>0x1297</c>, in 1/4096 tiles. State 216
    /// rotates its negation along the heading when the collapse's action ends (<c>0x00459850</c>).</summary>
    public int DeathFallStepY { get; init; }

    /// <summary>The Entrance animation's frame count and rate (animation block 30, the one
    /// action 49 plays while state 193 waits). Zero when the creature has none, as the Imp.</summary>
    public int EntranceFrames { get; init; }

    /// <inheritdoc cref="EntranceFrames"/>
    public int EntranceFramesPerSecond { get; init; }

    /// <summary>The effect a Portal arrival asks for at its spawn point before the Entrance
    /// animation (<c>Portal_CreateArrival</c> <c>0x004DC9A0</c>, runtime <c>+0x776</c>, file byte
    /// 3894): the creature's own Portal Entrance effect, chained to the Portal Beams. Zero for none.</summary>
    public ushort EntranceEffectId { get; init; }

    /// <summary>The effect a slap creates at the creature (<c>Hand_SlapCreature</c> <c>0x0048B8A0</c>, runtime
    /// <c>+0x772</c>, file <c>+0xF3E</c>): 19, "Slapping a Creature", for most shipped records, 238 for the Imp,
    /// zero for none (the Skeleton, Jack).</summary>
    public ushort SlapEffectId { get; init; }
    /// <summary>The effect the death bookkeeping asks for at the dying creature's position, heading and owner when it counts (<c>Creature_DeathBookkeeping</c>
    /// <c>0x00487C70</c> at <c>0x00487F05</c>, runtime <c>+0x778</c>, file byte 3904): Imp 226, Skeleton 200, Vampire 202, Stone Knight 290. A frozen death asks
    /// effect 260 instead. Zero for none.</summary>
    public ushort DeathEffectId { get; init; }

    /// <summary>The Getup animation's frame count and rate (animation block 27, the one action 53
    /// plays while state 257 waits for it). Zero when the creature has none, as the Horny.</summary>
    public int GetUpFrames { get; init; }

    /// <inheritdoc cref="GetUpFrames"/>
    public int GetUpFramesPerSecond { get; init; }

    /// <summary>The Angry animation (block 9, the one action 41 plays): its file flags and its
    /// frame count and rate. Zero when the creature has none, as the Imp; the loader copies a block
    /// only when its resource is present (<c>0x00492320</c>, <c>0x00504D80</c>). Bit 0 of the flags
    /// is what <c>CreatureDef_HasArt(9)</c> tests in prison state 116, together with the type (Q188).</summary>
    public uint AngryArtFlags { get; init; }

    /// <summary>The Angry block's resource type (block +0x50, 1..8 when the loader keeps it, 0 for
    /// none). <c>0x00504D80</c> ORs <c>type != 0</c> into the runtime bit 0 that state 116 tests.</summary>
    public byte AngryArtType { get; init; }

    /// <inheritdoc cref="AngryArtFlags"/>
    public int AngryFrames { get; init; }

    /// <inheritdoc cref="AngryArtFlags"/>
    public int AngryFramesPerSecond { get; init; }

    public CreatureAnimationTiming KnockdownAnimation { get; init; }
    public CreatureAnimationTiming GetUpAnimation { get; init; }
    public CreatureAnimationTiming KnockdownFallbackAnimation { get; init; }
    public CreatureAnimationTiming GetUpFallbackAnimation { get; init; }
    public CreatureAnimationTiming ReaperSummonAnimation { get; init; }
    public CreatureAnimationTiming ReaperSummonFallbackAnimation { get; init; }

    /// <summary>Art blocks by native slot for actions and ordinary animation selection. The named
    /// properties above view the same blocks. Empty for a hand-built definition.</summary>
    public IReadOnlyList<CreatureAnimationTiming> ArtSlots { get; init; } = [];

    /// <summary>Number of indexed art slots exposed here, including the separate slots 37–41 (0x00492320).</summary>
    public const int ArtSlotCount = 42;

    /// <summary>One art block, or an absent one when the slot is past <see cref="ArtSlots"/>.</summary>
    public CreatureAnimationTiming ArtSlot(int slot)
    {
        return slot >= 0 && slot < ArtSlots.Count ? ArtSlots[slot] : default;
    }

    /// <summary>The alternate art block at file <c>+0x1083</c> (definition <c>+0x46E</c>): the clip
    /// an install swaps in on a 1 from its coin flip when the slot's flags carry <c>0x400</c>
    /// (<c>0x004B37D0</c>). The Imp's is IMP-Idle4; the Goblin's Goblin-Melee2.</summary>
    public CreatureAnimationTiming AlternateArt { get; init; }

    /// <summary>Art 26's name: the normal loader also creates its extra chair descriptor (+0x871).</summary>
    public string TortureChairAlternateArtName { get; init; } = "";

    // Movement / perception
    public required Fp32 Speed { get; init; }
    public required Fp32 RunSpeed { get; init; }
    public required Fp32 ShuffleSpeed { get; init; }

    /// <summary>File <c>+0xEAC</c> (<c>def+0x690</c>): the share of a thing's persistent velocity dropped per turn, over 4096; 327 in every shipped record.</summary>
    public int AirFriction { get; init; }

    public required Fp32 Height { get; init; }
    public required Fp32 EyeHeight { get; init; }

    /// <summary>File <c>+0xDBC</c> (<c>def+0x863</c>): the scale of the possessed view's waddle, the
    /// side-to-side sway and roll of the walk cycle (docs/research/possession-client.md §2).</summary>
    public int FirstPersonWaddle { get; init; }

    /// <summary>File <c>+0xDC0</c> (<c>def+0x867</c>): the scale of the possessed view's vertical bob.</summary>
    public int FirstPersonBob { get; init; }

    /// <summary>File <c>+0xD3D</c> (<c>def+0x86B</c>): how fast the possessed view's walk cycle
    /// runs, in table steps per 50 ms.</summary>
    public byte FirstPersonWalkCycleScale { get; init; }
    public ScreenColourKind PossessionColourKind { get; init; }

    public required Fp32 DistanceCanSee { get; init; }
    public required Fp32 DistanceCanHear { get; init; }
    /// <summary>
    /// Radius used to reveal fog, in fixed-point tile units. All 46 shipped
    /// creatures carry <c>0x6000</c>, exactly six tiles; DKII.EXE reads the
    /// field and compares squared distance to tile centres.
    /// </summary>
    public required Fp32 PerceptionRange { get; init; }

    /// <summary>The steering footprint in 1/4096 tile (KWD <c>0xEA0</c>): half of it, in 16.16,
    /// is the body's separation radius and the weight it adds to a crowd
    /// (docs/research/steering-behaviours.md §5.4).</summary>
    public required Fp32 FootprintRadius { get; init; }

    /// <summary>Size class 1..5 for the separation share table (KWD <c>0xEA8</c> shifted down twelve;
    /// docs/research/navigation-and-steering.md §3.2).</summary>
    public required int SizeClass { get; init; }

    /// <summary>Turn rate in 1/2048 of a turn per game second (KWD <c>0xF20</c>); the loader divides it
    /// by the tick rate, floored at one (docs/research/steering-behaviours.md §5.3).</summary>
    public required ushort TurnRate { get; init; }

    // Vitals / needs
    public required ushort Hp { get; init; }
    public required ushort HpFromChicken { get; init; }
    public required Fp32 HungerRate { get; init; }
    public required byte HungerFill { get; init; }

    /// <summary>File byte <c>0x0F4C</c>, runtime <c>+0x787</c>: summed over a player's creatures to
    /// pick the strongest player for a hero job with no target (<c>0x004BCB20</c>). Imp 10, Dwarf 15,
    /// King Reginald 125, Dark Angel 232. Its name is UNKNOWN; this is its only gameplay reader.</summary>
    public byte Unknown_0F4C { get; init; }
    public required int TimeAwake { get; init; }
    public required int TimeSleep { get; init; }
    public required short OwnLandHealthIncreasePerSecond { get; init; }
    public required ushort DecomposeValue { get; init; }

    // Combat
    public required ushort Fear { get; init; }
    public required ushort Threat { get; init; }
    public required ushort MeleeDamage { get; init; }
    public required ushort SlapDamage { get; init; }
    public required Fp32 MeleeRange { get; init; }
    public required Fp32 MeleeRecharge { get; init; }

    /// <summary>File <c>0xCF9</c>, seconds: how long a melee swing winds up before the blow lands,
    /// the interval the swing's own gate waits on (combat-cadence.md §1, <c>def+0x5CA</c>). Our
    /// name; the shipped one is Q336. Zero on the Imp and every unique record.</summary>
    public required Fp32 MeleeHitDelay { get; init; }
    public required AttackType MeleeAttackType { get; init; }
    public required Fp32 StunDuration { get; init; }
    public required FightStyle FightStyle { get; init; }
    public required IReadOnlyList<CreatureResistance> Resistances { get; init; }
    public required IReadOnlyList<CreatureSpellSlot> Spells { get; init; }
    /// <summary>The possession ability bytes at file F46/F47 (compact definition 673/674).</summary>
    public PossessionAbilityKind PrimaryAbility { get; init; }
    public PossessionAbilityKind SecondaryAbility { get; init; }
    public uint PrimaryAbilityParameter { get; init; }
    public uint SecondaryAbilityParameter { get; init; }
    /// <summary>File 107B, compact 79B: sniper's integral multiplier is the value shifted right twelve.</summary>
    public Fp32 SniperZoom { get; init; }
    // CREATURES F42..F45,1025..1026 and CEC; compact definition 67F..684 and 791.
    public PossessionForegroundKind FirstPersonMelee1 { get; init; }
    public PossessionForegroundKind FirstPersonMelee2 { get; init; }
    public PossessionForegroundKind FirstPersonMelee3 { get; init; }
    public PossessionForegroundKind FirstPersonSpell { get; init; }
    public PossessionForegroundKind FirstPersonPrimary { get; init; }
    public PossessionForegroundKind FirstPersonSecondary { get; init; }
    public ushort FirstPersonFramesPerSecond { get; init; }

    // Economy / work
    public required ushort Pay { get; init; }
    public required ushort MaxGoldHeld { get; init; }
    public required ushort InitialGoldHeld { get; init; }
    public required ushort ExpForNextLevel { get; init; }
    public required ushort ExpPerSecond { get; init; }
    public required ushort ExpPerSecondTraining { get; init; }
    public required ushort ResearchPerSecond { get; init; }
    public required ushort ManufacturePerSecond { get; init; }
    public required ushort ManaGeneratedByPrayerPerSecond { get; init; }
    public required JobClass JobClass { get; init; }

    // Mood / anger thresholds
    public required byte UnhappyThreshold { get; init; }
    public required short AngerNoLair { get; init; }
    public required short AngerNoFood { get; init; }
    public required short AngerNoPay { get; init; }
    public required short AngerNoWork { get; init; }
    public required short AngerSlap { get; init; }
    public required short AngerInHand { get; init; }

    /// <summary>CREATURES record offset <c>0x0FCB</c>, unnamed in the published field list
    /// (<c>unk_28</c>). Its one reader subtracts it from the treatment bucket when a dropped
    /// chicken or gold reaches the creature it was dropped on (hand-drop-earmark.md §8). Zero on
    /// all 46 shipped creatures; what it was meant to be called is Q433.</summary>
    public short DropDeliveryCalm { get; init; }

    public required short TortureHpChange { get; init; }
    public required short TortureMoodChange { get; init; }
    public required Fp32 TortureTimeToConvert { get; init; }

    // Job selection tables
    public required IReadOnlyList<CreatureJobPreference> HappyJobs { get; init; }
    public required IReadOnlyList<CreatureJobPreference> UnhappyJobs { get; init; }
    public required IReadOnlyList<CreatureJobPreference> AngryJobs { get; init; }
    public required IReadOnlyList<JobType> HateJobs { get; init; }
    public required IReadOnlyList<CreatureJobAlternative> AlternativeJobs { get; init; }
    public required IReadOnlyList<CreatureAttraction> Attractions { get; init; }

    // Misc gameplay
    public required Fp32 GuardDuration { get; init; }
    public required Fp32 IdleDuration { get; init; }
    public required Fp32 SlapFearlessDuration { get; init; }
    public required short PossessionManaCost { get; init; }

    /// <summary>File <c>+0xEE4</c> (<c>def+0x760</c>): the per cent of its true squared distance at
    /// which a creeping creature is judged by the combat scans and by a sneak's watchers. 50 on
    /// every shipped creature but the Horned Reaper's 0 (combat-target-selection.md §2).</summary>
    public int CreepingDistancePercent { get; init; }
    public required byte LairObjectId { get; init; }
    /// <summary>The same source byte as UniqueBaseCreatureId (Q528); editing either view updates both.</summary>
    public required byte CloneCreatureId
    {
        get
        {
            return _baseCreatureId;
        }

        init
        {
            _baseCreatureId = value;
        }
    }

    // String table references (localised text)
    public required ushort NameStringId { get; init; }
    public required ushort TooltipStringId { get; init; }
    public required ushort IntroductionStringId { get; init; }
    /// <summary>The type's description, "Firefly.  Scout.  Fighting Style: Flanker." (file <c>0xF38</c>,
    /// runtime <c>def+0x6AC</c>), the status text over the type's Creatures-panel column (<c>0x00494740</c>).</summary>
    public ushort DescriptionStringId { get; init; }
    /// <summary>A special definition's personal name, "Grubb" for Unique Goblin (file <c>0x14DF</c>, copied by
    /// <c>0x00568E30</c> to staging <c>+0x18CF</c> and by <c>0x00492320</c> to runtime <c>def+0x895</c>).
    /// Non-zero only for the thirteen uniques, the three princes and King Reginald. When set it replaces
    /// the name-pool personal name in the status (<c>0x0048D880</c>) and the type name in the popup
    /// (<c>0x0042D4A0</c>), and gates the dead body's %29 (<c>0x004B1740</c>).</summary>
    public ushort SpecialNameStringId { get; init; }
    /// <summary>The first of nine Speech.str lines "has become unhappy because ...", one per
    /// complaint 0..8 (file <c>0xD05</c>, runtime <c>def+0x6CD</c>; message type 17, <c>0x004C4600</c>).
    /// Complaint 9 (General) reads past them into the next creature's first line, as DK2 does.</summary>
    public ushort UnhappySpeechId { get; init; }
    /// <summary>The same for "has become angry" (file <c>0xD07</c>, <c>def+0x6CF</c>; type 18).</summary>
    public ushort AngrySpeechId { get; init; }
    /// <summary>"... has left your Dungeon" (file <c>0xD09</c>, <c>def+0x6D1</c>; type 20).</summary>
    public ushort LeftSpeechId { get; init; }
}
