// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.Simulation;

public enum PlayerMessageKind : uint
{
    MultiplayerTransfer = 82,
    HeartAttacked = 1,

    /// <summary>Type 2: the recipient's own Heart is destroyed (<c>0x004DA5D0</c>); zero payload. Row
    /// <c>0x2032</c>: fifty seconds, tab, no duplicates. The names of 2, 3, 39 and 40 are ours.</summary>
    HeartDestroyed = 2,

    /// <summary>Type 3: the recipient destroyed another player's Heart (<c>0x004DA776</c>); Data1 and Data2
    /// are its tile. Row <c>0x2014</c>: twenty seconds, tab, no duplicates.</summary>
    EnemyHeartDestroyed = 3,

    /// <summary>Type 39: the recipient's Heart stands at exactly half its health (<c>0x004D9ADE</c>); zero
    /// payload. Row <c>0x2032</c>: fifty seconds, tab, no duplicates.</summary>
    HeartAtHalf = 39,

    /// <summary>Type 40: as 39, at exactly a tenth (<c>0x004D9AF5</c>).</summary>
    HeartAtATenth = 40,
    TempleOffering = 71,
    CombatStarted = 6,
    CombatPitFightOver = 9,

    /// <summary>Type 13: the first Portal arrival of a type without a level introduction override.</summary>
    CreatureArrived = 13,

    /// <summary>Type 56: an owned creature's device callback runs on foreign territory; zero payload.</summary>
    CreatureBeingTorturedAway = 56,

    /// <summary>Type 14: first arrival with a level introduction; Data1 the creature, Data2 the speech id.</summary>
    CreatureIntroduction = 14,

    /// <summary>Type 21: retained trigger speech; Data1 the one-based level speech id.</summary>
    ScriptedSpeech = 21,

    /// <summary>Type 12: work brought down a Solid, Ownable tile of the recipient's that another
    /// player's worker was working (<c>0x0045313E</c>); Data1 and Data2 are the tile. Row
    /// <c>0x2032</c>: fifty seconds, tab, no duplicates. The name is ours.</summary>
    WallBreached = 12,

    /// <summary>Type 17: a creature's anger band rose to unhappy (<c>0x00478B80</c>); Data1 is the
    /// wrapper's <see cref="AngerComplaint"/>, Data2 the creature. Row <c>0x2032</c>: fifty
    /// seconds, tab, no duplicates, so one unexpired 17 per player stands for every creature.</summary>
    CreatureUnhappy = 17,

    /// <summary>Type 18: the band rose to angry; otherwise as <see cref="CreatureUnhappy"/>.</summary>
    CreatureAngry = 18,
    CreatureLeft = 20,

    /// <summary>Type25: Library furniture cannot admit a book or Special; Data1 is the room tag.</summary>
    LibraryStorageUnavailable = 25,

    /// <summary>Type 52: Data1 is the warning stage 1–4 (subtable <c>0x006A0610</c>).</summary>
    LowManaWarning = 52,

    /// <summary>Type 53: Data1 3 is a creature chosen for removal; 5 is possession ended for
    /// want of mana, posted by <c>0x004C10E0</c> (subtable <c>0x006A0638</c>).</summary>
    ManaShortfall = 53,

    /// <summary>Type 47: an Alarm trap's shot (process 12, <c>0x004AE120</c>); Data1 and Data2 are the
    /// shot's tile. Row <c>0x2032</c>: fifty seconds, tab, no duplicates.</summary>
    AlarmRaised = 47,

    /// <summary>Type 55: training the keeper cannot pay for. Both Training hooks pass Data1 5,
    /// a 240-second row of subtable <c>0x006A0690</c>. The other rows last 20 seconds: 1 is a wage no
    /// room holds gold for, at most once in 120 seconds (<see cref="PlayerState.NoGoldPostedUntil"/>); 2 a
    /// room drag beyond the keeper's money. 6, a door or trap beyond it, has no row
    /// (<see cref="PlayerMessageQueue.BlueprintUnpaidVariant"/>).</summary>
    TrainingUnpaid = 55,

    /// <summary>Type 15: a Portal is due and a creature would come, but the keeper is at its creature limit with
    /// fewer than two Portals (<c>0x004DC46F</c>); zero payload. Row <c>0x21A4</c>: 420 seconds, tab, no
    /// duplicates. The names from here to 87 are ours.</summary>
    PortalAtCreatureLimit = 15,

    /// <summary>Type 16: as 15 with two Portals or more.</summary>
    PortalsAtCreatureLimit = 16,

    /// <summary>Type 19: a rebel changed sides, to the keeper it left (<c>0x00475156</c>); Data1 the creature.
    /// Row <c>0x6032</c>: fifty seconds, tab, duplicates allowed.</summary>
    CreatureRebelled = 19,

    /// <summary>Type 60: a creature was put in the Prison of a keeper not allied with its own, to its own keeper
    /// (<c>0x004731D5</c>); Data1 the creature. Row <c>0x20F0</c>: 240 seconds, tab, no duplicates.</summary>
    CreatureImprisoned = 60,

    /// <summary>Type 64: a prisoner found no food, to the Prison's keeper (<c>0x00473711</c>); Data1 the
    /// creature. Row as 60.</summary>
    PrisonerHungry = 64,

    /// <summary>Type 66: a jail break let a creature out, to the Prison's keeper (<c>0x004E2F93</c>,
    /// <c>0x004E30CC</c>); Data1 the room. Row <c>0x203C</c>: sixty seconds, tab, no duplicates.</summary>
    PrisonersReleased = 66,

    /// <summary>Type 72: a Graveyard raised a creature, to its keeper (<c>0x004DD99E</c>); Data1 the creature.
    /// Row <c>0x6032</c>: fifty seconds, tab, duplicates allowed.</summary>
    GraveyardRaised = 72,

    /// <summary>Type 88, a list (<c>0x006A0990</c>) of eight spoken remarks for a player none of whose creatures is
    /// discontent (<c>0x004B9E9D</c>), Data1 1 to 8: 20 seconds, duplicates allowed, no default. This name and the next two are ours.</summary>
    ContentRemark = 88,

    /// <summary>Type 90: five minutes in, the one-shot Reaper spell is available (<c>0x004B9CFC</c>). Row
    /// <c>0x2032</c>: fifty seconds, tab, no duplicates.</summary>
    OneShotReaperReady = 90,

    /// <summary>Type 95: a Reaper's keeper is short of Mana, once ever (<c>0x004B9C6B</c>). Row as 90.</summary>
    ReaperManaLow = 95,

    /// <summary>Type 98: the Saturday-night dance begins (<c>0x0050A8CA</c>). Row <c>0x20F0</c> (<c>0x006A0ED4</c>): 240
    /// seconds, tab, no duplicates, so the other turns of 00:58:00 add nothing.</summary>
    SaturdayDance = 98,

    /// <summary>Type 87: another player's Heart fell in a skirmish or multiplayer game (<c>0x004DA64A</c>); Data1
    /// one of four lines, Data2 the player it fell to. Row <c>0xE000</c>, list <c>0x006A0AD8</c>: 20 seconds,
    /// duplicates allowed, no default.</summary>
    RivalHeartFell = 87,

    /// <summary>Type 5: a hero party's member of type 21, the King, was made (<c>0x0051A27C</c>), to every
    /// player; Data1 1, Data2 the creature. The names from here to 49 are ours.</summary>
    KingArrived = 5,

    /// <summary>Type 22: research put a new spell's book on a shelf (<c>0x004E1032</c>); Data1 the book. Row
    /// <c>0x200A</c>: ten seconds, tab, no duplicates.</summary>
    SpellResearched = 22,

    /// <summary>Type 23: research upgraded a spell (<c>0x004E0F60</c>); Data1 the spell, 1 to 13 (subtable
    /// <c>0x0069FFB0</c>, 20 seconds, no default row).</summary>
    SpellUpgraded = 23,

    /// <summary>Type 24: the list has nothing left to research (<c>0x004C30CB</c>); zero payload. Row
    /// <c>0x601E</c>: thirty seconds, tab, duplicates allowed.</summary>
    ResearchFinished = 24,

    /// <summary>Type 26: the Workshop made a crate (<c>0x004F540E</c>); Data1 its object type, Data2 the crate
    /// (subtable <c>0x006A0838</c>, 30 seconds, no default row).</summary>
    ItemManufactured = 26,

    /// <summary>Type 36: a hero knocked down the only room of its type (<c>0x00497F7D</c>); Data1 the room
    /// type, Data2 the tile, y in the high word (subtable <c>0x006A02B8</c>).</summary>
    OnlyRoomDestroyed = 36,

    /// <summary>Type 37: as 36 while the keeper has another room of the type (<c>0x006A0348</c>).</summary>
    RoomDestroyed = 37,

    /// <summary>Type 46: the recipient's pay day has come (<c>0x004BE1E3</c>); zero payload. Row
    /// <c>0x2032</c>: fifty seconds, tab, no duplicates.</summary>
    PaydayStarted = 46,

    /// <summary>Type 48: a Special lies on a tile that became the recipient's (<c>0x00450078</c>); Data1 the
    /// object. Row <c>0x200A</c>: ten seconds, tab, no duplicates.</summary>
    SpecialClaimed = 48,

    /// <summary>Type 49: the recipient used a Special (<c>0x004A3FC0</c>); Data1 its variant (subtable
    /// <c>0x006A05A0</c>, 20 seconds); duplicates allowed.</summary>
    SpecialUsed = 49,

    /// <summary>Type 57: a creature of the recipient's was converted in another keeper's Torture
    /// Chamber, posted to the old owner before the owner changes (<c>0x004F2827</c>); Data1 the
    /// creature. Row <c>0x20F0</c>: 240 seconds, tab, no duplicates. The name is ours.</summary>
    CreatureConvertedAway = 57,

    /// <summary>Type 58: the recipient's Torture Chamber converted a creature, posted to the new
    /// owner (<c>0x004F2883</c>); Data1 the creature. Row <c>0x601E</c>: 30 seconds, tab,
    /// duplicates allowed. The name is ours.</summary>
    CreatureConverted = 58,

    /// <summary>Type 59: torture reward 11, the reveal (<c>0x004F27C5</c>), after 97. Row <c>0x201E</c>:
    /// 30 seconds, tab, no duplicates. The names of 59, 96 and 97 are ours.</summary>
    InformationReveal = 59,

    /// <summary>Type 96: a torture reward from 3 to 10, an information-panel row, after 97.</summary>
    InformationUnlocked = 96,

    /// <summary>Type 97: any torture reward, to the chamber's keeper (<c>0x004F2779</c>), posted first.</summary>
    InformationLearned = 97,

    /// <summary>Type 65: a starved prisoner rose as the Prison's creature, to the Prison's keeper
    /// (<c>0x004E3205</c>); zero payload. Row <c>0x203C</c>: sixty seconds, tab, no duplicates, so one
    /// unexpired 65 stands for every rise in that minute. The name is ours.</summary>
    PrisonerRoseAsSkeleton = 65,

    /// <summary>Type 62: the Prison's lock toggle (<c>0x004E3680</c>) shut it, to the Prison's owner
    /// (<c>0x004E3705</c>); zero payload. Row <c>0x603C</c>: sixty seconds, tab, duplicates allowed.
    /// The name is ours.</summary>
    PrisonLocked = 62,

    /// <summary>Type 63: the same toggle opened it (<c>0x004E375A</c>), as 62.</summary>
    PrisonUnlocked = 63,

    /// <summary>Type 32: a room taken from a non-neutral owner, to the new owner; Data1 the room type,
    /// Data2 the room (subtable <c>0x006A0060</c>, <see cref="PlayerMessageQueue.OwnershipLifetimeSeconds"/>).</summary>
    RoomCaptured = 32,

    /// <summary>Type 33: as 32 when the old owner was the neutral player (<c>0x006A00F8</c>).</summary>
    NeutralRoomCaptured = 33,

    /// <summary>Type 34: a room under attack, to its owner; Data1 the room type, Data2 the room
    /// (<c>0x006A0190</c>, 30 seconds).</summary>
    RoomAttacked = 34,

    /// <summary>Type 35: a room lost, to its old owner (<c>0x006A0220</c>); duplicates allowed.</summary>
    RoomLost = 35,

    /// <summary>Type 41: the keeper has no room of the type in Data1 and needs one (subtable
    /// <c>0x006A03D8</c>).</summary>
    RoomNeeded = 41,

    /// <summary>Type 42: every room of the type in Data1 is full (subtable <c>0x006A04B8</c>).</summary>
    RoomFull = 42,

    /// <summary>Type 43: a room of the type in Data1 has space and no route (subtable <c>0x006A0528</c>).</summary>
    RoomUnreachable = 43,

    /// <summary>Type 44: a reached, full room of the type in Data1 whose <c>+0xA3</c> is zero (no
    /// fitting furniture or no interior tile, by type), Data2 the room (subtable <c>0x006A08E0</c>).
    /// The name is ours; the message's text is unread.</summary>
    RoomUnequipped = 44,

    /// <summary>Type 45: a reached room of the type in Data1 with no storage position (a Library's
    /// shelves, <c>0x004E1AC0</c>) whose <c>+0xA3</c> is set, Data2 the room (subtable
    /// <c>0x006A08C8</c>: Library and Workshop, 120 seconds). The name is ours.</summary>
    RoomStorageFull = 45,

    /// <summary>Type 99: 41's twin with one string for every row (subtable <c>0x006A0448</c>, 41's
    /// lifetimes): a Mistress's missing Torture Chamber (<c>0x004F2B80</c>). The name is ours.</summary>
    RoomWanted = 99,

    /// <summary>Type 69: a quick save was loaded, to the local player (<c>0x0050FCF7</c>, its only post); zero payload. Row
    /// <c>0x6032</c>: fifty seconds, tab, duplicates allowed. The name is ours.</summary>
    QuickSaveLoaded = 69,

    /// <summary>Type 84: a creature could not route to the Call to Arms flag
    /// (<c>0x00455DA0</c>, <c>0x004778E0</c>); fifty seconds, tab, no duplicates.</summary>
    CallToArmsUnreachable = 84,

    /// <summary>Type 73: a Casino jackpot, Data1 the winner (<c>0x004D6AA0</c>); fifty seconds, tab, no
    /// duplicates. The names of 73 to 91 are ours; their texts are unread (casino.md §11).</summary>
    CasinoJackpot = 73,

    /// <summary>Type 75: more than two of a Casino's occupants are drunk (state 146).</summary>
    CasinoDrinking = 75,

    /// <summary>Type 76: repeated slapping of an unpaid jackpot winner; zero payload.</summary>
    JackpotWinnerSlapped = 76,

    /// <summary>Type 77: a jackpot winner cannot collect: no route to a Treasury (155) or too little
    /// gold (157).</summary>
    JackpotUnpaid = 77,

    /// <summary>Type 89, a variant list (<c>0x006A09D8</c>) of 27 spoken remarks, 20 seconds each, duplicates allowed,
    /// no default. 10 and 27 are <see cref="PlayerMessageQueue.TenMistressesVariant"/> and <see cref="PlayerMessageQueue.TwentyImpsVariant"/>, 11 a Casino
    /// with more than ten drunks (state 146). The name is ours.</summary>
    MentorRemark = 89,

    /// <summary>Type 91: a jackpot winner's deadline ran out (<c>0x004D6A40</c>).</summary>
    JackpotMissed = 91,
}

public readonly record struct PlayerMessage(
    uint Id, PlayerId PlayerId, PlayerMessageKind Kind, int Data1, int Data2,
    uint Age, uint Timeout, bool NeedsTab, bool Handled)
{
    /// <summary>The interface's own part of the record.</summary>
    public MessageTabState Tab { get; init; }

    /// <summary>The room type a room message (41 to 43) carries in Data1; null for any other kind.</summary>
    public RoomTypeId? Room
    {
        get
        {
            return PlayerMessageQueue.IsRoomMessage(Kind) || PlayerMessageQueue.IsOwnershipMessage(Kind)
        ? (RoomTypeId)Data1 : null;
        }
    }

    internal void HashInto(ref Hash64 hash)
    {
        hash.Add(Id); hash.Add(PlayerId.Value); hash.Add((uint)Kind);
        hash.Add(Data1); hash.Add(Data2); hash.Add(Age); hash.Add(Timeout);
        hash.Add(NeedsTab); hash.Add(Handled);
    }
}

/// <summary>What the recipient's interface keeps in a message's record, as DK2 does: the bits at <c>+0x2A</c>
/// (4 dismissed, 8 opened) and the string reference at <c>+0x0F</c>. No packet writes them and no rule reads
/// them, so they are saved (<c>0x004C42E0</c>) and never hashed.</summary>
/// <param name="Seen">Ours: the interface has met the record, so it has been spoken and its slide has begun. DK2
/// does both at the post; its slide stamp at <c>+0x2C</c> counts Windows' uptime, so after a load the slide is over.</param>
/// <param name="Reference">The string reference taken when the record was first seen; meaningless until then.</param>
public readonly record struct MessageTabState(bool Seen, bool Opened, bool Dismissed, int Reference);

/// <summary>The shared retained queue: the two combat position messages, the mood pair, the
/// room-ownership family, mana pressure, room needs, Alarm, scripted speech and first arrivals.
/// Any unsupported kind, or a subtype its table lacks, is refused.</summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/computer-keeper-messages.md")]
public sealed partial class PlayerMessageQueue
{
    public const int Capacity = 256;
    private readonly List<PlayerMessage> _entries = new List<PlayerMessage>();
    private uint _nextId = 1;
    internal uint NextMessageId
    {
        get
        {
            return _nextId;
        }
    }

    public PlayerMessageQueue()
    {
        Entries = _entries.AsReadOnly();
    }

    public IReadOnlyList<PlayerMessage> Entries { get; }

    /// <summary>Kinds whose table flag bit 15 is set: the lifetime comes from a subtype row
    /// selected by Data1, and a duplicate must match Data1 as well as recipient and kind.</summary>
    public static bool HasSubtypes(PlayerMessageKind kind)
    {
        return kind is PlayerMessageKind.MultiplayerTransfer or PlayerMessageKind.LowManaWarning or PlayerMessageKind.ManaShortfall
            or PlayerMessageKind.TrainingUnpaid or PlayerMessageKind.MentorRemark or PlayerMessageKind.TempleOffering
            or PlayerMessageKind.KingArrived or PlayerMessageKind.SpellUpgraded or PlayerMessageKind.ItemManufactured
            or PlayerMessageKind.SpecialUsed or PlayerMessageKind.RivalHeartFell
            or PlayerMessageKind.ContentRemark || IsRoomDestroyedMessage(kind)
        || IsRoomMessage(kind) || IsOwnershipMessage(kind);
    }

    /// <summary>36 and 37, whose subtables (<c>0x006A02B8</c>, <c>0x006A0348</c>) list 32's types without the Portal (3),
    /// 20 seconds each, and a named default row.</summary>
    public static bool IsRoomDestroyedMessage(PlayerMessageKind kind)
    {
        return kind is PlayerMessageKind.OnlyRoomDestroyed or PlayerMessageKind.RoomDestroyed;
    }

    /// <summary>26's rows (<c>0x006A0838</c>): the crates of the shipped traps and doors.</summary>
    private static bool IsListedCrate(int objectTypeId)
    {
        return objectTypeId is 5 or (>= 36 and <= 44) or (>= 52 and <= 57) or 92;
    }

    /// <summary>The variant a wage that no room holds gold for posts 55 with (<c>0x004724C6</c>).</summary>
    public const int NoGoldVariant = 1;

    /// <summary>The variant a room drag beyond the keeper's money posts 55 with (<c>0x004C7078</c>).</summary>
    public const int DragUnpaidVariant = 2;

    /// <summary>The two lines of 89 a player hears once ever: ten Dark Mistresses (<c>0x004DCCC8</c>) and twenty
    /// Imps (<c>0x004AD9E9</c>).</summary>
    public const int TenMistressesVariant = 10, TwentyImpsVariant = 27;

    /// <summary>The variant a door or trap beyond the keeper's money posts 55 with (<c>0x004C365F</c>,
    /// <c>0x004C3A01</c>). Its list has no row 6, so it takes the default line, which writes neither the variant nor a
    /// lifetime (<c>0x004C4881</c>): the kind's own is 0, so the record is spoken, is gone at the next sweep and is
    /// never a duplicate.</summary>
    public const int BlueprintUnpaidVariant = 6;

    /// <summary>The room-ownership family 32 to 35, whose subtables share one shape.</summary>
    public static bool IsOwnershipMessage(PlayerMessageKind kind)
    {
        return kind is PlayerMessageKind.RoomCaptured or PlayerMessageKind.NeutralRoomCaptured
            or PlayerMessageKind.RoomAttacked or PlayerMessageKind.RoomLost;
    }

    /// <summary>The lifetime of a 32 to 35 subtype row: room types 1 to 4, 6 to 17, 22 and 287 at 20
    /// seconds, 34's without 287 at 30. Null for a type off the table, which takes the terminator's
    /// nonzero string and timeout zero, so the record lasts until the next sweep.</summary>
    public static int? OwnershipLifetimeSeconds(PlayerMessageKind kind, int room)
    {
        bool listed = room is 1 or 2 or 4 or (>= 6 and <= 17) or 22
            || (room == 3 && !IsRoomDestroyedMessage(kind))
            || (room == 287 && kind != PlayerMessageKind.RoomAttacked);
        return !listed ? null : kind == PlayerMessageKind.RoomAttacked ? 30 : 20;
    }

    /// <summary>A 32 to 35 message as the producers post it: the room type and the room.</summary>
    public PlayerMessage? PostOwnership(WorldState world, byte recipient, PlayerMessageKind kind, RoomTypeId room, int roomTag)
    {
        if (!IsOwnershipMessage(kind))
        {
            throw new ArgumentOutOfRangeException(nameof(kind), kind, "Not a room-ownership message.");
        }

        return Post(world, recipient, kind, (int)room, roomTag);
    }

    public static bool IsRoomMessage(PlayerMessageKind kind)
    {
        return kind is PlayerMessageKind.RoomNeeded or PlayerMessageKind.RoomFull or PlayerMessageKind.RoomUnreachable
            or PlayerMessageKind.RoomUnequipped or PlayerMessageKind.RoomStorageFull or PlayerMessageKind.RoomWanted;
    }

    /// <summary>A room message as the producers post it: the room type in Data1; zero in Data2, or
    /// for 44 and 45 the room (ours: its first slab's tile).</summary>
    public PlayerMessage? PostRoom(WorldState world, byte recipient, PlayerMessageKind kind, RoomTypeId room, int roomTag = 0)
    {
        if (!IsRoomMessage(kind))
        {
            throw new ArgumentOutOfRangeException(nameof(kind), kind, "Not a room message.");
        }

        bool tagged = kind is PlayerMessageKind.RoomUnequipped or PlayerMessageKind.RoomStorageFull;
        return Post(world, recipient, kind, (int)room, tagged ? roomTag : 0);
    }

    /// <summary>The lifetime in seconds of a room message's subtype row: the rows of <c>0x006A03D8</c>
    /// (41), <c>0x006A04B8</c> (42) and <c>0x006A0528</c> (43), eight bytes each (subtype, seconds,
    /// string). Null for a type the table does not list.</summary>
    public static int? RoomLifetimeSeconds(PlayerMessageKind kind, RoomTypeId room)
    {
        return (kind, (int)room) switch
        {
            (PlayerMessageKind.RoomNeeded, 1) => 420,
            (PlayerMessageKind.RoomNeeded, 2 or 4) => 180,
            (PlayerMessageKind.RoomNeeded, 11 or 14) => 600,
            (PlayerMessageKind.RoomNeeded, 6 or 7 or 9 or 10 or 12 or 13 or 15 or 16) => 300,
            (PlayerMessageKind.RoomFull, 1 or 4) => 240,
            (PlayerMessageKind.RoomFull, 2) => 90,
            (PlayerMessageKind.RoomFull, 6 or 7 or 9 or 10 or 11 or 12 or 13 or 14 or 15 or 16) => 300,
            (PlayerMessageKind.RoomUnreachable, 11 or 12) => 360,
            (PlayerMessageKind.RoomUnreachable, 1 or 2 or 3 or 4 or 6 or 7 or 9 or 10 or 13 or 14 or 15 or 16) => 300,
            (PlayerMessageKind.RoomUnequipped, 1 or 2 or 4) => 120,
            (PlayerMessageKind.RoomUnequipped, 6 or 7 or 9 or 10 or 11 or 12 or 13 or 14 or 15 or 16) => 240,
            (PlayerMessageKind.RoomStorageFull, 6 or 10) => 120,
            (PlayerMessageKind.RoomWanted, 1) => 420,
            (PlayerMessageKind.RoomWanted, 2 or 4) => 180,
            (PlayerMessageKind.RoomWanted, 11 or 14) => 600,
            (PlayerMessageKind.RoomWanted, 6 or 7 or 9 or 10 or 12 or 13 or 15 or 16) => 300,
            _ => null,
        };
    }

    public PlayerMessage? Post(WorldState world, byte recipient, PlayerMessageKind kind, int data1, int data2)
    {
        // 41 or 99 for a Graveyard passes the player's +0xF4E word (0x004C5530) only while it is
        // clear, and a new record sets it (0x004C5650): once a player a level (Q544).
        bool graveyardWanted = kind is PlayerMessageKind.RoomNeeded or PlayerMessageKind.RoomWanted
            && data1 == (int)RoomTypeId.Graveyard;
        uint timeout = kind switch
        {
            PlayerMessageKind.MultiplayerTransfer when data1 is 6 or 7 => (uint)SimulationTiming.TicksFromSeconds(30),
            PlayerMessageKind.TempleOffering when data1 is >= 1 and <= 46 => (uint)SimulationTiming.TicksFromSeconds(5),
            PlayerMessageKind.TempleOffering => uint.MaxValue,
            PlayerMessageKind.HeartAttacked => (uint)SimulationTiming.TicksFromSeconds(120),
            PlayerMessageKind.HeartDestroyed or PlayerMessageKind.HeartAtHalf or PlayerMessageKind.HeartAtATenth =>
                (uint)SimulationTiming.TicksFromSeconds(50),
            PlayerMessageKind.EnemyHeartDestroyed => (uint)SimulationTiming.TicksFromSeconds(20),
            PlayerMessageKind.LibraryStorageUnavailable => (uint)SimulationTiming.TicksFromSeconds(300),
            PlayerMessageKind.CombatStarted => 0,
            PlayerMessageKind.CombatPitFightOver => (uint)SimulationTiming.TicksFromSeconds(50),
            PlayerMessageKind.CreatureArrived or PlayerMessageKind.CreatureIntroduction or PlayerMessageKind.ScriptedSpeech =>
                (uint)SimulationTiming.TicksFromSeconds(50),
            PlayerMessageKind.CallToArmsUnreachable or PlayerMessageKind.QuickSaveLoaded => (uint)SimulationTiming.TicksFromSeconds(50),
            PlayerMessageKind.AlarmRaised or PlayerMessageKind.WallBreached => (uint)SimulationTiming.TicksFromSeconds(50),
            PlayerMessageKind.CreatureUnhappy or PlayerMessageKind.CreatureAngry or PlayerMessageKind.CreatureLeft =>
                (uint)SimulationTiming.TicksFromSeconds(50),
            // Both subtables give every listed variant 20 seconds. Warning row 0 names no
            // string, which discards the message; a variant off the table is refused.
            PlayerMessageKind.LowManaWarning when data1 == 0 => uint.MaxValue,
            PlayerMessageKind.LowManaWarning when data1 is >= 1 and <= 4 => (uint)SimulationTiming.TicksFromSeconds(20),
            PlayerMessageKind.ManaShortfall when data1 is >= 1 and <= 5 => (uint)SimulationTiming.TicksFromSeconds(20),
            PlayerMessageKind.TrainingUnpaid when data1 is >= 1 and <= 4 => (uint)SimulationTiming.TicksFromSeconds(20),
            PlayerMessageKind.TrainingUnpaid when data1 == BlueprintUnpaidVariant => 0,
            PlayerMessageKind.TrainingUnpaid when data1 == 5 => (uint)SimulationTiming.TicksFromSeconds(240),
            PlayerMessageKind.CasinoJackpot or PlayerMessageKind.CasinoDrinking or PlayerMessageKind.JackpotUnpaid
                or PlayerMessageKind.JackpotMissed or PlayerMessageKind.JackpotWinnerSlapped => (uint)SimulationTiming.TicksFromSeconds(50),
            PlayerMessageKind.MentorRemark when data1 is >= 1 and <= 27 => (uint)SimulationTiming.TicksFromSeconds(20),
            PlayerMessageKind.CreatureBeingTorturedAway or PlayerMessageKind.CreatureConvertedAway
                or PlayerMessageKind.CreatureImprisoned or PlayerMessageKind.PrisonerHungry
                or PlayerMessageKind.SaturdayDance => (uint)SimulationTiming.TicksFromSeconds(240),
            PlayerMessageKind.PortalAtCreatureLimit or PlayerMessageKind.PortalsAtCreatureLimit => (uint)SimulationTiming.TicksFromSeconds(420),
            PlayerMessageKind.CreatureRebelled or PlayerMessageKind.GraveyardRaised
                or PlayerMessageKind.OneShotReaperReady or PlayerMessageKind.ReaperManaLow => (uint)SimulationTiming.TicksFromSeconds(50),
            PlayerMessageKind.ContentRemark => data1 is >= 1 and <= 8 ? (uint)SimulationTiming.TicksFromSeconds(20) : uint.MaxValue,
            PlayerMessageKind.RivalHeartFell => data1 is >= 1 and <= 4 ? (uint)SimulationTiming.TicksFromSeconds(20) : uint.MaxValue,
            PlayerMessageKind.CreatureConverted => (uint)SimulationTiming.TicksFromSeconds(30),
            PlayerMessageKind.PrisonerRoseAsSkeleton or PlayerMessageKind.PrisonLocked or PlayerMessageKind.PrisonUnlocked
                or PlayerMessageKind.PrisonersReleased => (uint)SimulationTiming.TicksFromSeconds(60),
            PlayerMessageKind.InformationReveal or PlayerMessageKind.InformationUnlocked
                or PlayerMessageKind.InformationLearned => (uint)SimulationTiming.TicksFromSeconds(30),
            // An unlisted room type would take the table's terminator row: discarded for 41 and 43,
            // kept for one sweep for 42. Nothing here posts one, so it is refused.
            _ when IsRoomMessage(kind) && RoomLifetimeSeconds(kind, (RoomTypeId)data1) is int seconds =>
                (uint)SimulationTiming.TicksFromSeconds(seconds),
            // 42's terminator row names a string, so an unlisted room keeps its record until the next sweep.
            PlayerMessageKind.RoomFull or PlayerMessageKind.RoomUnequipped when RoomLifetimeSeconds(kind, (RoomTypeId)data1) is null => 0,
            PlayerMessageKind.KingArrived when data1 is >= 1 and <= 4 => (uint)SimulationTiming.TicksFromSeconds(20),
            PlayerMessageKind.SpellUpgraded when data1 is >= 1 and <= 13 => (uint)SimulationTiming.TicksFromSeconds(20),
            PlayerMessageKind.ItemManufactured when IsListedCrate(data1) => (uint)SimulationTiming.TicksFromSeconds(30),
            // The rows without a default name no string there, which discards the message (0x004C4893).
            PlayerMessageKind.KingArrived or PlayerMessageKind.SpellUpgraded or PlayerMessageKind.ItemManufactured => uint.MaxValue,
            PlayerMessageKind.SpellResearched or PlayerMessageKind.SpecialClaimed => (uint)SimulationTiming.TicksFromSeconds(10),
            PlayerMessageKind.ResearchFinished => (uint)SimulationTiming.TicksFromSeconds(30),
            PlayerMessageKind.PaydayStarted => (uint)SimulationTiming.TicksFromSeconds(50),
            PlayerMessageKind.SpecialUsed when data1 is 2 or (>= 6 and <= 8) or (>= 10 and <= 18) =>
                (uint)SimulationTiming.TicksFromSeconds(20),
            _ when IsOwnershipMessage(kind) || IsRoomDestroyedMessage(kind) =>
                OwnershipLifetimeSeconds(kind, data1) is int lasts ? (uint)SimulationTiming.TicksFromSeconds(lasts) : 0,
            PlayerMessageKind.LowManaWarning or PlayerMessageKind.ManaShortfall or PlayerMessageKind.TrainingUnpaid
                or PlayerMessageKind.RoomNeeded or PlayerMessageKind.RoomFull or PlayerMessageKind.RoomUnreachable =>
                throw new ArgumentOutOfRangeException(nameof(data1), data1, $"No subtype row for {kind}."),
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };
        if (timeout == uint.MaxValue)
        {
            return null;
        }

        if (world.Player(recipient).Status != PlayerStatus.Playing
            || !world.Triggers.NotificationsEnabled && kind is not (PlayerMessageKind.CreatureIntroduction or PlayerMessageKind.ScriptedSpeech
                or PlayerMessageKind.SpecialClaimed or PlayerMessageKind.SpecialUsed))
        {
            return null;
        }

        ref PlayerState player = ref world.Player(recipient);
        if ((graveyardWanted && player.GraveyardWantedPosted) || IsHeldBack(player, kind, data1, world.CurrentTick))
        {
            return null;
        }

        if (kind is not (PlayerMessageKind.TempleOffering or PlayerMessageKind.RoomLost or PlayerMessageKind.MentorRemark or PlayerMessageKind.CreatureConverted or PlayerMessageKind.CombatPitFightOver
            or PlayerMessageKind.PrisonLocked or PlayerMessageKind.PrisonUnlocked or PlayerMessageKind.MultiplayerTransfer or PlayerMessageKind.QuickSaveLoaded
            or PlayerMessageKind.CreatureArrived or PlayerMessageKind.CreatureIntroduction or PlayerMessageKind.ScriptedSpeech
            or PlayerMessageKind.ResearchFinished or PlayerMessageKind.SpecialUsed or PlayerMessageKind.CreatureRebelled
            or PlayerMessageKind.GraveyardRaised or PlayerMessageKind.RivalHeartFell
            or PlayerMessageKind.ContentRemark)
            && Unexpired(recipient, kind, HasSubtypes(kind) ? data1 : null) is PlayerMessage retained)
        {
            return retained;
        }

        // 0x004C46B1: a Prison lock or unlock message, once admitted, first frees every 62 and every 63 the
        // recipient has (0x004C53F0 twice; the table's 0x8000 Data1 rule is clear for both), so only the latest
        // stands. Freed before the new record is taken, as DK2 returns them to its free list. Not built: the
        // local player's queued speech line for a removed message is cancelled (0x005686B0), presentation.
        if (kind is PlayerMessageKind.PrisonLocked or PlayerMessageKind.PrisonUnlocked)
        {
            _entries.RemoveAll(m => m.PlayerId == recipient
                && m.Kind is PlayerMessageKind.PrisonLocked or PlayerMessageKind.PrisonUnlocked);
        }

        if (_entries.Count == Capacity)
        {
            _entries.RemoveAt(0);
        }

        var added = new PlayerMessage(_nextId, recipient, kind, data1, data2, 0, timeout, true, false);
        _nextId = unchecked(_nextId + 1);
        _entries.Add(added);
        if (graveyardWanted)
        {
            player.GraveyardWantedPosted = true;
        }

        HoldBack(ref player, kind, data1, world.CurrentTick);
        return added;
    }

    /// <summary>The deadlines of <c>0x004C5530</c>: a message is refused until the turn has reached its player's.</summary>
    [Dk2Behavior(Confidence.StronglyInferred, "docs/research/functions/004C5530.md")]
    private static bool IsHeldBack(in PlayerState player, PlayerMessageKind kind, int data1, GameTick now)
    {
        return (kind, data1) switch
        {
            (PlayerMessageKind.ManaShortfall, TrapRules.TrapNoManaSubtype) => player.TrapManaPostedUntil > now,
            (PlayerMessageKind.TrainingUnpaid, NoGoldVariant) => player.NoGoldPostedUntil > now,
            (PlayerMessageKind.CasinoDrinking, _) => player.CasinoDrinkingPostedUntil > now,
            (PlayerMessageKind.MentorRemark, TwentyImpsVariant) => player.TwentyImpsPosted,
            (PlayerMessageKind.MentorRemark, TenMistressesVariant) => player.TenMistressesPosted,
            _ => false,
        };
    }

    /// <summary><c>0x004C5650</c>, after a new record only: a refused or repeated post moves no deadline.</summary>
    [Dk2Behavior(Confidence.StronglyInferred, "docs/research/functions/004C5650.md")]
    private static void HoldBack(ref PlayerState player, PlayerMessageKind kind, int data1, GameTick now)
    {
        switch (kind, data1)
        {
            case (PlayerMessageKind.ManaShortfall, TrapRules.TrapNoManaSubtype):
                player.TrapManaPostedUntil = new GameTick(now.Value + SimulationTiming.TicksFromSeconds(300));
                break;
            case (PlayerMessageKind.TrainingUnpaid, NoGoldVariant):
                player.NoGoldPostedUntil = new GameTick(now.Value + SimulationTiming.TicksFromSeconds(120));
                break;
            case (PlayerMessageKind.CasinoDrinking, _):
                player.CasinoDrinkingPostedUntil = new GameTick(now.Value + SimulationTiming.TicksFromSeconds(600));
                break;
            case (PlayerMessageKind.MentorRemark, TwentyImpsVariant):
                player.TwentyImpsPosted = true;
                break;
            case (PlayerMessageKind.MentorRemark, TenMistressesVariant):
                player.TenMistressesPosted = true;
                break;
            default:
                break;
        }
    }

    internal PlayerMessage? Unexpired(byte recipient, PlayerMessageKind kind, int? subtype = null)
    {
        foreach (PlayerMessage message in _entries)
        {
            if (message.PlayerId == recipient && message.Kind == kind && message.Age < message.Timeout
                && (subtype is null || message.Data1 == subtype.Value))
            {
                return message;
            }
        }

        return null;
    }

    internal void Acknowledge(PlayerId player, uint id)
    {
        int index = _entries.FindIndex(m => m.Id == id && m.PlayerId == player);
        if (index >= 0)
        {
            _entries[index] = _entries[index] with { Handled = true };
        }
    }

    /// <summary>The interface writes its part of a record (<c>0x0042404C</c>, <c>0x00424285</c>), with no packet.
    /// A record already gone takes nothing.</summary>
    public void SetTab(uint id, MessageTabState tab)
    {
        for (int i = 0; i < _entries.Count; i++)
        {
            if (_entries[i].Id == id)
            {
                _entries[i] = _entries[i] with { Tab = tab };
                return;
            }
        }
    }

    /// <summary><c>0x004C41E0</c>: ages every record, frees a 17 or 18 whose creature still exists
    /// and has left that band, frees one at its timeout and clears NeedsTab past age 199.</summary>
    internal void Sweep(WorldState world, GameDatabase database)
    {
        for (int i = _entries.Count - 1; i >= 0; i--)
        {
            PlayerMessage message = _entries[i];
            uint age = unchecked(message.Age + 1);
            if (age >= message.Timeout || LeftItsBand(world, database, message))
            {
                _entries.RemoveAt(i);
            }
            else
            {
                _entries[i] = message with { Age = age, NeedsTab = message.NeedsTab && age < 200 };
            }
        }
    }

    /// <summary>DK2 tests the thing its Data2 tag names, when that is a creature: a corpse is
    /// still one, so ours tests any creature record the id names. A creature no longer in the
    /// world leaves the message to its timeout.</summary>
    private static bool LeftItsBand(WorldState world, GameDatabase database, PlayerMessage message)
    {
        CreatureMood band = message.Kind switch
        {
            PlayerMessageKind.CreatureUnhappy => CreatureMood.Unhappy,
            PlayerMessageKind.CreatureAngry => CreatureMood.Angry,
            _ => CreatureMood.Content,
        };
        if (band == CreatureMood.Content || world.CreatureById(message.Data2) is not CreatureState creature)
        {
            return false;
        }

        return CreatureAngerRules.MoodOf(database.CreatureById(creature.CreatureTypeId), creature) != band;
    }

    internal void HashInto(ref Hash64 hash)
    {
        hash.Add(_nextId); hash.Add(_entries.Count);
        foreach (PlayerMessage message in _entries)
        {
            message.HashInto(ref hash);
        }
    }

    internal void Write(BinaryWriter writer)
    {
        writer.Write(_nextId); writer.Write(_entries.Count);
        foreach (PlayerMessage m in _entries)
        {
            writer.Write(m.Id); writer.Write(m.PlayerId.Value); writer.Write((uint)m.Kind);
            writer.Write(m.Data1); writer.Write(m.Data2); writer.Write(m.Age); writer.Write(m.Timeout);
            writer.Write(m.NeedsTab); writer.Write(m.Handled);
            writer.Write(m.Tab.Seen); writer.Write(m.Tab.Opened); writer.Write(m.Tab.Dismissed); writer.Write(m.Tab.Reference);
        }
    }

    internal void Read(BinaryReader reader)
    {
        _nextId = reader.ReadUInt32();
        int count = SaveReader.Count(reader, "retained messages", 34, Capacity);
        _entries.Clear();
        for (int i = 0; i < count; i++)
        {
            _entries.Add(new PlayerMessage(reader.ReadUInt32(), reader.ReadByte(),
                (PlayerMessageKind)reader.ReadUInt32(), reader.ReadInt32(), reader.ReadInt32(),
                reader.ReadUInt32(), reader.ReadUInt32(), reader.ReadBoolean(), reader.ReadBoolean())
            {
                Tab = new MessageTabState(reader.ReadBoolean(), reader.ReadBoolean(), reader.ReadBoolean(), reader.ReadInt32()),
            });
        }
    }
}
