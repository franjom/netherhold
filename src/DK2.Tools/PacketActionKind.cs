// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

namespace DK2.Tools;

/// <summary>The id of a player action in a DK2 packet, as the handler table at <c>0x006A54B8</c> numbers them
/// (docs/research/game-actions.md section 4). An id missing here has no handler.</summary>
public enum PacketActionKind : uint
{
    /// <summary>The player leaves the game (<c>0x00512930</c>).</summary>
    LeaveGame = 1,

    /// <summary>Possession view choice (<c>0x00514560</c>).</summary>
    SetPossessionView = 20,

    LeavePossession = 21,

    /// <summary>The per-turn stream while possessing (<c>0x005146B0</c>).</summary>
    MovePossessed = 25,

    /// <summary>The possessed creature strikes, casts or shoots (<c>0x00514830</c>).</summary>
    ActPossessed = 26,

    Hypnotise = 27,

    /// <summary>The possessed creature picks up or puts down (<c>0x00516EC0</c>).</summary>
    CarryPossessed = 28,

    ToggleSneak = 29,
    TogglePossessionForm = 30,
    TogglePossessionPrayer = 31,

    /// <summary>Shares a handler with <see cref="NoOp44"/> that only returns 1 (<c>0x005172B0</c>).</summary>
    NoOp32 = 32,

    /// <summary>The possessed creature runs or walks (<c>0x005172C0</c>).</summary>
    RunOrWalkPossessed = 33,

    SetCreeping = 34,

    /// <summary>Changes nothing (<c>0x005169E0</c>).</summary>
    PossessionSpecialNoOp = 36,

    RecruitFollower = 37,
    DismissFollowers = 38,
    SetSniperMode = 39,

    /// <summary>Tag a rectangle for digging (<c>0x005129A0</c>).</summary>
    TagTiles = 40,

    UntagTiles = 41,
    TagGoldVein = 42,
    SetTileTerrain = 43,

    /// <summary>See <see cref="NoOp32"/>.</summary>
    NoOp44 = 44,

    StepGameSpeed = 45,
    SetGameSpeed = 46,
    BuildRoom = 47,

    /// <summary>Sell one tile at once (<c>0x00512890</c>).</summary>
    SellTile = 48,

    /// <summary>Sell a dragged rectangle (<c>0x005128F0</c>).</summary>
    SellRectangle = 49,

    PlaceDoor = 50,
    SellDoor = 51,
    PlaceTrap = 52,
    SellTrap = 53,
    CastSpellAtPlace = 54,
    CastSpellOnCreature = 55,
    CastSpellOnObject = 56,
    PickUpCreature = 57,

    /// <summary>No sender was found (<c>0x005134E0</c>).</summary>
    PickUpSeveral = 58,

    PickUpGold = 59,
    LiftBody = 60,

    /// <summary>Drop what the hand holds (<c>0x00513650</c>).</summary>
    Drop = 61,

    SlapCreature = 62,
    SlapObject = 63,
    SlapTrap = 64,

    /// <summary>Issues a fixed set of the cheats that follow (<c>0x00505830</c>).</summary>
    CheatGrantEverything = 66,

    CheatDepositGold = 67,
    CheatAddMana = 68,
    CheatAllRooms = 69,
    CheatAllTraps = 70,
    CheatAllDoors = 71,
    CheatAllSpells = 72,
    CheatCompleteTraps = 73,
    CheatCompleteDoors = 74,

    /// <summary>Reveals the map on the issuing machine only (<c>0x00505D70</c>).</summary>
    RevealMap = 75,

    CheatHeartInvulnerable = 76,

    /// <summary>Clears the word at <c>+0x445</c> of creatures (<c>0x00505DD0</c>).</summary>
    CheatClearCreatureWord445 = 77,

    CheatCreaturesToLevelTen = 78,
    CheatKillHeroes = 79,
    CheatKillNeutralCreatures = 80,
    CheatKillOtherKeepersCreatures = 81,

    /// <summary>Issues 79 to 81 (<c>0x00505F80</c>).</summary>
    CheatKillOthersCreatures = 82,

    CheatDestroyOtherHearts = 83,
    CheatWinGame = 84,
    CheatLoseGame = 85,
    ActivateSpecial = 88,
    WindowFocusChanged = 92,
    ToggleDoorLock = 93,
    QuickSave = 100,
    QuickLoad = 101,
    LoadLevel = 102,
    PickUpCounterGold = 105,
    SetRescuePriority = 106,
    PullCasinoLever = 113,
    PressGuiButton = 114,
    OfferAlliance = 118,
    GiveGold = 119,
    GiveMana = 120,
    RevealPlayersTiles = 121,
    BreakAlliance = 122,
    MakeAlliance = 123,
    TogglePrison = 124,

    /// <summary>Leave the game, with another argument (<c>0x00512940</c>).</summary>
    LeaveGameWithArgument = 125,

    CancelCallToArms = 129,

    /// <summary>A click on the My Pet Dungeon level indicator (<c>0x00514320</c>).</summary>
    StepLevelIndicator = 130,

    CarryOnAfterResult = 134,
    OfferSpellToTemple = 135,

    /// <summary>The possessed creature opens a Prison (<c>0x00514420</c>).</summary>
    OpenPossessedPrison = 136,

    FrightenPossessed = 137,
}
