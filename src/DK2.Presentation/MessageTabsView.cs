// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data;
using DK2.Data.Media;
using DK2.Data.Model;
using DK2.Simulation;

namespace DK2.Presentation;

/// <summary>One tab on menu39 this frame: the message, its graphic family (1..6), the frame
/// (0 plain, 1 hovered, 2 flashing) and its local x in menu units, slide included.</summary>
public readonly record struct MessageTab(uint MessageId, int Graphic, int Frame, int LocalX);

/// <summary>The message tabs of the bottom bar (menu39) and the message panel they open (menu40),
/// docs/research/message-tabs.md. The opened and dismissed bits are the interface's own, but
/// they live in the queue's record (<see cref="MessageTabState"/>), because a saved game keeps them.</summary>
public sealed class MessageTabsView
{
    /// <summary>The updater looks at only this many of the player's records (0x00423BD0).</summary>
    public const int RecordsExamined = 8;
    public const int SlotWidth = 88;
    /// <summary>The slide-in lasts 64 steps of 10 ms from the record's stamp, 16 units a step.</summary>
    private const int SlideSteps = 64, SlideStart = 1020, SlideStep = 16;

    private readonly PlayerId _viewer;
    private readonly Dictionary<uint, long> _stamps = [];
    private readonly List<MessageTab> _tabs = [];
    private readonly List<uint> _gone = [];
    private readonly Dictionary<uint, PlayerMessage> _live = [];
    private PlayerMessageQueue? _queue;
    private readonly GameDatabase? _database;

    /// <param name="database">Gives types 17 and 18 their creature's speech; without it they
    /// take their table row, which is empty.</param>
    /// <param name="menu">Menu40, shared with the creature query; without it the messages have their own.</param>
    public MessageTabsView(PlayerId viewer, GameDatabase? database = null, DetailsMenu? menu = null)
    {
        _viewer = viewer;
        _database = database;
        _menu = menu ?? new DetailsMenu();
    }

    private readonly DetailsMenu _menu;

    public SoundRequests Sounds { get; } = new SoundRequests();
    public SoundRequests Speech { get; } = new SoundRequests();
    /// <summary>Suppresses automatic speech while retaining the notification and its tab.</summary>
    public void SuppressSpeech(PlayerMessage message)
    {
        if (message.PlayerId == _viewer)
        {
            _heard.Add(message.Id);
        }
    }
    private readonly HashSet<uint> _heard = new HashSet<uint>();
    private readonly bool[] _slidingSlots = new bool[RecordsExamined];
    public IReadOnlyList<MessageTab> Tabs
    {
        get
        {
            return _tabs;
        }
    }

    /// <summary>The message menu40 shows, or null when it is closed, empty or shows a creature query: a copy taken by the
    /// click (0x00424035 to interface +0x16A4, read back at 0x0042438D), so it stays until closed when its record expires.</summary>
    public PlayerMessage? Open
    {
        get
        {
            return _menu.ShowsMessage ? _copy : null;
        }
    }

    /// <summary>Menu33, the objective panel, is open (<see cref="DetailsMenu.ObjectiveOpen"/>).</summary>
    public bool ObjectiveOpen
    {
        get
        {
            return _menu.ObjectiveOpen;
        }
        set
        {
            _menu.ObjectiveOpen = value;
        }
    }

    /// <summary>What menu40 shows in place of the message's text (<see cref="DetailsMenu.LeftText"/>), or null.</summary>
    public string? LeftText
    {
        get
        {
            return _menu.LeftText;
        }
    }

    /// <summary>Whether menu40 shows as the messages' box, empty when no message was ever opened.</summary>
    public bool BoxShown
    {
        get
        {
            return _menu.ShowsMessage;
        }
    }

    private PlayerMessage? _copy;
    private int _openReference;
    /// <summary>A slot index the pointer is over, or -1; set by the host before <see cref="Capture"/>.</summary>
    public int Hovered { get; set; } = -1;

    /// <summary>0x00423BD0 each frame: the first eight of the viewer's records, oldest first, give a
    /// tab while NeedsTab is set and the interface has not dismissed them. Slot n sits at
    /// (n + 1) * 88, or (n + 2) * 88 in multiplayer after the Ally button.</summary>
    public void Capture(WorldState world, long nowMilliseconds)
    {
        Capture(world, nowMilliseconds, new HudVisibility(true, true));
    }

    public void Capture(WorldState world, long nowMilliseconds, HudVisibility visibility)
    {
        if (world is null)
        {
            throw new ArgumentNullException(nameof(world));
        }

        _tabs.Clear();
        _live.Clear();
        bool flashTurn = ((world.CurrentTick.Value + 1) & 1) != 0;   // DK2's turn is our tick plus one (ADR-0119)
        int examined = 0;
        _queue = world.Messages;
        for (int i = 0; i < _queue.Entries.Count; i++)   // by index: a first sight writes the record
        {
            PlayerMessage message = _queue.Entries[i];
            if (message.PlayerId != _viewer)
            {
                continue;
            }

            bool seen = message.Tab.Seen;
            if (!seen)
            {
                message = message with { Tab = message.Tab with { Seen = true, Reference = ReferenceAtPost(world, message) } };
                _queue.SetTab(message.Id, message.Tab);
            }

            _live[message.Id] = message;
            if (_heard.Add(message.Id) && !seen && message.Tab.Reference < -10000
                && message.Kind is not (PlayerMessageKind.ScriptedSpeech or PlayerMessageKind.CreatureIntroduction))
            {
                Speech.Add(new SoundRequest(SoundCategory.Mentor, new SoundId((uint)(-message.Tab.Reference - 9999))));
            }
            // Keep first-observation time while 0x00403E27 skips the HUD update. DK2 stamps
            // insertion (0x004C4600); hiding must not restart that 640 ms window, and a loaded record's is over.
            if (!_stamps.TryGetValue(message.Id, out long stamp))
            {
                _stamps[message.Id] = stamp = seen ? nowMilliseconds - SlideSteps * 10 : nowMilliseconds;
            }

            if (!visibility.ShowNormalHud || examined++ >= RecordsExamined)
            {
                continue;
            }

            if (!message.NeedsTab || message.Tab.Dismissed)
            {
                continue;
            }

            int slot = _tabs.Count;
            long age = (nowMilliseconds - stamp) / 10;
            int x = (slot + (world.GameMode == GameMode.Multiplayer ? 2 : 1)) * SlotWidth
                + (age < SlideSteps ? SlideStart - SlideStep * (int)age : 0);
            bool sliding = age < SlideSteps;
            if (sliding || _slidingSlots[slot])
            {
                Sounds.Add(new SoundRequest(new SoundCategory("gui_message_bar"),
                    new SoundId(!sliding ? 0x322u : _slidingSlots[slot] ? 0x321u : 0x320u), Voice: new SoundVoiceId((uint)slot + 1)));
            }

            _slidingSlots[slot] = sliding;
            int frame = slot == Hovered ? 1 : flashTurn && !message.Tab.Opened ? 2 : 0;
            _tabs.Add(new MessageTab(message.Id, MessageTypeTable.Graphic((int)message.Kind), frame, x));
        }
        _gone.Clear();
        foreach (uint id in _stamps.Keys)
        {
            if (!_live.ContainsKey(id))
            {
                _gone.Add(id);
            }
        }

        foreach (uint id in _gone) { _stamps.Remove(id); }
    }

    /// <summary>A record of the viewer's seen at the last capture, or null.</summary>
    public PlayerMessage? MessageById(uint id)
    {
        return _live.TryGetValue(id, out PlayerMessage message) ? message : null;
    }

    /// <summary>0x00423F50, a left click: the message is opened (its flash stops) and menu40 shows it, or keeps it for
    /// when the creature query it shows is over.</summary>
    public void OpenTab(int slot)
    {
        if ((uint)slot >= (uint)_tabs.Count || !_live.TryGetValue(_tabs[slot].MessageId, out PlayerMessage message))
        {
            return;
        }

        SetTab(message.Tab with { Opened = true }, message.Id);
        _openReference = Reference(message);
        _copy = message;
        _menu.ShowMessage();
    }

    /// <summary>0x00424220, a right click: the tab goes, and menu40 closes if that message was the last it took
    /// (<c>+0x16AF</c>), whatever it shows.</summary>
    public void DismissTab(int slot)
    {
        if ((uint)slot >= (uint)_tabs.Count)
        {
            return;
        }

        uint id = _tabs[slot].MessageId;
        if (_live.TryGetValue(id, out PlayerMessage message))
        {
            SetTab(message.Tab with { Dismissed = true }, id);
        }

        if (_copy?.Id == id)
        {
            _menu.Hide();
        }
    }

    /// <summary>menu40's exit button (0x00424790): dismiss the open message, while its record lasts, and close.</summary>
    public void DismissOpen()
    {
        if (_copy is PlayerMessage open && _live.TryGetValue(open.Id, out PlayerMessage message))
        {
            SetTab(message.Tab with { Dismissed = true }, open.Id);
        }

        _menu.Hide();
    }

    private void SetTab(MessageTabState tab, uint id)
    {
        _live[id] = _live[id] with { Tab = tab };
        _queue?.SetTab(id, tab);
    }

    /// <summary>menu40's tick button: close only.</summary>
    public void CloseOpen()
    {
        _menu.Hide();
    }

    /// <summary>The message's string reference (record <c>+0x0F</c>): its type's row, or for a type
    /// with a variant list the variant its Data1 names.</summary>
    public static int StringReference(PlayerMessage message)
    {
        return message.Kind switch
        {
            PlayerMessageKind.ScriptedSpeech => unchecked(-message.Data1),
            PlayerMessageKind.CreatureIntroduction => unchecked(-message.Data2),
            _ => MessageTypeTable.StringReference((int)message.Kind, message.Data1),
        };
    }

    /// <summary>The reference a tabbed message was given when first seen, as DK2 fixes it at post
    /// (<c>0x004C4600</c>); once its record is gone, the open message's own copy; else
    /// <see cref="StringReference(PlayerMessage)"/>.</summary>
    public int Reference(PlayerMessage message)
    {
        return _live.TryGetValue(message.Id, out PlayerMessage live) ? live.Tab.Reference
            : _copy?.Id == message.Id ? _openReference : StringReference(message);
    }

    /// <summary>Where menu40's goto button sends the view (<c>0x004C4BE0</c>, then <c>0x004C3DC0</c>), in
    /// tiles of DK2's plane, or null when the button hides (<c>0x00424660</c>). By DK2 type: a tile in
    /// Data1/Data2 (1, 3, 11, 12, 29, 38, 47), the tile's centre; a live creature in Data2 (4, 5, 17,
    /// 18, 27) or Data1 (7, 8, 13, 14, 19, 57, 58, 60, 64, 72, 73, 78, 79, 81), its position; a room
    /// (32 to 35, 42, 44, 45 with Data1 below 0xFF; 25, 61, 66), its centre (<c>+0x27</c>, ours
    /// <see cref="RoomInstance.CentreFieldX"/> for the simulation position), Data2 being
    /// ours the room's first slab; 42 carries none in either game (<see cref="PlayerMessageQueue.PostRoom"/>),
    /// so it never shows the button; an object in Data1 (22, 48) or Data2 (26), its position; a tile packed in
    /// Data2, y high (36, 37: <c>0x004C4C31</c>). DK2 also checks a thing's kind (<c>+0x12</c>), which ours does
    /// not. 87 is the fallen player's Heart, Data2 the player. Not built: 85 and 86, which our queue never posts.</summary>
    public (float X, float Y)? Location(WorldState world, in PlayerMessage message)
    {
        if (world is null)
        {
            throw new ArgumentNullException(nameof(world));
        }

        switch ((int)message.Kind)
        {
            case 1: case 3: case 11: case 12: case 29: case 38: case 47:
                return message.Data1 == -1 || message.Data2 == -1 ? null : (message.Data1 + .5f, message.Data2 + .5f);
            case 4: case 5: case 17: case 18: case 27:
                return CreatureAt(world, message.Data2);
            case 7: case 8: case 13: case 14: case 19: case 57: case 58: case 60: case 64: case 72: case 73:
            case 78: case 79: case 81:
                return CreatureAt(world, message.Data1);
            case 32: case 33: case 34: case 35: case 42: case 44: case 45:
                return message.Data1 < 0xFF ? RoomAt(world, message.Data2) : null;
            case 22: case 48:
                return ObjectAt(world, message.Data1);
            case 26:
                return ObjectAt(world, message.Data2);
            case 36: case 37:
                return ((message.Data2 & 0xFFFF) + .5f, (message.Data2 >> 16) + .5f);
            case 87 when _database is not null:
                (ushort heartX, ushort heartY) = ManaRemovalLifecycle.HeartTile(world, _database, new PlayerId((byte)message.Data2));
                return (heartX + .5f, heartY + .5f);
            case 25: case 61: case 66:
                return RoomAt(world, message.Data2);
            default:
                return null;
        }
    }

    /// <summary><see cref="Location"/> worked out at most once a tick for one message, for a host that asks every
    /// frame whether the goto button shows: a room's location is a flood fill (<see cref="RoomIndex.RoomAt"/>). The cache
    /// is keyed on message id and tick only, so one view serves one world.</summary>
    public (float X, float Y)? LocationOncePerTick(WorldState world, in PlayerMessage message)
    {
        if (world is null)
        {
            throw new ArgumentNullException(nameof(world));
        }

        GameTick tick = world.CurrentTick;
        if (_locatedId != message.Id || _locatedTick != tick)
        {
            (_locatedId, _locatedTick, _located) = (message.Id, tick, Location(world, message));
        }

        return _located;
    }

    private uint _locatedId;
    private GameTick _locatedTick;
    private (float X, float Y)? _located;

    private static (float, float)? CreatureAt(WorldState world, int id)
    {
        return world.CreatureById(id) is CreatureState creature
            ? (creature.PosX / (float)DK2.Core.Fp32.One, creature.PosY / (float)DK2.Core.Fp32.One) : null;
    }

    private static (float, float)? ObjectAt(WorldState world, int id)
    {
        if (world.ObjectById(id) is not ObjectState thing)
        {
            return null;
        }

        TilePos at = world.TilePosition(thing.TileIndex);
        return thing.PosX != 0 || thing.PosY != 0
            ? (thing.PosX / (float)DK2.Core.Fp32.One, thing.PosY / (float)DK2.Core.Fp32.One) : (at.X + .5f, at.Y + .5f);
    }

    private (float, float)? RoomAt(WorldState world, int firstSlab)
    {
        if (_database is null || (uint)firstSlab >= (uint)(world.Width * world.Height))
        {
            return null;
        }

        return RoomIndex.RoomAt(world, _database, firstSlab) is RoomInstance room
            ? (room.CentreFieldX + .5f, room.CentreFieldY + .5f) : null;
    }

    /// <summary><c>0x004C4600</c>'s types 17 and 18: <c>-9999 - (base + 1 + complaint)</c>, base the
    /// creature definition's unhappy or angry speech (<c>def+0x6CD</c>/<c>+0x6CF</c>), so Speech
    /// <c>base + complaint</c>. Data1 is the complaint, Data2 the creature; a creature already gone
    /// keeps the row's reference.</summary>
    private int ReferenceAtPost(WorldState world, in PlayerMessage message)
    {
        if (_database is not null && message.Kind == PlayerMessageKind.CreatureLeft
            && _database.Creatures.TryGetValue((byte)message.Data1, out CreatureDef? left))
        {
            return -10000 - left.LeftSpeechId;
        }

        if (_database is null || message.Kind is not (PlayerMessageKind.CreatureUnhappy or PlayerMessageKind.CreatureAngry))
        {
            return StringReference(message);
        }

        if (world.CreatureById((int)message.Data2) is not CreatureState creature
            || !_database.Creatures.TryGetValue(creature.CreatureTypeId, out CreatureDef? definition))
        {
            return StringReference(message);
        }

        int speech = message.Kind == PlayerMessageKind.CreatureUnhappy ? definition.UnhappySpeechId : definition.AngrySpeechId;
        return -9999 - (speech + 1 + (int)message.Data1);
    }
}
