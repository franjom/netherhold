// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System;
using System.Collections.Generic;
using DK2.Assets;
using DK2.Core;
using DK2.Data.Model;
using DK2.Pathfinding;
using DK2.Simulation;
using DK2.Simulation.Commands;
using DK2.Simulation.Systems;

namespace DK2.Presentation;

/// <summary>
/// One tile, as a renderer needs it: where it is, what to draw there, and the
/// few state bits a player can see.
/// </summary>
public readonly struct TileView
{
    public TileView(
        TilePos position,
        AssetRef ground,
        AssetRef furniture,
        PlayerId ownerPlayerId,
        bool tagged,
        bool solid,
        int goldHeld,
        int healthPermille,
        RoomWalls walls = default,
        TerrainPieces pieces = default,
        TerrainPieceKeys? pieceKeys = null,
        bool explored = true,
        bool hasDoor = false,
        PieceSet roomFloor = default,
        RoomPieceKeys? roomKeys = null,
        PieceSet bed = default,
        TerrainPieceKeys? bedKeys = null,
        LiquidSurface surface = LiquidSurface.None,
        TerrainLightColour ambientTint = default,
        TerrainLightColour quarterAmbientTint = default,
        bool scanned = false,
        ClassicPointLight? pointLight = null,
        AssetRef sightFogOverlay = default,
        byte sightFogOpacity = 0,
        int faceTexture = -1,
        bool redHighlighted = false,
        AssetRef extraRoomPiece = default)
    {
        Position = position;
        FaceTexture = faceTexture;
        Ground = ground;
        Furniture = furniture;
        OwnerPlayerId = ownerPlayerId.Value;
        Tagged = tagged;
        RedHighlighted = redHighlighted;
        Solid = solid;
        GoldHeld = goldHeld;
        HealthPermille = healthPermille;
        Walls = walls;
        Pieces = pieces;
        PieceKeys = pieceKeys;
        Explored = explored;
        HasDoor = hasDoor;
        RoomFloor = roomFloor;
        ExtraRoomPiece = extraRoomPiece;
        RoomKeys = roomKeys;
        Bed = bed;
        BedKeys = bedKeys;
        Surface = surface;
        AmbientTint = ambientTint;
        QuarterAmbientTint = quarterAmbientTint;
        Scanned = scanned;
        PointLight = pointLight;
        SightFogOverlay = sightFogOverlay;
        SightFogOpacity = sightFogOpacity;
    }

    public TilePos Position { get; }

    /// <summary>The terrain's own asset: a mesh for a wall, a texture for a floor.</summary>
    public AssetRef Ground { get; }

    /// <summary>
    /// The room's furniture, when this tile is part of a room; empty otherwise.
    /// Separate from <see cref="Ground"/> because a room is paved ground plus the
    /// things standing on it, and selling takes the second and leaves the first.
    /// </summary>
    public AssetRef Furniture { get; }

    /// <summary>Who holds it. 0 is unowned: ground that cannot be owned shows 0, though the
    /// simulation gives it to the neutral player (ADR-0362).</summary>
    public byte OwnerPlayerId { get; }

    /// <summary>Marked for digging by the viewing player. DK2 draws every piece of such a tile, and a
    /// room wall facing it, tinted (128, 128, 200) under an overlay, whatever the terrain or its
    /// owner (tag-highlight.md).</summary>
    public bool Tagged { get; }
    public bool RedHighlighted { get; }

    /// <summary>Whether the terrain fills its tile. A renderer needs this before it has a mesh.</summary>
    public bool Solid { get; }

    /// <summary>Gold sitting in this tile (a treasury tile, a heart tile).</summary>
    public int GoldHeld { get; }

    /// <summary>Health as thousandths of the terrain's maximum, so a renderer can show damage
    /// without knowing the terrain table. An integer, per ADR-0001; 1000 for a terrain with no
    /// meaningful maximum.
    /// <para>DK2 does show wall damage, and shows it by swapping the wall's <i>texture</i> for a
    /// damage-state one — STRONGLY INFERRED from Simon Schreibt's captures
    /// (docs/research/wall-rendering.md), so what this selects are textures, not meshes.</para></summary>
    public int HealthPermille { get; }

    /// <summary>The room wall pieces drawn against this tile's sides; empty off a room
    /// (<see cref="RoomWalls"/>).</summary>
    public RoomWalls Walls { get; }

    /// <summary>The plain terrain pieces this tile draws (<see cref="TerrainPieces"/>); empty on a
    /// room, water, lava or a tile under fog.</summary>
    public TerrainPieces Pieces { get; }

    /// <summary>The keys <see cref="Pieces"/> draws with; null when it is empty.</summary>
    public TerrainPieceKeys? PieceKeys { get; }

    /// <summary>Explored by the viewer (always, with fog off). With <see cref="HasDoor"/>, what the
    /// terrain lattice reads of a tile beyond its terrain, so a change rebuilds the bend.</summary>
    public bool Explored { get; }

    /// <summary>The viewer's permanent perception scan, independent of exploration.</summary>
    public bool Scanned { get; }

    /// <summary>A door stands here, open or not (the lattice's door test).</summary>
    public bool HasDoor { get; }

    /// <summary>The room floor pieces this tile draws (<see cref="PieceSet"/>); empty off a room.</summary>
    public PieceSet RoomFloor { get; }
    public AssetRef ExtraRoomPiece { get; }

    /// <summary>The keys <see cref="RoomFloor"/> and <see cref="Walls"/> draw with; null off a room
    /// and on the one construction not built (the Tile hero gate).</summary>
    public RoomPieceKeys? RoomKeys { get; }

    /// <summary>The water or lava bed under this tile (<c>0x0043E440</c>): a water or lava tile's
    /// own, or a bridge's; empty where none is drawn, as under open water.</summary>
    public PieceSet Bed { get; }

    /// <summary>The liquid's keys, for its bed pieces; null where no liquid lies.</summary>
    public TerrainPieceKeys? BedKeys { get; }

    /// <summary>The liquid surface drawn over this tile: on every water and lava tile, open or
    /// shore, and under a bridge over water but not over lava (room-floors-and-liquids.md §6).</summary>
    public LiquidSurface Surface { get; }

    /// <summary>Added light for whole room pieces and neighbouring room walls (classic-lighting.md).</summary>
    public TerrainLightColour AmbientTint { get; }

    public TerrainLightColour QuarterAmbientTint { get; }

    public ClassicPointLight? PointLight { get; }

    /// <summary>Whether the classic tile fill draws this tile as bright as explored ground: explored, scanned (Sight, the
    /// claim scan) or carrying its own light (owner, 2026-10-21).</summary>
    public bool LitAsExplored
    {
        get
        {
            return Explored || Scanned || PointLight.HasValue;
        }
    }

    public AssetRef SightFogOverlay { get; }
    public byte SightFogOpacity { get; }

    /// <summary>Which of its material's textures a Decay terrain's face takes, or -1 for the first:
    /// the damage stage <see cref="WorldView.DecayStage"/> (a Reinforced Wall's Brick_DECAY3 at 0 to
    /// Brick at 3), or the last frame for a hidden door's ordinary wall faces.</summary>
    public int FaceTexture { get; }

    public bool IsRoom
    {
        get
        {
            return !Furniture.IsEmpty;
        }
    }
}

/// <summary>
/// One creature, as a renderer needs it.
/// </summary>
public readonly struct CreatureView
{
    public CreatureView(
        int id,
        PlayerId ownerPlayerId,
        int posX,
        int posY,
        AssetRef mesh,
        AssetRef animation,
        int goldHeld,
        int height = Fp32.One,
        int meshYaw = 0,
        int pitch = 0,
        int roll = 0,
        int? previousPosX = null,
        int? previousPosY = null,
        bool playsAnimation = false,
        bool animationLoops = true,
        GameTick? animationStartedAt = null,
        Fp32? animationMovementSpeed = null,
        bool animationPaused = false,
        bool animationDeferred = false,
        int? previousHeight = null,
        Fp32? animationInitialMovementSpeed = null,
        bool gemCarrier = false, bool burningRed = false,
        FootstepMarkPair footstepMarks = default, string? soundCategory = null, bool wading = false)
    {
        Id = id;
        FootstepMarks = footstepMarks;
        SoundCategory = soundCategory ?? "";
        Wading = wading;
        GemCarrier = gemCarrier;
        BurningRed = burningRed;
        OwnerPlayerId = ownerPlayerId.Value;
        PosX = posX;
        PosY = posY;
        Mesh = mesh;
        Animation = animation;
        GoldHeld = goldHeld;
        Height = height;
        PreviousHeight = previousHeight ?? height;
        MeshYaw = meshYaw;
        Pitch = pitch;
        Roll = roll;
        PreviousPosX = previousPosX ?? posX;
        PreviousPosY = previousPosY ?? posY;
        PlaysAnimation = playsAnimation;
        AnimationLoops = animationLoops;
        AnimationStartedAt = animationStartedAt;
        AnimationMovementSpeed = animationMovementSpeed;
        AnimationInitialMovementSpeed = animationInitialMovementSpeed;
        AnimationPaused = animationPaused;
        AnimationDeferred = animationDeferred;
    }

    /// <summary>The simulation's creature id. A renderer's object is a view of this and nothing more.</summary>
    public int Id { get; }

    public byte OwnerPlayerId { get; }

    /// <summary>
    /// Drawing point in <see cref="Fp32"/> tile units: usually the simulation position,
    /// with the device offset added for torture. A renderer converts (ADR-0001) —
    /// divide by <see cref="Fp32.One"/> for a tile index, or convert to float for
    /// a world position.
    /// </summary>
    public int PosX { get; }
    public int PosY { get; }

    /// <summary>Draw height and model turns; torture attachment is presentation only.</summary>
    public int Height { get; }
    public int PreviousHeight { get; }
    public int MeshYaw { get; }
    public int Pitch { get; }
    public int Roll { get; }

    public AssetRef Mesh { get; }

    /// <summary>Which animation to play, chosen from the creature's activity.</summary>
    public AssetRef Animation { get; }

    public int PreviousPosX { get; }
    public int PreviousPosY { get; }
    public bool PlaysAnimation { get; }
    public bool AnimationLoops { get; }
    public GameTick? AnimationStartedAt { get; }
    public Fp32? AnimationMovementSpeed { get; }
    public Fp32? AnimationInitialMovementSpeed { get; }
    public bool AnimationPaused { get; }
    public bool AnimationDeferred { get; }
    /// <summary>The native previous heading on a hand drop or its landing; other creature turns remain discrete.</summary>
    public Dk2Angle? PreviousHeading { get; init; }
    /// <summary>An authoritative pose override while a supported simulation action owns the clip; null uses ordinary playback.</summary>
    public CreatureAnimationPose? AnimationPose { get; init; }

    /// <summary>The draw alpha, 255 drawn as it is and 0 not drawn: a Reaper's fade (creature <c>+0x8F</c>) while it
    /// lands, arrives or leaves; every other creature is opaque.</summary>
    public byte Alpha { get; init; } = byte.MaxValue;

    /// <summary>What the creature's 6000-range mesh points give off on each draw (<see cref="HornyFireFeet"/>): fire,
    /// steam on a Water tile, or nothing.</summary>
    public FireFeetKind FireFeet { get; init; }

    /// <summary>Whether each draw gives off effect 262 at the creature's 2000-range mesh points (<see cref="FireyHead"/>):
    /// it burns.</summary>
    public bool HeadFire { get; init; }

    /// <summary>Whether each draw crackles over the creature's points below 2000 because it sits on an Electric Chair
    /// (<see cref="ChairVictimArcs"/>), beside any lightning strike's crackle.</summary>
    public bool ChairCrackle { get; init; }

    /// <summary>What the creature's clip marks for its point trails when it is installed (<see cref="PointTrails"/>).</summary>
    public TrailMarks Trails { get; init; }

    /// <summary>Drawn with a white tint (RenderInfo <c>+0x48..+0x4A</c> = 255): <c>Creature_Construct</c> (<c>0x0048797B</c>) gives
    /// every creature white and <c>Creature_UpdateTimedEffects</c> sets it to black each turn (<c>0x0048E649</c>), but skips
    /// an IsHorny kind (<c>0x0048E187</c>), so only the Horned Reaper keeps it: its draw words start at full light
    /// (measured, campaign-win-sequence.md §6).</summary>
    public bool WhiteTint { get; init; }

    /// <summary>Drawn in the <c>unique_</c> textures (<see cref="UniqueCreatureSkin"/>).</summary>
    public bool UniqueSkin { get; init; }

    /// <summary>The floor height under the creature (<c>0x004545C0</c>, <see cref="FloorHeightRules.At"/>), native units with
    /// the ordinary floor at <c>0x1000</c>: a fire-foot point this high leaves a footprint.</summary>
    public int FloorHeight { get; init; }

    /// <summary>The footstep marks of the clip the creature walks or runs in: its definition's pair for the requested art slot
    /// (1 walking, 2 running, <c>0x0048C5D0</c>), frame indices of the drawn clip; zero when the clip is not a walk or run
    /// (sound-effects-continuous.md section 1).</summary>
    public FootstepMarkPair FootstepMarks { get; }

    /// <summary>The creature's sound category (definition <c>+0x6E3</c>), the one its footsteps are requested in.</summary>
    public string SoundCategory { get; }

    /// <summary>Grounded on water (creature <c>+0x3EA</c> bit 21, <c>0x00488CB2</c>): the footsteps are the wading pair.</summary>
    public bool Wading { get; }

    /// <summary>The Portal Gem's carrier mark (<see cref="CreatureState.GemCarrier"/>, creature
    /// <c>+0x92</c> bit 2): each draw gives off effect 257, Gem dust sparkles, at every mesh control
    /// point 10001 (<see cref="GemDustSparkle"/>).</summary>
    public bool GemCarrier { get; }
    public bool BurningRed { get; }

    /// <summary>What a drawn gem carrier gives off, and where (<c>Render_MeshEffectPoints</c>,
    /// <c>0x005A3AA0</c>, the push at <c>0x005A426B</c>): effect 257 through the view's gated
    /// creator (<c>0x0043A8E0</c> forwarding to <c>0x00440420</c>), heading 0, once per point per
    /// draw; the owner is the render sink's word <c>+0xC</c>, taken as the viewer (its writer is
    /// unread). The rate is DK2's frame rate, whatever that is.</summary>
    public static class GemDustSparkle
    {
        public const ushort EffectId = 257;
        public const uint ControlPoint = 10001;
    }

    /// <summary>Gold in its hands. Visible in DK2 — an imp carrying gold looks like it.</summary>
    public int GoldHeld { get; }

    /// <summary>The tile it is standing in.</summary>
    public TilePos Tile
    {
        get
        {
            return new TilePos(PosX / Fp32.One, PosY / Fp32.One);
        }
    }
}

/// <summary>
/// One object standing on a tile, as a renderer needs it: a bed, a chicken coop,
/// an egg, a pile of gold, a room's pillar.
///
/// <para>Placed as DK2 places it (furniture-placement.md, object-drawing.md): a point
/// in the tile, a height, a heading and a scale. The simulation holds a tile only, so the
/// point is what the placing pass would have chosen; a pile dropped at a random point
/// (gold-on-the-floor.md §7) is drawn at its tile's centre.</para>
/// </summary>
public readonly struct ObjectView
{
    public ObjectView(int id, byte objectTypeId, PlayerId ownerPlayerId, TilePos tile, AssetRef mesh, int goldHeld,
        int posX, int posY, int height, int heading, int scale, int pitch = 0, int roll = 0,
        Fp32? previousPosX = null, Fp32? previousPosY = null, int? previousHeading = null,
        bool playsAnimation = false, GameTick? animationStartedAt = null, bool animationLoops = true,
        int? previousHeight = null, int? previousPitch = null, int? previousRoll = null,
        DungeonHeartVisual? heartVisual = null, byte alpha = 255, KwdLight? light = null, TerrainLightColour addedLight = default,
        Fp32 animationInitialPhase = default, Fp32? texturePhase = null)
    {
        TexturePhase = texturePhase;
        AnimationInitialPhase = animationInitialPhase;
        AddedLight = addedLight;
        Light = light;
        Alpha = alpha;
        Pitch = pitch;
        Roll = roll;
        Id = id;
        ObjectTypeId = objectTypeId;
        OwnerPlayerId = ownerPlayerId.Value;
        Tile = tile;
        Mesh = mesh;
        GoldHeld = goldHeld;
        PosX = posX;
        PosY = posY;
        Height = height;
        Heading = heading;
        Scale = scale;
        PreviousPosX = previousPosX?.Raw ?? posX;
        PreviousPosY = previousPosY?.Raw ?? posY;
        PreviousHeading = previousHeading ?? heading;
        PreviousHeight = previousHeight ?? height;
        PreviousPitch = previousPitch ?? pitch;
        PreviousRoll = previousRoll ?? roll;
        PlaysAnimation = playsAnimation;
        AnimationStartedAt = animationStartedAt;
        AnimationLoops = animationLoops;
        HeartVisual = heartVisual;
    }

    /// <summary>The simulation's object id, stable for the object's whole life; negative for a
    /// decoration the view adds (<see cref="WorldView.Decorations"/>), stable while its room stands.</summary>
    public int Id { get; }

    /// <summary>Position in <see cref="Fp32"/> tile units (<c>+0x1A</c>, <c>+0x1E</c>).</summary>
    public int PosX { get; }

    public int PosY { get; }

    /// <summary>Height in <see cref="Fp32"/> units, ordinary floor at one tile (<c>+0x22</c>).</summary>
    public int Height { get; }

    /// <summary>Heading, 2048 to a full turn, 0 north and <c>0x200</c> east (<c>+0xF4</c>).</summary>
    public int Heading { get; }

    /// <summary>Yaw in the renderer's frame: DK2's row-vector rotation and (x, −z, −y)
    /// conversion give +(heading + half a turn); object-drawing.md §4.</summary>
    public int MeshYaw
    {
        get
        {
            return (Heading + 0x400) & 0x7FF;
        }
    }

    /// <summary>Uniform scale, <see cref="Fp32.One"/> for 1 (RenderInfo <c>+4</c>, <c>+8</c>).</summary>
    public int Scale { get; }

    public int PreviousPosX { get; }
    public int PreviousPosY { get; }
    public int PreviousHeading { get; }
    public int PreviousHeight { get; }
    public int PreviousPitch { get; }
    public int PreviousRoll { get; }
    public bool PlaysAnimation { get; }
    public GameTick? AnimationStartedAt { get; }
    public bool AnimationLoops { get; }

    public Fp32? TexturePhase { get; }
    public Fp32 AnimationInitialPhase { get; }
    public Fp32 DrawHeightOffset { get; init; }

    /// <summary>A still model drawn on its clip's last frame rather than its first: the animation phase words
    /// (<c>+0xD4</c>/<c>+0xD8</c>) at 0xFFF with rate 0, as a locked Prison's bar is placed (<c>0x004E3585</c>).</summary>
    public bool HoldsLastFrame { get; init; }
    public TerrainLightColour AddedLight { get; }
    public KwdLight? Light { get; }
    public DungeonHeartVisual? HeartVisual { get; }

    /// <summary>The texture phase a renderer draws: a Heart's decay phase, else <see cref="TexturePhase"/>.</summary>
    public Fp32? DrawnTexturePhase
    {
        get
        {
            return HeartVisual.HasValue ? HeartVisual.Value.DecayPhase : TexturePhase;
        }
    }

    /// <summary><see cref="Scale"/> in model units, 1 for <see cref="Fp32.One"/>.</summary>
    public float MeshScale
    {
        get
        {
            return Scale / (float)Fp32.One;
        }
    }

    /// <summary>The vertical scale: <see cref="MeshScale"/> times a Heart's <see cref="DungeonHeartVisual.VerticalScale"/>.</summary>
    public float MeshScaleY
    {
        get
        {
            return MeshScale * (HeartVisual?.VerticalScale.Raw ?? Fp32.One) / Fp32.One;
        }
    }

    /// <summary>The model's alpha, 0 to 255 (object <c>+0x8F</c>): 255 but for the local player's
    /// Heart Arches and Big Steps during the Heart's opening sequence (<see cref="HeartIntroRules"/>).</summary>
    public byte Alpha { get; }

    /// <summary>A turn about the model's own X axis, 2048 to a turn (<c>+0x64</c>, RenderInfo
    /// <c>+0x20</c>). DK2 turns a model by this, then <see cref="Roll"/>, then the heading
    /// (<c>0x00580480</c>, object-drawing.md §4).</summary>
    public int Pitch { get; }

    /// <summary>A turn about the model's own Y axis, 2048 to a turn (<c>+0x68</c>, RenderInfo
    /// <c>+0x24</c>).</summary>
    public int Roll { get; }

    /// <summary>Which of the 145 definitions this is.</summary>
    public byte ObjectTypeId { get; }

    /// <summary>Whether its art swaps each material to its last texture while the Hand hovers it
    /// (<see cref="ObjectHoverHighlight.UsesHoverTexture"/>): the gold objects 1, 2 and 3.</summary>
    public bool HoverTexture { get; init; }

    /// <summary>Whether an Electric Chair's pulse is on and its sparks show (<see cref="ChairSparks.Shows"/>).</summary>
    public bool SparksShow { get; init; }

    /// <summary>Whether each draw gives off effect 262 at the object's 2000-range mesh points (<see cref="FireyHead"/>): the
    /// rolling Boulder over lava.</summary>
    public bool HeadFire { get; init; }

    /// <summary>Whose it is. A bed belongs to its sleeper's keeper; a floor pile to nobody.</summary>
    public byte OwnerPlayerId { get; }

    /// <summary>The tile it stands on.</summary>
    public TilePos Tile { get; }

    public AssetRef Mesh { get; }

    /// <summary>
    /// How much gold, when this object is a pile — the object union's
    /// <c>Gold</c> member. Zero for everything else, and a renderer that wants
    /// to know whether it means anything should ask whether the definition is
    /// gold rather than whether this is non-zero: an emptied pile is destroyed,
    /// but a bed's zero is not an empty pile.
    /// </summary>
    public int GoldHeld { get; }
}

/// <summary>Turns simulation state into asset-keyed descriptions a renderer can draw — the whole
/// of the presentation boundary the plan draws in §4.7.
/// <para>It exists rather than each renderer reading <see cref="WorldState"/> itself because every
/// renderer would otherwise repeat the same three decisions — which asset key a terrain implies,
/// which animation an activity implies, how a room's floor differs from its furniture — and a
/// disagreement between them can look like a simulation bug. Godot and the harness's
/// text view consume the same view types.</para>
/// <para><b>Observation only</b>, by convention rather than compiler guarantee: the view types are
/// readonly structs holding copies, but <see cref="WorldState.Tile(int,int)"/> hands out a
/// <c>ref</c>. What holds absolutely is the other direction — the simulation holds no reference to
/// any of this. <b>No caching</b>: a view is built on demand, so it cannot go stale.</para></summary>
public sealed partial class WorldView
{
    private readonly GameDatabase _database;
    private readonly byte _viewingPlayerId;
    private readonly TerrainDef? _fogTerrain;
    private readonly TerrainDef? _scanTerrain;

    /// <summary>
    /// Asset keys per terrain and room id, worked out once. A dictionary rather
    /// than a rebuild per tile because a 61×61 level is 3,721 tiles a frame and
    /// the answer only depends on the id.
    /// </summary>
    private readonly Dictionary<byte, AssetRef> _terrainAssets = [];
    private readonly Dictionary<byte, bool> _terrainSolid = [];
    private readonly Dictionary<byte, AssetRef> _roomFurniture = [];
    private readonly Dictionary<byte, AssetRef> _creatureMeshes = [];
    private readonly Dictionary<byte, AssetRef> _creatureCorpses = [];
    private readonly Dictionary<byte, Dictionary<string, AssetRef>> _creatureAnimations = [];
    private readonly Dictionary<byte, AssetRef> _meleePreviews = [];
    private readonly CreatureTrailMarks _trailMarks;
    private readonly Dictionary<int, (CreatureState Creature, GameTick JoiningTick, GameTick? ExitTick)> _portalPoses = [];
    private readonly List<int> _stalePortalPoseIds = [];
    private WorldState? _portalPoseWorld;
    private GameTick _portalPoseTick;
    private readonly Dictionary<byte, AssetRef> _objectMeshes = [];
    private readonly Dictionary<byte, TerrainPieceKeys> _pieceKeys = [];
    private readonly bool[] _solidById = new bool[256];
    private readonly bool[] _ownWallsById = new bool[256];
    private readonly Dictionary<byte, RoomPieceKeys> _roomKeys = [];
    private readonly Dictionary<byte, RoomPieceKeys> _destroyedHeartKeys = [];
    private readonly Dictionary<byte, RoomPieceKeys> _gemHeartKeys = [];

    // What the floors read of whole rooms, found once a tick (EnsureRooms).
    private readonly HashSet<int> _checkerSlots = [];
    private readonly List<RoomFacts> _roomFacts = [];
    private int[] _roomOf = [];
    private WorldState? _roomsWorld;
    private GameTick _roomsTick;

    /// <summary>
    /// Creates one keeper's view of the world. Player 1 remains the default for
    /// existing single-player front ends; multiplayer callers must select the
    /// keeper whose screen they are producing.
    /// </summary>
    public WorldView(GameDatabase database)
        : this(database, PlayerIds.Good)
    {
    }

    public WorldView(GameDatabase database, PlayerId viewingPlayerId)
    {
        _database = database ?? throw new ArgumentNullException(nameof(database));
        if (viewingPlayerId > TileState.MaxTaggingPlayerId)
        {
            throw new ArgumentOutOfRangeException(nameof(viewingPlayerId));
        }

        _viewingPlayerId = viewingPlayerId.Value;
        _fogTerrain = database.Terrain.Values.FirstOrDefault(t =>
            string.Equals(t.Name, "Fog Of War", StringComparison.OrdinalIgnoreCase));
        _scanTerrain = database.Terrain.Values.FirstOrDefault(t =>
            string.Equals(t.Name, "Claim Scan", StringComparison.OrdinalIgnoreCase));

        foreach (KeyValuePair<byte, TerrainDef> entry in database.Terrain)
        {
            TerrainDef terrain = entry.Value;

            // The same choice AssetCatalogue makes, and it has to be the same:
            // a key the catalogue never lists is a key no converter produces.
            _terrainAssets[entry.Key] = terrain.IsSolid
                ? AssetRef.ForTerrain(terrain.Name, AssetKind.Mesh)
                : AssetRef.ForTerrain(terrain.Name, AssetKind.Texture);
            _terrainSolid[entry.Key] = terrain.IsSolid;
            _pieceKeys[entry.Key] = new TerrainPieceKeys(terrain.Name, terrain.TerrainId == HeroLairTerrainId,
                terrain.TerrainId == ManaVaultTerrainId);
            _solidById[entry.Key] = terrain.IsSolid;
        }

        foreach (KeyValuePair<byte, RoomDef> entry in database.RoomsByTerrain)
        {
            _roomFurniture[entry.Key] = AssetRef.ForRoom(entry.Value.Name, AssetKind.Mesh);
            if (AssetCatalogue.RoomPieceCount(entry.Value) > 0)
            {
                _roomKeys[entry.Key] = new RoomPieceKeys(entry.Value);
            }

            if (entry.Value.TypeId == RoomTypeId.DungeonHeart)
            {
                _minimapHeartTerrain ??= entry.Key;
                _destroyedHeartKeys[entry.Key] = new RoomPieceKeys(entry.Value, destroyedHeart: true);
                _gemHeartKeys[entry.Key] = new RoomPieceKeys(entry.Value, destroyedHeart: true, portalGemCreated: true);
            }
            // Room definition +0x43D bit 3, which the loader sets for these constructions
            // (wall-pieces.md §1): a terrain face against such a room is the room's to draw.
            _ownWallsById[entry.Key] = entry.Value.Construction is TileConstruction.Complete
                or TileConstruction.Normal or TileConstruction.DoubleQuad or TileConstruction.HeroGate
                or TileConstruction.HeroGateFrontEndTile or TileConstruction.HeroGate3By1;
        }

        foreach (KeyValuePair<byte, CreatureDef> entry in database.Creatures)
        {
            _creatureMeshes[entry.Key] = AssetRef.ForCreature(entry.Value.Name, AssetKind.Mesh);
            _creatureCorpses[entry.Key] = AssetRef.ForCreature(entry.Value.Name, AssetKind.Mesh, "dead");
            var animations = new Dictionary<string, AssetRef>(StringComparer.Ordinal);
            foreach (string clip in AssetCatalogue.CreatureAnimations)
            {
                animations[clip] = AssetRef.ForCreature(entry.Value.Name, AssetKind.Animation, clip);
            }

            foreach (string clip in AssetCatalogue.CreatureActionAnimations)
            {
                animations[clip] = AssetRef.ForCreature(entry.Value.Name, AssetKind.Animation, clip);
            }

            foreach (string? role in MovementArtRoles)
            {
                if (role is not null)
                {
                    animations[role] = AssetRef.ForCreature(entry.Value.Name, AssetKind.Animation, role);
                }
            }

            _creatureAnimations[entry.Key] = animations;
            _meleePreviews[entry.Key] = AssetRef.ForCreature(entry.Value.Name, AssetKind.Animation, AssetCatalogue.CreaturePreviewAnimation(5));
        }

        _trailMarks = new CreatureTrailMarks(database);

        _batArt = database.Objects.TryGetValue(BatId, out ObjectDef? bat) ? AssetRef.ForObject(bat.Name, AssetKind.Mesh) : null;
        _chickenArt = database.Objects.TryGetValue(ChickenId, out ObjectDef? chicken)
            ? AssetRef.ForObject(chicken.Name, AssetKind.Mesh) : null;

        foreach (KeyValuePair<byte, ObjectDef> entry in database.Objects)
        {
            _objectMeshes[entry.Key] = AssetRef.ForObject(entry.Value.Name, AssetKind.Mesh);
        }
    }

    private bool _previewing;
    private uint _lastHighlightMilliseconds;
    private bool _highlightPhase;
    public bool TerrainHighlightPhase
    {
        get
        {
            return _highlightPhase;
        }
    }

    public void AdvanceTerrainHighlights(EffectTime time)
    {
        uint now = unchecked((uint)time.Milliseconds);
        if (unchecked(now - _lastHighlightMilliseconds) <= 200)
        {
            return;
        }

        _lastHighlightMilliseconds = now;
        _highlightPhase = !_highlightPhase;
    }
    private bool _previewTagged, _previewOnMinimap;
    private TilePos? _dragTo;
    private int _previewX1, _previewY1, _previewX2, _previewY2;
    private readonly Dictionary<TilePos, (bool Tagged, GameTick AppliesAt)> _queuedTagPreviews = new Dictionary<TilePos, (bool Tagged, GameTick AppliesAt)>();
    private readonly List<TilePos> _completedTagPreviews = new List<TilePos>();

    public void QueueTagPreview(TagTilesCommand command, GameTick appliesAt)
    {
        if (command.PlayerId != _viewingPlayerId)
        {
            return;
        }

        foreach (TilePos position in command.Tiles)
        {
            _queuedTagPreviews[position] = (command.Tagged, appliesAt);
        }

        PreviewVersion++;
    }

    public void AcknowledgeTagPreviews(GameTick completedTick)
    {
        _completedTagPreviews.Clear();
        foreach (KeyValuePair<TilePos, (bool Tagged, GameTick AppliesAt)> entry in _queuedTagPreviews)
        {
            if (entry.Value.AppliesAt <= completedTick)
            {
                _completedTagPreviews.Add(entry.Key);
            }
        }

        foreach (TilePos position in _completedTagPreviews)
        {
            _queuedTagPreviews.Remove(position);
        }

        if (_completedTagPreviews.Count > 0)
        {
            PreviewVersion++;
        }
    }

    /// <summary>
    /// The tag drag in progress, corner to corner, or nulls for none: every Taggable tile inside it
    /// shows as tagged (<see cref="TileView.Tagged"/>), as DK2 shows those inside the bridge
    /// rectangle <c>+0x10..+0x1C</c> (<c>0x0043E860</c>; tag-highlight.md). The tag drag fills it with
    /// the limited rectangle (<c>0x0040B160</c>), a room or sell drag with its own; neither the look nor
    /// the rebuild (<c>0x0043B4DA</c>-<c>0x0043B6E3</c>) asks the tool.
    /// </summary>
    /// <param name="onMinimap">Whether the minimap shows it as tagged too: the tag drag only. DK2's reads the tag bit
    /// (<c>0x004434B0</c>), not the rectangle.</param>
    public void PreviewTags(TilePos? from, TilePos? to, bool tagged = true, bool onMinimap = true)
    {
        _previewOnMinimap = onMinimap;
        bool previewing = from is not null && to is not null;
        if (!previewing)
        {
            if (_previewing)
            {
                PreviewVersion++;
            }

            _previewing = false;
            return;
        }
        TilePos a = from!.Value, b = to!.Value;
        (int x1, int x2) = a.X <= b.X ? (a.X, b.X) : (b.X, a.X);
        (int y1, int y2) = a.Y <= b.Y ? (a.Y, b.Y) : (b.Y, a.Y);
        if (!_previewing || tagged != _previewTagged
            || x1 != _previewX1 || x2 != _previewX2 || y1 != _previewY1 || y2 != _previewY2)
        {
            PreviewVersion++;
        }

        _previewing = true;
        _previewTagged = tagged;
        (_previewX1, _previewX2, _previewY1, _previewY2) = (x1, x2, y1, y2);
    }

    /// <summary>The frame's drag, of tags, a room or a sale, from the input to <see cref="PreviewTags"/>. A room's drag lights
    /// nothing while the pointer is on a tile that can be dug: its arm returns before it fills the rectangle
    /// (<c>0x0040B24B</c>-<c>0x0040B279</c>). Sell's has no such return (<c>0x0040B600</c>).</summary>
    /// <param name="pointed">The tile under the pointer; off the map ours keeps the last one (DK2's pick clamps to the edge there).</param>
    public void PreviewDrag(WorldState world, PlayerInputTranslator input, TilePos? pointed)
    {
        TilePos? tag = input.DragFrom(PlayerToolMode.Hand);
        if ((tag ?? input.DragFrom(PlayerToolMode.BuildRoom) ?? input.DragFrom(PlayerToolMode.SellRoom)) is not TilePos from)
        {
            _dragTo = null;
            PreviewTags(null, null);
            return;
        }

        TilePos to = pointed ?? _dragTo ?? from;
        _dragTo = to;
        if (input.DragFrom(PlayerToolMode.BuildRoom) is not null && HandCursor.ShowsDig(world, _database, to, _viewingPlayerId))
        {
            PreviewTags(null, null);
            return;
        }

        int limit = PlacementCursor.RubberBandLimit(_database);
        TileRectangle area = tag is not null ? PlacementCursor.TagRectangle(from, to, limit) : PlacementCursor.DragRectangle(from, to, limit);
        PreviewTags(new TilePos(area.X0, area.Y0), new TilePos(area.X1 - 1, area.Y1 - 1), input.ExcavationPreviewTagged ?? true,
            tag is not null);
    }

    /// <summary>Climbs each time the tag preview changes, so a presenter can tell without
    /// asking every tile (ADR-0456).</summary>
    public int PreviewVersion { get; private set; }

    private SightRegion? _sightRegion;
    private bool _possessionView;

    public void SetPossessionView(bool enabled)
    {
        if (_possessionView == enabled)
        {
            return;
        }

        _possessionView = enabled;
        PreviewVersion++;
    }

    private bool _translucentWater;

    /// <summary>The Translucent Water option (<c>0x00759AD8</c>): while it is on, open water has a bed.</summary>
    public void SetTranslucentWater(bool enabled)
    {
        if (_translucentWater == enabled)
        {
            return;
        }

        _translucentWater = enabled;
        PreviewVersion++;
    }

    public void SetSightRegion(SightRegion? region)
    {
        if (_sightRegion == region)
        {
            return;
        }

        _sightRegion = region;
        PreviewVersion++;
    }

    public bool ApplySightRegion(in SimEvent simEvent, WorldState world)
    {
        if (simEvent.SightRegion is not SightRegionRequest request || request.Viewer != _viewingPlayerId)
        {
            return false;
        }

        SetSightRegion(new SightRegion(simEvent.Tick, request.Position,
            request.DurationTicks, request.RadiusTiles, world.Width, world.Height));
        return true;
    }

    private bool AdmitsUnexplored(WorldState world, TilePos position)
    {
        return _possessionView || (_sightRegion?.IsVisible(position, world.CurrentTick) ?? false);
    }

    private bool ShowsTag(in TileState tile, TerrainDef terrain, int x, int y, bool minimap = false)
    {
        if (_previewing && (_previewOnMinimap || !minimap) && x >= _previewX1 && x <= _previewX2 && y >= _previewY1 && y <= _previewY2)
        {
            return _previewTagged && (terrain.IsTaggable || tile.IsTaggedBy(_viewingPlayerId));
        }

        if (_queuedTagPreviews.TryGetValue(new TilePos(x, y), out (bool Tagged, GameTick AppliesAt) queued))
        {
            return queued.Tagged && (terrain.IsTaggable || tile.IsTaggedBy(_viewingPlayerId));
        }

        return tile.IsTaggedBy(_viewingPlayerId);
    }

    /// <summary>The minimap class uses the viewer's persisted fog and tag preview,
    /// independently of the temporary 3D Sight of Evil region.</summary>
    public MinimapColourClass MinimapColourAt(WorldState world, INavByteGrid navigation, TilePos position)
    {
        TileState tile = world.Tile(position);
        TerrainDef terrain = _database.TerrainById(tile.TerrainId);
        MinimapTileFlags flags = MinimapTileFlags.None;
        if (ShowsTag(tile, terrain, position.X, position.Y, minimap: true))
        {
            flags |= MinimapTileFlags.DigHighlighted;
        }

        if (!world.FogOfWarEnabled || tile.IsExploredBy(_viewingPlayerId))
        {
            flags |= MinimapTileFlags.Explored;
        }

        if (tile.IsDiscoveredBy(_viewingPlayerId))
        {
            flags |= MinimapTileFlags.Scanned;
        }

        if (NavBytes.IsSolid(navigation.NavByte(position.X, position.Y)))
        {
            flags |= MinimapTileFlags.NavigationSolid;
        }

        return MinimapTileClassifier.Classify(new MinimapTileFacts(terrain,
            _database.RoomByTerrain(tile.TerrainId)?.TypeId, new PlayerId(tile.OwnerPlayerId), flags));
    }

    /// <summary>Every tile, in row order.</summary>
    public IEnumerable<TileView> Tiles(WorldState world)
    {
        if (world is null)
        {
            throw new ArgumentNullException(nameof(world));
        }

        for (int y = 0; y < world.Height; y++)
        {
            for (int x = 0; x < world.Width; x++)
            {
                yield return TileAt(world, x, y);
            }
        }
    }

    /// <summary>Every terrain piece key <see cref="TileAt"/> can hand out for the world as it stands:
    /// each terrain on the map, the fog and scan terrains, and the liquid under each bridge, with
    /// their room and ruined-heart sets. A superset, for decoding ahead without a view per tile.</summary>
    public IEnumerable<AssetRef> TerrainArtKeys(WorldState world)
    {
        if (world is null)
        {
            throw new ArgumentNullException(nameof(world));
        }

        var terrains = new HashSet<byte>();
        if (_fogTerrain is not null)
        {
            terrains.Add(_fogTerrain.TerrainId);
        }

        if (_scanTerrain is not null)
        {
            terrains.Add(_scanTerrain.TerrainId);
        }

        for (int i = 0; i < world.TileCount; i++)
        {
            ref readonly TileState tile = ref world.TileAtIndex(i);
            terrains.Add(tile.TerrainId);
            if (BridgeRules.SpannedTerrain(_database, tile) is TerrainDef liquid)
            {
                terrains.Add(liquid.TerrainId);
            }
        }
        foreach (byte id in terrains)
        {
            if (_pieceKeys.TryGetValue(id, out TerrainPieceKeys? pieces))
            {
                foreach (AssetRef key in pieces.All())
                {
                    yield return key;
                }
            }

            if (_roomKeys.TryGetValue(id, out RoomPieceKeys? room))
            {
                foreach (AssetRef key in room.All())
                {
                    yield return key;
                }
            }

            if (_database.RoomsByTerrain.TryGetValue(id, out RoomDef? definition)
                && definition.Construction is TileConstruction.HeroGateFrontEndTile or TileConstruction.HeroGate)
            {
                yield return FrontEndAssets.EntranceCap(definition.Name);
            }

            if (_destroyedHeartKeys.TryGetValue(id, out RoomPieceKeys? ruined))
            {
                foreach (AssetRef key in ruined.All())
                {
                    yield return key;
                }
            }
            if (_gemHeartKeys.TryGetValue(id, out RoomPieceKeys? gemHeart))
            {
                yield return gemHeart.Piece(5);
            }
        }
    }

    /// <summary>One tile.</summary>
    [Dk2Behavior(Confidence.StronglyInferred, "docs/research/fog-of-war.md")]
    public TileView TileAt(WorldState world, int x, int y)
    {
        if (world is null)
        {
            throw new ArgumentNullException(nameof(world));
        }

        if (!world.Contains(x, y))
        {
            throw new ArgumentOutOfRangeException(nameof(x), $"({x},{y}) is outside the world.");
        }

        // Copied by value on purpose: a renderer gets no route back into state.
        TileState tile = world.Tile(x, y);
        bool hiddenDoor = IsHiddenSecretDoor(world, x, y);
        if (hiddenDoor)
        {
            tile.TerrainId = ReinforcedWallTerrainId;
        }

        TerrainDef terrain = _database.TerrainById(tile.TerrainId);

        bool scanned = tile.IsDiscoveredBy(_viewingPlayerId);
        bool explored = !world.FogOfWarEnabled || tile.IsExploredBy(_viewingPlayerId);
        bool admitted = explored || AdmitsUnexplored(world, new TilePos(x, y));
        if (!admitted && (!scanned || !terrain.IsRevealedThroughFog))
        {
            TerrainDef fog = (scanned ? _scanTerrain : _fogTerrain) ?? throw new InvalidOperationException(
                "Fog of war needs both 'Fog Of War' and 'Claim Scan' terrain definitions.");
            _terrainAssets.TryGetValue(fog.TerrainId, out AssetRef fogGround);
            _terrainSolid.TryGetValue(fog.TerrainId, out bool fogSolid);
            TileState fogTile = tile;
            fogTile.TerrainId = fog.TerrainId;
            fogTile.OwnerPlayerId = 0;

            return new TileView(
                new TilePos(x, y),
                fogGround,
                default,
                ownerPlayerId: 0,
                ShowsTag(tile, fog, x, y),
                fogSolid,
                goldHeld: 0,
                HealthPermille(fog.StartingHealth, fog.MaxHealth),
                pieces: PiecesOf(world, x, y, fogTile, fog, drawnAsFog: true),
                pieceKeys: _pieceKeys[fog.TerrainId],
                explored: false,
                ambientTint: (fog.Flags & TerrainFlags.AmbientLight) != 0 && fog.Lighting is TerrainLighting fogLighting
                    ? fogLighting.AmbientColour(fog.Flags) : default,
                scanned: scanned,
                pointLight: TerrainPointLight(world, x, y, tile),
                redHighlighted: _highlightPhase && world.TileHighlights.Contains(new TilePos(x, y)));
        }

        _terrainAssets.TryGetValue(tile.TerrainId, out AssetRef ground);
        _roomFurniture.TryGetValue(tile.TerrainId, out AssetRef furniture);
        _terrainSolid.TryGetValue(tile.TerrainId, out bool solid);

        // Hidden-door faces use the last material frame, independent of floor health (0x0043EA3D).
        int faceTexture = hiddenDoor ? terrain.TextureVariants - 1
            : DecayStage(admitted ? tile.Health : terrain.StartingHealth, terrain);

        return new TileView(
            new TilePos(x, y),
            ground,
            admitted ? furniture : default,
            admitted && terrain.IsOwnable ? tile.OwnerPlayerId : (byte)0,
            ShowsTag(tile, terrain, x, y),
            solid,
            admitted ? tile.GoldHeld : 0,
            HealthPermille(admitted ? tile.Health : terrain.StartingHealth, terrain.MaxHealth),
            admitted ? WallsOrHeroFacesOf(world, x, y, tile, terrain) : default,
            PiecesOf(world, x, y, tile, terrain, drawnAsFog: !admitted),
            _pieceKeys[tile.TerrainId],
            explored,
            admitted && !hiddenDoor && world.DoorAt(x, y) is not null,
            admitted ? RoomFloorOf(world, x, y, tile) : default,
            admitted ? RoomKeysOf(world, tile) : null,
            BedOf(world, x, y, tile, terrain, out TerrainPieceKeys? bedKeys),
            bedKeys,
            SurfaceOf(tile, terrain),
            (terrain.Flags & TerrainFlags.AmbientLight) != 0 && terrain.Lighting is TerrainLighting lighting
                ? lighting.AmbientColour(terrain.Flags) : default,
            _database.RoomsByTerrain.TryGetValue(tile.TerrainId, out RoomDef? tintRoom)
                && (terrain.Flags & TerrainFlags.AmbientLight) != 0 && terrain.Lighting is TerrainLighting quarterLighting
                ? ClassicTerrainTint.RoomQuarterColour(tintRoom.Construction, (RoomTypeId)tintRoom.RoomId,
                    BridgeRules.SpannedTerrain(_database, tile) is { IsLava: true },
                    quarterLighting.AmbientColour(terrain.Flags)) : default,
            scanned,
            TerrainPointLight(world, x, y, tile),
            SightFogOverlay(world, new TilePos(x, y), explored, solid, out byte fogOpacity),
            fogOpacity,
            faceTexture,
            _highlightPhase && world.TileHighlights.Contains(new TilePos(x, y)),
            admitted ? GateEntranceCap(world, x, y) : default);
    }

    /// <summary>A Decay terrain's damage stage (<c>0x004419D0</c>, flag <c>0x20000</c>, n the
    /// terrain's texture count above 1): <c>max(0, health - 2) / (MaxHealth / n)</c>, stored as that
    /// over n in 12.12 at piece <c>+0x11</c>, so a full Reinforced Wall (900, n 4) is stage 3. -1
    /// for any other terrain. The material consumer <c>0x00586190</c> selects and clamps the
    /// authored texture frame from that fraction (STRONGLY INFERRED).</summary>
    public static int DecayStage(int health, TerrainDef terrain)
    {
        if ((terrain.Flags & TerrainFlags.Decay) == 0 || terrain.TextureVariants <= 1)
        {
            return -1;
        }

        int step = terrain.MaxHealth / terrain.TextureVariants;
        return step <= 0 ? -1 : Math.Max(0, health - 2) / step;
    }

    private AssetRef SightFogOverlay(WorldState world, TilePos position, bool explored, bool solid,
        out byte opacity)
    {
        opacity = 0;
        if (explored || solid || _possessionView || _sightRegion is not SightRegion region
            || !region.IsVisible(position, world.CurrentTick) || _fogTerrain is null)
        {
            return default;
        }

        opacity = region.FogOpacity(position, world.CurrentTick);
        return _pieceKeys[_fogTerrain.TerrainId].Top;   // art 2, the lid (0x0043C8D1)
    }

    private ClassicPointLight? TerrainPointLight(WorldState world, int x, int y,
        in TileState tile)
    {
        bool scanned = tile.IsDiscoveredBy(_viewingPlayerId);
        bool unexplored = world.FogOfWarEnabled && !tile.IsExploredBy(_viewingPlayerId);
        if (unexplored && !scanned && !AdmitsUnexplored(world, new TilePos(x, y)))
        {
            return null;
        }

        TerrainDef selectedTerrain = _database.TerrainById(tile.TerrainId);
        if (_database.RoomsByTerrain.TryGetValue(tile.TerrainId, out RoomDef? room))
        {
            if (room.Construction is not (TileConstruction.QuadConstruction or TileConstruction.Normal
                or TileConstruction.DoubleQuad) || SameRoomMask(world, x, y, tile) != 0xFF)
            {
                return null;
            }
        }
        else if (unexplored && scanned)
        {
            if (!selectedTerrain.IsRevealedThroughFog)
            {
                selectedTerrain = _scanTerrain ?? throw new InvalidOperationException("Claim Scan terrain is missing.");
            }
        }
        else if (world.DoorAt(x, y) is not null)
        {
            return null;
        }

        if ((selectedTerrain.Flags & TerrainFlags.TerrainLight) == 0
            || selectedTerrain.TerrainLightHeight is not Fp32 height
            || selectedTerrain.Lighting is not TerrainLighting lighting)
        {
            return null;
        }

        TerrainLightColour colour = lighting.TerrainColour(selectedTerrain.Flags);
        if (unexplored && scanned && selectedTerrain.GoldValue == 0)
        {
            colour = new TerrainLightColour(
                ClaimScanChannel(VariableTypeId.ClaimScanLightRed, 200),
                ClaimScanChannel(VariableTypeId.ClaimScanLightGreen, 80),
                ClaimScanChannel(VariableTypeId.ClaimScanLightBlue, 35));
        }

        return ClassicPointLight.FromTerrain(new TilePos(x, y), height, colour);
    }

    private int ClaimScanChannel(VariableTypeId id, int fallback)
    {
        return _database.Variables.TryGet(id, out int value) ? value : fallback;
    }

    /// <summary>The per-tile pass's liquid arm (<c>0x0043D1C5..0x0043D394</c>): water and lava
    /// terrain draw their surface; a bridge draws water's over water and none over lava.</summary>
    private RoomPieceKeys? RoomKeysOf(WorldState world, in TileState tile)
    {
        if (IsRuinedHeart(world, tile))
        {
            return tile.HeartPortalGemCreated
                ? _gemHeartKeys[tile.TerrainId] : _destroyedHeartKeys[tile.TerrainId];
        }
        return _roomKeys.TryGetValue(tile.TerrainId, out RoomPieceKeys? keys) ? keys : null;
    }

    private bool IsRuinedHeart(WorldState world, in TileState tile)
    {
        return _destroyedHeartKeys.ContainsKey(tile.TerrainId) && tile.RoomRuined;
    }

    private LiquidSurface SurfaceOf(in TileState tile, TerrainDef terrain)
    {
        if (terrain.IsLava)
        {
            return LiquidSurface.Lava;
        }

        if (terrain.IsWater)
        {
            return LiquidSurface.Water;
        }

        return BridgeRules.SpannedTerrain(_database, tile) is { IsWater: true } ? LiquidSurface.Water : LiquidSurface.None;
    }

    // The quarter table 0x0066DDA0 of the Normal floor and the Quad bridges, (piece, rotation) by a
    // quadrant's (first, diagonal, last) same-room bits: 0 an edge, 1 an outer corner, 2 an inner
    // corner, 3 interior. The Stone Bridge's 0x0066DE60 differs in entries 4 and 6.
    private static readonly (byte Piece, byte Rotation)[] NormalQuarter =
        [(1, 3), (0, 3), (1, 3), (0, 3), (0, 0), (2, 1), (0, 0), (3, 0)];

    private static readonly (byte Piece, byte Rotation)[] StoneBridgeQuarter =
        [(1, 3), (0, 3), (1, 3), (0, 3), (0, 2), (2, 1), (0, 2), (3, 0)];

    // DoubleQuad's 0x0066DDE0: 0..7 by the inner mask, 8..15 by the inverted room mask.
    private static readonly (byte Piece, byte Rotation)[] DoubleQuadQuarter =
    [
        (13, 2), (10, 2), (11, 1), (10, 2), (10, 1), (12, 3), (10, 1), (12, 3),
        (3, 2), (0, 2), (2, 1), (0, 2), (0, 1), (3, 0), (0, 1), (1, 1),
    ];

    // The Heart's 0x0066DBC8, piece << 4 | rotation by dx + 5·dy from the first slab.
    private static readonly byte[] HeartCode =
    [
        0x33, 0x23, 0x23, 0x23, 0x30,
        0x22, 0x00, 0x10, 0x01, 0x20,
        0x22, 0x13, 0x40, 0x11, 0x20,
        0x22, 0x03, 0x12, 0x02, 0x20,
        0x32, 0x21, 0x21, 0x21, 0x31,
    ];

    // The 3×3 rotated 0x0066DB98 by cx + 3·cy: corners piece 0, edges piece 1, the centre piece 2.
    private static readonly byte[] RotatedThreeCode = [0x00, 0x10, 0x01, 0x13, 0x20, 0x11, 0x03, 0x12, 0x02];

    // The bed's whole-tile patterns 0x0066CC30, (want, care) over the liquid mask, the first match
    // winning, with their pieces 0x0066DEC8; then the quarters 0x0066DEA0.
    private static readonly (byte Want, byte Care)[] BedPattern =
    [
        (0x07, 0x57), (0x1C, 0x5D), (0x70, 0x75), (0xC1, 0xD5),
        (0xFD, 0xFF), (0xF7, 0xFF), (0xDF, 0xFF), (0x7F, 0xFF),
        (0xC7, 0xD7), (0x1F, 0x5F), (0xF1, 0xF5), (0x7C, 0x7D), (0xFF, 0xFF),
    ];

    private static readonly (byte Piece, byte Rotation)[] BedWhole =
        [(1, 0), (1, 1), (1, 2), (1, 3), (2, 0), (2, 1), (2, 2), (2, 3), (0, 0), (0, 1), (0, 3), (0, 2), (3, 0)];

    private static readonly (byte Piece, byte Rotation)[] BedQuarter =
        [(5, 1), (4, 1), (5, 1), (4, 1), (4, 2), (6, 3), (4, 2), (7, 2)];

    private const int NormalCentrePiece = 9, NormalInteriorPiece = 3;
    private const int DoubleQuadInteriorPiece = 13, DoubleQuadDoorPiece = 14;
    private const byte WorkshopEmptySlotObjectId = 46;
    private const byte OrdinaryStandingArtSlot = 39;

    /// <summary>
    /// A room tile's floor pieces by its construction (<c>0x00443610</c>'s arms,
    /// floor-and-terrain-pieces.md §4, room-floors-and-liquids.md), from the tile codes <c>0x004EDC10</c> writes:
    /// Normal <c>0x00444970</c>, Quad (bridges) <c>0x00443910</c>, 3×3 <c>0x00446140</c>, 3×3
    /// rotated <c>0x00446210</c>, the Heart <c>0x004462E0</c>, DoubleQuad <c>0x00443F20</c>, and
    /// the 2×2 and 3×1 hero gates <c>0x00446800</c> (room-floors-and-liquids.md §7).
    /// <para>Deviates: the Tile hero gate is not built.
    /// The destroyed Heart uses room +0x63 to select the Portal Gem floor for piece 5.</para>
    /// </summary>
    private PieceSet RoomFloorOf(WorldState world, int x, int y, in TileState tile)
    {
        if (!_database.RoomsByTerrain.TryGetValue(tile.TerrainId, out RoomDef? room))
        {
            return default;
        }

        return room.Construction switch
        {
            TileConstruction.Normal => NormalFloor(world, room, x, y, tile),
            TileConstruction.QuadConstruction => QuarterFloor(SameRoomMask(world, x, y, tile),
                room.TypeId == RoomTypeId.StoneBridge ? StoneBridgeQuarter : NormalQuarter),
            TileConstruction.ThreeByThree => ThreeByThreeCell(world, x, y, tile) is int code
                ? default(PieceSet).WithWhole(code, 0) : default,
            TileConstruction.ThreeByThreeRotated => ThreeByThreeCell(world, x, y, tile) is int cell
                ? Coded(RotatedThreeCode[cell]) : default,
            TileConstruction.FiveByFiveRotated => HeartFloor(world, x, y),
            TileConstruction.DoubleQuad => DoubleQuadFloor(world, room, x, y, tile),
            TileConstruction.HeroGate2By2 => GateFloor(HeroGate2By2Floor(world, x, y), room, tile),
            TileConstruction.HeroGate3By1 => GateFloor(HeroGate3By1Floor(world, x, y, tile), room, tile),
            TileConstruction.HeroGate => HeroGateFinalFloor(world, x, y),
            TileConstruction.HeroGateFrontEndTile => FrontEndFloor(world, x, y),
            _ => default,
        };
    }

    /// <summary>Normal (<c>0x00444970</c>): an edge tile four quarters by its same-room mask; an
    /// interior floor slot the centre piece 9, but for a Workshop slot whose furniture is the empty
    /// object 46; any other interior tile four interior quarters.</summary>
    private PieceSet NormalFloor(WorldState world, RoomDef room, int x, int y, in TileState tile)
    {
        int mask = SameRoomMask(world, x, y, tile);
        if (mask != 0xFF)
        {
            return QuarterFloor(mask, NormalQuarter);
        }

        PieceSet pieces = default;
        if (IsFloorSlot(world, room, x, y)
            && !(room.TypeId == RoomTypeId.Workshop && room.ObjectIds.Count >= 3
                && room.ObjectIds[AutoFurnitureRules.Choice(x, y, 3)] == WorkshopEmptySlotObjectId))
        {
            return pieces.WithWhole(NormalCentrePiece, 0);
        }

        for (int q = 0; q < 4; q++)
        {
            pieces = pieces.WithQuarter(q, NormalInteriorPiece, q);
        }

        return pieces;
    }

    /// <summary>Four quarters from a (piece, rotation) table by the mask, each turned by its quadrant.</summary>
    private static PieceSet QuarterFloor(int mask, (byte Piece, byte Rotation)[] table)
    {
        PieceSet pieces = default;
        for (int q = 0; q < 4; q++)
        {
            (byte piece, byte rotation) = table[QuadrantIndex(mask, q)];
            pieces = pieces.WithQuarter(q, piece, rotation + q);
        }
        return pieces;
    }

    private static PieceSet Coded(byte code)
    {
        return default(PieceSet).WithWhole(code >> 4, code & 3);
    }

    /// <summary>The 3×3 cell <c>0x004EF730</c>: cx + 3·cy, cx 0 where the west tile is not this
    /// room, else 1 where the east one is, else 2 (cy from north and south); null, writing nothing,
    /// with an orthogonal neighbour off the map. Deviates: DK2 then leaves the byte as it was and
    /// draws that (no shipped Portal touches the edge); and its "same room" is the room instance
    /// (<c>0x004559B0</c>), here this type and owner, which <see cref="RoomIndex"/> joins.</summary>
    private static int? ThreeByThreeCell(WorldState world, int x, int y, in TileState tile)
    {
        if (!world.Contains(x - 1, y) || !world.Contains(x + 1, y)
            || !world.Contains(x, y - 1) || !world.Contains(x, y + 1))
        {
            return null;
        }

        int mask = SameRoomMask(world, x, y, tile);
        int cx = (mask & (1 << 6)) == 0 ? 0 : (mask & (1 << 2)) != 0 ? 1 : 2;
        int cy = (mask & (1 << 0)) == 0 ? 0 : (mask & (1 << 4)) != 0 ? 1 : 2;
        return cx + (3 * cy);
    }

    /// <summary>The Heart (<c>0x004EFBE0</c>, <c>0x004462E0</c>): the 5×5 table by the tile's offset
    /// from the room's first slab; the centre's piece 4 draws nothing, nor does a tile beyond 5×5.</summary>
    private PieceSet HeartFloor(WorldState world, int x, int y)
    {
        if (FactsAt(world, x, y) is not { } room)
        {
            return default;
        }

        int dx = x - room.FirstX, dy = y - room.FirstY;
        if (dx is < 0 or > 4 || dy is < 0 or > 4)
        {
            return default;
        }

        byte code = HeartCode[dx + (5 * dy)];
        if (IsRuinedHeart(world, world.Tile(x, y)))
        {
            return dx == 1 && dy == 1 ? default(PieceSet).WithWhole(5, 0) : Coded(code);
        }

        return code >> 4 == 4 ? default : Coded(code);
    }

    private PieceSet FrontEndFloor(WorldState world, int x, int y)
    {
        if (FactsAt(world, x, y) is not { } room)
        {
            return default;
        }

        int dx = x - room.FirstX, dy = y - room.FirstY;
        int piece = dx is >= 0 and < 3 && dy is >= 0 and < 6 ? dy == 5 ? 15 : dx + 3 * dy : 1;
        return default(PieceSet).WithWhole(piece, 0);
    }

    /// <summary>The front-end and Final gates' rock cap at (1, 5) (<c>0x004465A1</c>-<c>0x0044662C</c>).</summary>
    private AssetRef GateEntranceCap(WorldState world, int x, int y)
    {
        return _database.RoomsByTerrain.TryGetValue(world.Tile(new TilePos(x, y)).TerrainId, out RoomDef? definition)
                && definition.Construction is TileConstruction.HeroGateFrontEndTile or TileConstruction.HeroGate
                && FactsAt(world, x, y) is { } room
                && x == room.FirstX + 1 && y == room.FirstY + 5
                ? FrontEndAssets.EntranceCap(definition.Name) : default;
    }

    /// <summary>A gate's floor from its destroyed set once a level script collapsed it (<c>0x00446823</c>); its walls
    /// keep the intact set (<c>0x00444F10</c>).</summary>
    private static PieceSet GateFloor(PieceSet floor, RoomDef room, in TileState tile)
    {
        return tile.RoomRuined && floor.HasWhole
            ? default(PieceSet).WithWhole(floor.WholePiece + AssetCatalogue.RoomPieceCount(room), floor.WholeRotation) : floor;
    }

    /// <summary>The Hero Gate Final (<c>0x004EFFE0</c>, table <c>0x0066DCC8</c>): 3 wide and 6 deep, piece 2 down both
    /// side columns, 0 and then 1 down the middle, 8 alone in the last row, whose sides are empty; a tile outside takes 1.</summary>
    private PieceSet HeroGateFinalFloor(WorldState world, int x, int y)
    {
        if (FactsAt(world, x, y) is not { } room)
        {
            return default;
        }

        int dx = x - room.FirstX, dy = y - room.FirstY;
        if (dx is < 0 or > 2 || dy is < 0 or > 5)
        {
            return default(PieceSet).WithWhole(1, 0);
        }

        return dy == 5
            ? dx == 1 ? default(PieceSet).WithWhole(8, 0) : default
            : dx == 1 ? default(PieceSet).WithWhole(dy == 0 ? 0 : 1, 0) : default(PieceSet).WithWhole(2, dx);
    }

    /// <summary>The Final gate's walls by the tile's place in it (<c>0x00445BD0</c>-<c>0x0044611D</c>). Each is kept at the
    /// side its rotation names; no neighbour is asked.</summary>
    private RoomWalls HeroGateFinalWalls(WorldState world, int x, int y)
    {
        if (FactsAt(world, x, y) is not { } room)
        {
            return default;
        }

        int dx = x - room.FirstX, dy = y - room.FirstY;
        RoomWalls walls = default;
        if (dx is 0 or 2)
        {
            walls = walls.WithWholePiece(dx == 0 ? 3 : 1, 6, dx == 0 ? 3 : 1);
            return dy switch
            {
                0 => walls.WithWholePiece(0, 6, 0),
                4 => walls.WithWholePiece(2, dx == 0 ? 3 : 7, 2),
                _ => walls,
            };
        }

        return (dx, dy) switch
        {
            (1, 0) => walls.WithWholePiece(0, 4, 0),
            (1, 5) => walls.WithWholePiece(0, 5, 0).WithWholePiece(2, 5, 2),
            _ => walls,
        };
    }

    /// <summary>The 2×2 hero gate (<c>0x004F0070</c>, <c>0x00446800</c>): piece dx + 2·dy whole at
    /// rotation 0 by the tile's offset from the room's first slab (table <c>0x0066DD88</c>); a tile
    /// beyond the 2×2 takes code 0x10, piece 1.</summary>
    private PieceSet HeroGate2By2Floor(WorldState world, int x, int y)
    {
        if (FactsAt(world, x, y) is not { } room)
        {
            return default;
        }

        int dx = x - room.FirstX, dy = y - room.FirstY;
        return dx is >= 0 and <= 1 && dy is >= 0 and <= 1
            ? default(PieceSet).WithWhole(dx + (2 * dy), 0)
            : default(PieceSet).WithWhole(1, 0);
    }

    /// <summary>The 3×1 hero gate (<c>0x004F00F0</c>, <c>0x00446800</c>): piece k whole at rotation
    /// (o + 1) &amp; 3, o the gate's orientation. Along x for o 0 and 2, along y for 1 and 3: for o 0
    /// or 1, k = 3 where the tile two back (−x or −y) is this gate, else 4 where the one back is,
    /// else 5; for o 2 or 3 the reverse (5, 4, 3).
    /// <para>Deviates: DK2 takes o from the level's room record (direction / 2, the THINGS loader at
    /// <c>0x00521420</c>), which the world does not keep; this infers it as the side opposite the
    /// one solid orthogonal neighbour of the gate's middle tile, which matches all 41 shipped 3×1
    /// records. With no such side there is no o, and DK2 leaves the code unwritten: nothing is
    /// drawn.</para></summary>
    private PieceSet HeroGate3By1Floor(WorldState world, int x, int y, in TileState tile)
    {
        if (HeroGateOrientation(world, x, y, tile) is not int o)
        {
            return default;
        }

        int sx = (o & 1) == 0 ? 1 : 0, sy = 1 - sx;
        bool twoBack = SameRoomTile(world, x - (2 * sx), y - (2 * sy), tile);
        bool oneBack = SameRoomTile(world, x - sx, y - sy, tile);
        int k = o <= 1
            ? twoBack ? 3 : oneBack ? 4 : 5
            : twoBack ? 5 : oneBack ? 4 : 3;
        return default(PieceSet).WithWhole(k, o + 1);
    }

    /// <summary>The 3×1 gate's orientation o (room <c>+0x9B</c>), inferred from its middle tile: the
    /// side opposite its only solid orthogonal neighbour; null without exactly one.</summary>
    private int? HeroGateOrientation(WorldState world, int x, int y, in TileState tile)
    {
        // The middle tile: this one when the gate runs on both ways along an axis, else its neighbour.
        int mx = x, my = y;
        bool w = SameRoomTile(world, x - 1, y, tile), e = SameRoomTile(world, x + 1, y, tile);
        bool n = SameRoomTile(world, x, y - 1, tile), s = SameRoomTile(world, x, y + 1, tile);
        if (w != e)
        {
            mx += e ? 1 : -1;
        }
        else if (n != s)
        {
            my += s ? 1 : -1;
        }

        int face = -1;
        for (int side = 0; side < 4; side++)
        {
            int nx = mx + Dx8[side * 2], ny = my + Dy8[side * 2];
            if (!world.Contains(nx, ny) || !_solidById[world.Tile(nx, ny).TerrainId])
            {
                continue;
            }

            if (face >= 0)
            {
                return null;
            }

            face = side;
        }
        return face < 0 ? null : (face + 2) & 3;
    }

    /// <summary>The tile is on the map with this tile's room terrain and owner
    /// (<c>Room_TileIsOwnedType</c>'s test as the gate writer uses it).</summary>
    private static bool SameRoomTile(WorldState world, int x, int y, in TileState tile)
    {
        if (!world.Contains(x, y))
        {
            return false;
        }

        TileState other = world.Tile(x, y);
        return other.TerrainId == tile.TerrainId && other.OwnerPlayerId == tile.OwnerPlayerId;
    }

    /// <summary>DoubleQuad (<c>0x00443F20</c>, room-floors-and-liquids.md §4): the Prison's door tile and the Combat Pit's
    /// entry tile one piece 14 in the north-west quarter; an interior tile piece 13 four times;
    /// otherwise each quarter an inner-ring piece by its interior neighbours, or else an outer-ring
    /// piece by the room mask inverted, turned half a turn further.</summary>
    private PieceSet DoubleQuadFloor(WorldState world, RoomDef room, int x, int y, in TileState tile)
    {
        PieceSet pieces = default;
        if (room.TypeId is RoomTypeId.Prison or RoomTypeId.CombatPit
            && FactsAt(world, x, y) is { } facts && facts.DoorTile == (y * world.Width) + x)
        {
            return pieces.WithQuarter(0, DoubleQuadDoorPiece, 0);
        }

        int mask = SameRoomMask(world, x, y, tile);
        if (mask == 0xFF)
        {
            for (int q = 0; q < 4; q++)
            {
                pieces = pieces.WithQuarter(q, DoubleQuadInteriorPiece, q);
            }

            return pieces;
        }

        // A neighbour of this room counts as interior when its own mask is full.
        int inner = 0;
        for (int k = 0; k < 8; k++)
        {
            int nx = x + Dx8[k], ny = y + Dy8[k];
            if ((mask & (1 << k)) != 0 && SameRoomMask(world, nx, ny, world.Tile(nx, ny)) == 0xFF)
            {
                inner |= 1 << k;
            }
        }

        for (int q = 0; q < 4; q++)
        {
            int i = QuadrantIndex(inner, q);
            (byte piece, byte rotation) = i != 0
                ? DoubleQuadQuarter[i]
                : DoubleQuadQuarter[8 + QuadrantIndex(~mask & 0xFF, q)];
            pieces = pieces.WithQuarter(q, piece, rotation + q + (i != 0 ? 0 : 2));
        }
        return pieces;
    }

    /// <summary>Tile byte <c>+0xC</c> for a room tile (<c>0x004EFF00</c>): bit k set where neighbour
    /// k is on the map with this tile's terrain and owner.</summary>
    private static int SameRoomMask(WorldState world, int x, int y, in TileState tile)
    {
        int mask = 0;
        for (int k = 0; k < 8; k++)
        {
            int nx = x + Dx8[k], ny = y + Dy8[k];
            if (!world.Contains(nx, ny))
            {
                continue;
            }

            TileState other = world.Tile(nx, ny);
            if (other.TerrainId == tile.TerrainId && other.OwnerPlayerId == tile.OwnerPlayerId)
            {
                mask |= 1 << k;
            }
        }
        return mask;
    }

    /// <summary>A quadrant's (first, diagonal, last) bits of directions 2q − 2, 2q − 1, 2q.</summary>
    private static int QuadrantIndex(int mask, int q)
    {
        return (((mask >> ((2 * q + 6) & 7)) & 1) << 2)
        | (((mask >> ((2 * q + 7) & 7)) & 1) << 1)
        | ((mask >> (2 * q)) & 1);
    }

    /// <summary>
    /// The liquid bed <c>0x0043E440</c> (room-floors-and-liquids.md §3) under a water or lava
    /// tile, or under a bridge over one: the first whole-tile pattern the liquid mask matches, else
    /// four quarters; open water (every neighbour liquid) draws none
    /// while Translucent Water is off (<c>0x0043E45E</c>). Surfaces are drawn separately
    /// by LiquidSurfaceWave (room-floors-and-liquids.md section 6).
    /// </summary>
    private PieceSet BedOf(WorldState world, int x, int y, in TileState tile, TerrainDef terrain,
        out TerrainPieceKeys? keys)
    {
        bool bridge = (terrain.Flags & TerrainFlags.ConstructionTypeWater) == 0;
        TerrainDef? liquid = bridge ? BridgeRules.SpannedTerrain(_database, tile) : terrain;
        keys = liquid is null ? null : _pieceKeys[liquid.TerrainId];
        if (liquid is null)
        {
            return default;
        }

        // 0x00450470 for a liquid tile: off the map, the same terrain or a bridge over it. The
        // bridge's own mask (0x00443910): the liquid's flag or a bridge over the same liquid.
        TerrainFlags flag = liquid.IsLava ? TerrainFlags.Lava : TerrainFlags.Water;
        int mask = 0;
        for (int k = 0; k < 8; k++)
        {
            int nx = x + Dx8[k], ny = y + Dy8[k];
            if (!world.Contains(nx, ny))
            {
                if (!bridge)
                {
                    mask |= 1 << k;
                }

                continue;
            }
            TileState other = world.Tile(nx, ny);
            bool same = bridge
                ? (_database.TerrainById(other.TerrainId).Flags & flag) != 0
                : other.TerrainId == liquid.TerrainId;
            if (same || (BridgeRules.SpannedTerrain(_database, other) is { } under && under.TerrainId == liquid.TerrainId))
            {
                mask |= 1 << k;
            }
        }

        if (!_translucentWater && !liquid.IsLava && mask == 0xFF)
        {
            return default;
        }

        for (int i = 0; i < BedPattern.Length; i++)
        {
            if ((mask & BedPattern[i].Care) == BedPattern[i].Want)
            {
                return default(PieceSet).WithWhole(BedWhole[i].Piece, BedWhole[i].Rotation);
            }
        }

        return QuarterFloor(mask, BedQuarter);
    }

    /// <summary>What a floor reads of its whole room: the first slab (<c>room+0x2D</c>), the
    /// Prison's or Combat Pit's door tile, and the wall phases.</summary>
    internal readonly record struct RoomFacts(int FirstX, int FirstY, int DoorTile, int PhaseNorthSouth, int PhaseEastWest);

    /// <summary>See <see cref="RoomFactsOf"/>. Compared field by field, so no comparer is asked
    /// for a nullable (which would box on some runtimes).</summary>
    internal readonly struct TileRoomFacts
    {
        private readonly RoomFacts _facts;
        private readonly bool _inRoom, _floorSlot;

        public TileRoomFacts(RoomFacts? facts, bool floorSlot)
        {
            _facts = facts.GetValueOrDefault();
            _inRoom = facts.HasValue;
            _floorSlot = floorSlot;
        }

        public bool Same(in TileRoomFacts other)
        {
            return _inRoom == other._inRoom && _floorSlot == other._floorSlot
            && _facts.FirstX == other._facts.FirstX && _facts.FirstY == other._facts.FirstY
            && _facts.DoorTile == other._facts.DoorTile && _facts.PhaseNorthSouth == other._facts.PhaseNorthSouth
            && _facts.PhaseEastWest == other._facts.PhaseEastWest;
        }
    }

    /// <summary>All <see cref="TileAt"/> reads of the room facts for one tile: its own room's facts
    /// and whether it is a checkerboard floor slot. Two equal values mean the tile's view cannot
    /// differ through the room facts (<see cref="ScenePresenter"/>'s incremental tile pass).</summary>
    internal TileRoomFacts RoomFactsOf(WorldState world, int tileIndex)
    {
        EnsureRooms(world);
        return FactsOfIndex(tileIndex);
    }

    /// <summary>Every tile's <see cref="RoomFactsOf"/> against <paramref name="seen"/>: each that
    /// differs is written back and marked in <paramref name="stale"/>; true if any did.</summary>
    internal bool MarkChangedRoomFacts(WorldState world, TileRoomFacts[] seen, bool[] stale)
    {
        EnsureRooms(world);
        bool changed = false;
        for (int i = 0; i < seen.Length; i++)
        {
            TileRoomFacts facts = FactsOfIndex(i);
            if (facts.Same(seen[i]))
            {
                continue;
            }

            seen[i] = facts;
            stale[i] = true;
            changed = true;
        }
        return changed;
    }

    // Only a room tile can be a checkerboard slot, so the set is asked for those alone.
    private TileRoomFacts FactsOfIndex(int tileIndex)
    {
        int index = _roomOf[tileIndex];
        return index == 0 ? default : new TileRoomFacts(_roomFacts[index - 1], _checkerSlots.Contains(tileIndex));
    }

    /// <summary>Whether <see cref="TileAt"/> can answer differently at <paramref name="tick"/> than at
    /// a tick outside the Sight region's span: the only clock it reads (<see cref="SightRegion.Alpha"/>,
    /// opaque before its start and after its duration). Room facts are per tick too, but the
    /// presenter compares those itself (<see cref="RoomFactsOf"/>).</summary>
    internal bool TileViewsFollowTick(GameTick tick)
    {
        return _sightRegion is SightRegion region && tick.Value - region.Start.Value is var elapsed
        && elapsed >= 0 && elapsed <= region.DurationTicks;
    }

    private RoomFacts? FactsAt(WorldState world, int x, int y)
    {
        EnsureRooms(world);
        int index = _roomOf[(y * world.Width) + x];
        return index == 0 ? null : _roomFacts[index - 1];
    }

    /// <summary>Finds the rooms, their facts and the checkerboard rooms' floor slots, once a tick:
    /// a whole-map pass that allocates. Keyed by the tick, so a tile changed between ticks (by a
    /// tool, not the simulation) is seen only at the next one.</summary>
    private void EnsureRooms(WorldState world)
    {
        if (ReferenceEquals(_roomsWorld, world) && _roomsTick == world.CurrentTick)
        {
            return;
        }

        _roomsWorld = world;
        _roomsTick = world.CurrentTick;
        _checkerSlots.Clear();
        _roomFacts.Clear();
        _rooms.Clear();
        if (_roomOf.Length != world.TileCount)
        {
            _roomOf = new int[world.TileCount];
        }
        else
        {
            Array.Clear(_roomOf, 0, _roomOf.Length);
        }

        foreach (RoomInstance room in RoomIndex.Build(world, _database))
        {
            RoomTypeId? type = room.Definition.TypeId;
            int door = type is RoomTypeId.Prison or RoomTypeId.CombatPit ? JailBreakRules.DoorTile(world, room) : -1;
            (int northSouth, int eastWest) = RoomWallPhases.Of(world, _database, room);
            int first = SlabChain.FirstSlab(world, room);
            _roomFacts.Add(new RoomFacts(first % world.Width, first / world.Width, door, northSouth, eastWest));
            _rooms.Add(room);
            foreach (int tile in room.TileIndices)
            {
                _roomOf[tile] = _roomFacts.Count;
            }

            if (AutoFurnitureRules.UsesCheckerboard(type))
            {
                _checkerSlots.UnionWith(AutoFurnitureRules.FloorSlotSet(world, room));
            }
        }
    }

    /// <summary>Whether the whole wall on <paramref name="side"/> is the decorated piece 8: on north
    /// and south faces where x plus the north-south phase is even, on east and west faces where y
    /// plus the east-west phase is odd (<c>0x004452F1..0x0044535F</c>).</summary>
    private bool Decorated(WorldState world, int x, int y, int side)
    {
        if (FactsAt(world, x, y) is not { } room)
        {
            return false;
        }

        return (side & 1) == 0
            ? room.PhaseNorthSouth >= 0 && ((x + room.PhaseNorthSouth) & 1) == 0
            : room.PhaseEastWest >= 0 && ((y + room.PhaseEastWest) & 1) == 1;
    }

    /// <summary><c>Room_IsFloorSlot</c> <c>0x00454110</c> for an interior tile: always, but for
    /// the checkerboard rooms only the room's own parity. Deviates: DK2 also refuses the Graveyard
    /// cell holding object 75, which then draws interior quarters, not piece 9.</summary>
    private bool IsFloorSlot(WorldState world, RoomDef room, int x, int y)
    {
        if (!AutoFurnitureRules.UsesCheckerboard(room.TypeId))
        {
            return true;
        }

        EnsureRooms(world);
        return _checkerSlots.Contains((y * world.Width) + x);
    }

    // The claimed-quarter table 0x0066DA08: the piece for a quadrant's (side, diagonal, side) edge
    // bits. 3 interior, 0 and 4 the two straight edges, 1 an outer corner, 2 an inner corner.
    private static readonly byte[] ClaimedQuarterPiece = [3, 0, 2, 0, 4, 1, 4, 1];

    // Terrain 0x1F (Mana Vault: MANA_VAULT or MANA_VAULT_CLAIMED by owner) has an arm of its own
    // in 0x0043E860 that is not built. Terrain 0x23 (Hero Lair) takes its quarters from world
    // vtable +0x2AC (0x005097F0, world +0xA34F[piece]), which the hero player's set-up fills with
    // "hero_outpost_floor0..4" (0x004C2880): the claimed-floor table and rotations, one set for
    // every owner (floor-and-terrain-pieces.md section 5).
    private const byte ManaVaultTerrainId = AssetCatalogue.ManaVaultTerrainId, HeroLairTerrainId = AssetCatalogue.HeroLairTerrainId;

    /// <summary>The terrain DK2 draws a hidden Secret Door's tile as: the builder asks for terrain 9
    /// by number (<c>0x0043E9F2</c>).</summary>
    private const byte ReinforcedWallTerrainId = 9;

    /// <summary>A Secret Door this viewer must not see: one of another player's that nobody has
    /// uncovered yet (<see cref="TileState.SecretDoor"/>). DK2 does not draw the door or its lock for
    /// such a viewer and draws the tile as its owner's Reinforced Wall; the door's owner always sees
    /// the door.
    /// <para>DK2 keeps this per viewer as bit 15 of the tile's presentation cell
    /// (<c>0x004434F0</c>), written by the handler of bridge command <c>0x11</c>
    /// (<c>0x004488A0</c>) from the marker's value, forced to zero for the door's owner; the terrain
    /// builder's prelude (<c>0x0043E8FC</c>) and the room wall chooser read the bit. Ours derives it
    /// from the marker: each of the command's seven senders writes the marker with the same value
    /// (record 004434F0, which also lists where a restored game can part the two).</para></summary>
    private bool IsHiddenSecretDoor(WorldState world, int x, int y)
    {
        return world.Tile(x, y).SecretDoor && world.DoorAt(x, y) is { } door && door.PlayerId != _viewingPlayerId;
    }

    /// <summary>The terrain a tile is drawn as, which is its own except for
    /// <see cref="IsHiddenSecretDoor"/>.</summary>
    private byte ShownTerrainId(WorldState world, int x, int y)
    {
        return IsHiddenSecretDoor(world, x, y) ? ReinforcedWallTerrainId : world.Tile(x, y).TerrainId;
    }

    /// <summary>
    /// The plain terrain builder <c>0x0043E860</c> (floor-and-terrain-pieces.md §5): a solid tile
    /// draws a face on each side whose neighbour is off the map, or explored and open, except
    /// against a room that draws its own walls when this terrain is AllowRoomWalls; then a top, or
    /// for a PlayerColouredWall the owner's top quarters. An open tile draws the owner's floor
    /// quarters when PlayerColouredPath (the Hero Lair its own, <see cref="QuarterKind.HeroLair"/>),
    /// else its whole floor.
    /// <para>A hero-owned PlayerColouredWall draws no art-1 faces here: its faces are the hero wall
    /// pieces <see cref="HeroWallFacesOf"/> puts in <see cref="TileView.Walls"/>.</para>
    /// <para>Deviates: solidity stands in for the art test and for nav-solidity; the
    /// top variant is not built (floor-and-terrain-pieces.md §5).</para>
    /// </summary>
    private TerrainPieces PiecesOf(WorldState world, int x, int y, in TileState tile, TerrainDef terrain,
        bool drawnAsFog)
    {
        TerrainFlags flags = terrain.Flags;
        if ((flags & (TerrainFlags.Room | TerrainFlags.ConstructionTypeWater)) != 0)
        {
            return default;
        }

        // 0x0043FE59-0x0043FEAD: the vault's plain floor while the neutral player ([0x006F2548]) has it, else the claimed one.
        if (terrain.TerrainId == ManaVaultTerrainId)
        {
            return tile.OwnerPlayerId is PlayerIds.Unowned or PlayerIds.Neutral
                ? default(TerrainPieces).WithFloor() : default(TerrainPieces).WithClaimedFloor();
        }

        // 0x004401C7..0x004401FA: with the terrain's Solid bit and [ESP+0x28] clear, a tile of
        // terrain 0x23 asks world vtable +0x2AC for the table's piece instead of the owner's +0x10AA
        // set. A fogged Hero Lair never reaches here: the fog arm above draws it as the fog terrain.
        if (tile.TerrainId == HeroLairTerrainId && !terrain.IsSolid)
        {
            return default(TerrainPieces).WithQuarters(QuarterKind.HeroLair, 0,
                QuarterPieces(FloorEdges(world, x, y, tile.TerrainId)));
        }

        // The owner's set: player id − 1, so 0 the heroes and 1 neutral (AssetCatalogue.ClaimedSets).
        int set = Math.Clamp((tile.OwnerPlayerId == PlayerIds.Unowned ? PlayerIds.Neutral : tile.OwnerPlayerId) - 1,
            0, AssetCatalogue.ClaimedSets - 1);
        TerrainPieces pieces = default;
        if (terrain.IsSolid)
        {
            if (!IsHeroWall(tile, flags))
            {
                for (int side = 0; side < 4; side++)
                {
                    if (DrawsFace(world, x, y, side, flags, drawnAsFog))
                    {
                        pieces = pieces.WithFace(side);
                    }
                }
            }

            if ((flags & TerrainFlags.PlayerColouredWall) != 0)
            {
                return pieces.WithQuarters(QuarterKind.Top, set, QuarterPieces(TopEdges(world, x, y)));
            }

            return pieces.WithTop();
        }

        if ((flags & TerrainFlags.PlayerColouredPath) != 0)
        {
            return pieces.WithQuarters(QuarterKind.Floor, set, QuarterPieces(FloorEdges(world, x, y, tile.TerrainId)));
        }

        return pieces.WithFloor();
    }

    /// <summary>Whether a solid plain tile draws a face on <paramref name="side"/>. Off the map the
    /// face is drawn (0x0043F1F6..0x0043F224). <paramref name="drawnAsFog"/> is 0x0043E320's third
    /// argument: the tile is unexplored, outside Sight and possession, whether it shows as fog or as
    /// scanned terrain that reveals through fog.</summary>
    private bool DrawsFace(WorldState world, int x, int y, int side, TerrainFlags flags, bool drawnAsFog)
    {
        int nx = x + Dx8[side * 2], ny = y + Dy8[side * 2];
        if (!world.Contains(nx, ny))
        {
            return true;
        }

        TileState neighbour = world.Tile(nx, ny);
        // 0x0043F252..0x0043F275: such a tile faces an explored open neighbour with no room-wall
        // suppression, since the room builds no wall against an unexplored tile (wall-pieces.md).
        if (drawnAsFog && neighbour.IsExploredBy(_viewingPlayerId))
        {
            return !IsSolid(world, nx, ny);
        }

        bool scannedTerrain = neighbour.IsDiscoveredBy(_viewingPlayerId)
            && _database.TerrainById(neighbour.TerrainId).IsRevealedThroughFog;
        if ((!IsVisible(world, new TilePos(nx, ny)) && !scannedTerrain) || IsSolid(world, nx, ny))
        {
            return false;
        }

        return (flags & TerrainFlags.AllowRoomWalls) == 0 || !_ownWallsById[world.Tile(nx, ny).TerrainId];
    }

    /// <summary>A PlayerColouredWall owned by the hero player <c>[0x006F254C]</c>, whose faces
    /// 0x0043E860 takes from the hero wall pieces (0x0043F335..0x0043FC21).</summary>
    private static bool IsHeroWall(in TileState tile, TerrainFlags flags)
    {
        return (flags & TerrainFlags.PlayerColouredWall) != 0 && tile.OwnerPlayerId == PlayerIds.Good;
    }

    private RoomWalls WallsOrHeroFacesOf(WorldState world, int x, int y, in TileState tile, TerrainDef terrain)
    {
        RoomWalls walls = WallsOf(world, x, y, tile.TerrainId);
        return walls.IsEmpty && terrain.IsSolid ? HeroWallFacesOf(world, x, y, tile, terrain.Flags) : walls;
    }

    /// <summary>
    /// A hero wall's faces (0x0043E860, 0x0043F3A0..0x0043FC21). On each drawn side s the wall
    /// runs on toward A when the tile at direction 2s-2 is nav-solid or a closed secret door and the
    /// diagonal 2s-1 is neither; toward B likewise with 2s+2 and 2s+1. Running on both ways draws
    /// one whole piece, 8 where (s even and x even) or (s odd and y odd), else 7; otherwise two
    /// halves, quadrant s (A ? 6 : 5) and s+1 (B ? 6 : 4), all turned to s: the room scheme of
    /// wall-pieces.md section 2 with 4 and 5 swapped. The pieces are Herowall_LevelDefaultPart4..8
    /// (by name; the table behind world vtable +0x2A0 is unread).
    /// <para>Deviates: terrain solidity stands in for nav-solidity (a Secret Door hidden from the
    /// viewer counts as solid, <see cref="IsHiddenSecretDoor"/>), and an off-map tile counts as solid (vtable +0x208's off-map answer is unread).</para>
    /// </summary>
    private RoomWalls HeroWallFacesOf(WorldState world, int x, int y, in TileState tile, TerrainFlags flags)
    {
        if (!IsHeroWall(tile, flags))
        {
            return default;
        }

        RoomWalls faces = default;
        for (int side = 0; side < 4; side++)
        {
            if (!DrawsFace(world, x, y, side, flags, drawnAsFog: false))
            {
                continue;
            }

            int d = side * 2;
            bool a = Blocks(world, x, y, d - 2) && !Blocks(world, x, y, d - 1);
            bool b = Blocks(world, x, y, d + 2) && !Blocks(world, x, y, d + 1);
            faces = a && b
                ? faces.WithWhole(side, decorated: (side & 1) == 0 ? (x & 1) == 0 : (y & 1) == 1)
                : faces.WithHalves(side, a, b);
        }
        return faces;
    }

    private bool Blocks(WorldState world, int x, int y, int direction)
    {
        int nx = x + Dx8[direction & 7], ny = y + Dy8[direction & 7];
        return !world.Contains(nx, ny) || IsSolid(world, nx, ny);
    }

    /// <summary>A wall top's live scan: bit k set where neighbour k is on the map, seen by the viewer and open.
    /// DK2's scan (<c>0x0043FFC8..0x00440088</c>, floor-and-terrain-pieces.md "The quarters") needs the neighbour
    /// explored or the possession-view flag (<c>[ESP+0x38]</c>, from <c>0x0044DB70</c>); the remake reads that as
    /// <see cref="IsVisible"/>, which also admits a Sight region (ours: the scan has no Sight test), so a tile dug in the fog does not change a visible wall's top
    /// (owner, 2026-12-08: Level 2's Dwarves digging toward the player's wall drew its trim through the fog). The
    /// neighbour's grid bit 15 test of <c>0x004434F0</c> is not built, and terrain solidity stands in for vtable
    /// <c>+0x208</c> (nav-solid).</summary>
    private int TopEdges(WorldState world, int x, int y)
    {
        int mask = 0;
        for (int k = 0; k < 8; k++)
        {
            int nx = x + Dx8[k], ny = y + Dy8[k];
            if (world.Contains(nx, ny) && IsVisible(world, new TilePos(nx, ny)) && !IsSolid(world, nx, ny))
            {
                mask |= 1 << k;
            }
        }
        return mask;
    }

    /// <summary>An open tile's stored mask (<c>0x00450470</c>): bit k set where neighbour k is off
    /// the map or another terrain.</summary>
    private static int FloorEdges(WorldState world, int x, int y, byte terrainId)
    {
        int mask = 0;
        for (int k = 0; k < 8; k++)
        {
            int nx = x + Dx8[k], ny = y + Dy8[k];
            if (!world.Contains(nx, ny) || world.Tile(nx, ny).TerrainId != terrainId)
            {
                mask |= 1 << k;
            }
        }
        return mask;
    }

    /// <summary>The four quadrants' pieces, packed 3 bits each: quadrant q reads directions
    /// 2q − 2, 2q − 1 and 2q (NW reads W, NW, N), as (first, diagonal, last) bits 2, 1, 0.</summary>
    private static int QuarterPieces(int edges)
    {
        int packed = 0;
        for (int q = 0; q < 4; q++)
        {
            packed |= ClaimedQuarterPiece[QuadrantIndex(edges, q)] << (3 * q);
        }

        return packed;
    }

    private bool IsSolid(WorldState world, int x, int y)
    {
        return _solidById[ShownTerrainId(world, x, y)];
    }

    // DK2's eight directions N, NE, E, SE, S, SW, W, NW (0x006BC370).
    private static readonly int[] Dx8 = [0, 1, 1, 1, 0, -1, -1, -1];
    private static readonly int[] Dy8 = [-1, -1, 0, 1, 1, 1, 0, -1];

    /// <summary>
    /// The room wall chooser <c>0x00444F10</c> for a room that draws its own walls (Normal and
    /// DoubleQuad construction): a side with a visible AllowRoomWalls tile outside it gets a wall,
    /// whole where the room runs on both ways along a wall, else two halves.
    /// <para>Deviates as ADR-0392 lists: the same room is the same room terrain. A Secret Door hidden
    /// from the viewer is a wall here (<see cref="IsHiddenSecretDoor"/>). A whole side is the decorated piece 8 on the room's wall phase
    /// (<see cref="Decorated"/>).</para>
    /// </summary>
    private RoomWalls WallsOf(WorldState world, int x, int y, byte terrainId)
    {
        if (!_database.RoomsByTerrain.TryGetValue(terrainId, out RoomDef? room)
            || room.Construction is not (TileConstruction.Normal or TileConstruction.DoubleQuad or TileConstruction.HeroGate3By1
                or TileConstruction.HeroGate))
        {
            return default;
        }

        if (room.Construction == TileConstruction.HeroGate)
        {
            return HeroGateFinalWalls(world, x, y);
        }

        if (room.Construction == TileConstruction.HeroGate3By1)
        {
            ref TileState tile = ref world.Tile(x, y);
            if (HeroGateOrientation(world, x, y, tile) is not int orientation)
            {
                return default;
            }

            PieceSet floor = HeroGate3By1Floor(world, x, y, tile);
            RoomWalls gate = default;
            int face = (orientation + 2) & 3;
            for (int side = 0; side < 4; side++)
            {
                int nx = x + Dx8[side * 2], ny = y + Dy8[side * 2];
                if (!world.Contains(nx, ny) || SameRoomTile(world, nx, ny, tile)
                    || (world.FogOfWarEnabled && !world.Tile(nx, ny).IsExploredBy(_viewingPlayerId)))
                {
                    continue;
                }

                if (side == face)
                {
                    gate = gate.WithWholePiece(side, floor.WholePiece - 3, side - 1);
                }
                else if (TakesRoomWalls(world, nx, ny))
                {
                    gate = gate.WithWholePiece(side, 6, side - 1);
                }
            }
            return gate;
        }

        RoomWalls walls = default;
        for (int side = 0; side < 4; side++)
        {
            int d = side * 2;
            int nx = x + Dx8[d], ny = y + Dy8[d];
            if (!world.Contains(nx, ny) || !IsVisible(world, new TilePos(nx, ny))
                || !TakesRoomWalls(world, nx, ny))
            {
                continue;
            }

            bool runsOnA = RunsOn(world, x, y, terrainId, (d + 6) & 7, (d + 7) & 7);
            bool runsOnB = RunsOn(world, x, y, terrainId, (d + 2) & 7, (d + 1) & 7);
            walls = runsOnA && runsOnB
                ? walls.WithWhole(side, Decorated(world, x, y, side))
                : walls.WithHalves(side, runsOnA, runsOnB);
        }

        return walls;
    }

    /// <summary>The wall runs on past this tile: the tile along it is the same room and the
    /// diagonal behind it is a solid AllowRoomWalls tile.</summary>
    private bool RunsOn(WorldState world, int x, int y, byte terrainId, int along, int diagonal)
    {
        int sx = x + Dx8[along], sy = y + Dy8[along];
        int dx = x + Dx8[diagonal], dy = y + Dy8[diagonal];
        if (!world.Contains(sx, sy) || !world.Contains(dx, dy))
        {
            return false;
        }

        if (world.Tile(sx, sy).TerrainId != terrainId)
        {
            return false;
        }

        TerrainDef behind = _database.TerrainById(ShownTerrainId(world, dx, dy));
        return behind.IsSolid && ((behind.Flags & TerrainFlags.AllowRoomWalls) == TerrainFlags.AllowRoomWalls);
    }

    private bool TakesRoomWalls(WorldState world, int x, int y)
    {
        return ((_database.TerrainById(ShownTerrainId(world, x, y)).Flags & TerrainFlags.AllowRoomWalls) == TerrainFlags.AllowRoomWalls);
    }

    /// <summary>Where a creature is drawn: its height now, and its point and height a turn ago.</summary>
    private readonly record struct CreaturePlace(int Height, int PreviousX, int PreviousY, int PreviousHeight, bool Flying);

    private CreaturePlace PlaceOf(WorldState world, CreatureState creature)
    {
        int posX = creature.PosX, posY = creature.PosY;
        // A carried body stands on its carrier and moves with it. Its own previous point is already this turn's when it
        // updates after its carrier, so it is drawn between the carrier's points (our choice; DK2's look is not captured).
        CreatureState mover = creature.CarriedByCreatureId >= 0 && world.CreatureById(creature.CarriedByCreatureId) is { } carrier
            ? carrier : creature;
        bool flying = WaterSpeedRules.IsFlying(_database.CreatureById(creature.CreatureTypeId), creature);
        int height = flying ? FloorZ : CreatureGroundHeight(world,
            new FpPosition3(new Fp32(posX), new Fp32(posY), new Fp32(FloorZ))).Raw;
        int previousHeight = flying ? FloorZ : CreatureGroundHeight(world,
            new FpPosition3(new Fp32(mover.LastPosX), new Fp32(mover.LastPosY), new Fp32(FloorZ))).Raw;
        // State 75 raises the creature before insertion into the hand (0x0046EA60).
        if (creature.Dk2StateId == HandRules.PreparationState)
        {
            height = previousHeight = 0x2000;
        }

        // A hand drop's fall (hand-drop-presentation.md section 3): released a tile above the ordinary floor,
        // drawn down to the fall's height over the drop's turn and onto the ground over the landing's.
        if (creature.LandingPending)
        {
            height = FloorZ + creature.PosZ;
            previousHeight = FloorZ + creature.LastPosZ;
        }
        else if (IsLandingTurn(creature, world.CurrentTick))
        {
            previousHeight = FloorZ + creature.LastPosZ;
        }

        if (creature.Dk2StateId == ImpCreationRules.FallingState)
        {
            height += creature.PosZ;
            previousHeight += IsWorker(creature) && IsCreationTurn(creature) ? CreationPreviousHeight : creature.LastPosZ;
        }
        // A body sinking into a Prison or Combat Pit floor slot, or rising from its rim, is drawn at its own height; so is a
        // worker a possessed creature carries (its light alone shows) or threw.
        if (creature.Dk2StateId == CreatureDeathRules.DyingState || creature.BodySinkState != 0 || creature.Activity is CreatureActivity.Thrown or CreatureActivity.PossessionCarried)
        {
            height = FloorZ + creature.PosZ;
            previousHeight = FloorZ + creature.LastPosZ;
        }
        int previousX = mover.LastPosX, previousY = mover.LastPosY;
        if (PortalExitIsRelocation(world, creature))
        {
            previousX = posX;
            previousY = posY;
            previousHeight = height;
        }

        return new CreaturePlace(height, previousX, previousY, previousHeight, flying);
    }

    /// <summary>Every creature, in the simulation's own order (which is spawn order).</summary>
    public IEnumerable<CreatureView> Creatures(WorldState world)
    {
        if (world is null)
        {
            throw new ArgumentNullException(nameof(world));
        }

        PrunePortalPoses(world);

        foreach (CreatureState creature in world.Creatures)
        {
            // 0x00483351: a worker in a possessed creature's arms is not drawn.
            if (creature.InHand || creature.Dk2StateId == PossessionCarryRules.CarriedState)
            {
                continue;
            }

            if (LocalPickups.Contains(new CreatureId(creature.Id)))
            {
                continue;
            }
            // The finale Reaper's draw bit (+0xF3 bit 0) is off from state 228 until 230.
            if (creature.ReaperHidden)
            {
                continue;
            }

            if (IsMistressBedEntrance(world, creature) || IsMistressBedExit(world, creature))
            {
                continue;
            }

            TilePos position = creature.Tile;
            if (!IsVisible(world, position))
            {
                continue;
            }

            _creatureMeshes.TryGetValue(creature.CreatureTypeId, out AssetRef mesh);

            int posX = creature.PosX, posY = creature.PosY;
            CreaturePlace place = PlaceOf(world, creature);
            bool flying = place.Flying;
            int height = place.Height, previousHeight = place.PreviousHeight, previousX = place.PreviousX, previousY = place.PreviousY;
            bool creationJump = IsCreationJump(creature, world.CurrentTick);
            int yaw = (creature.Heading + 1024) & 2047, pitch = 0, roll = 0;
            bool meleeAnimation = IsMeleeAnimation(creature, world.CurrentTick);
            bool castAnimation = IsCastAnimation(creature, world.CurrentTick);
            bool trainingAnimation = IsTrainingAnimation(creature);
            bool entranceAnimation = creature.Dk2StateId == PortalRules.JoiningState;
            bool bedExitPose = IsBedExitPose(creature, world.CurrentTick);
            bool downedPose = UsesDownedPose(creature);
            bool playsAnimation = !bedExitPose && !downedPose && PlaysMappedAnimation(world, creature, world.CurrentTick);
            AssetRef animation = AnimationFor(world, creature, world.CurrentTick);
            bool formArt = FormArt(creature, world.CurrentTick) is not null;
            if (formArt)
            {
                playsAnimation = true;
                meleeAnimation = false;
                castAnimation = false;
                trainingAnimation = false;
                entranceAnimation = false;
                bedExitPose = false;
            }
            bool draggingAnimation = animation == _creatureAnimations[creature.CreatureTypeId]["carrying_body"];
            if (draggingAnimation)
            {
                playsAnimation = true;
                meleeAnimation = false;
                castAnimation = false;
                trainingAnimation = false;
                entranceAnimation = false;
                bedExitPose = false;
            }
            bool stationaryMovement = animation == _creatureAnimations[creature.CreatureTypeId]["movement_idle"];
            // The marks are the requested walk (1) or run (2) slot's (0x0048C5D0 indexes them by the slot asked for, whatever clip
            // the fallback resolver installs); the other clips this view plays have no authored footsteps it can name.
            bool travelling = !meleeAnimation && !castAnimation && !trainingAnimation && !entranceAnimation
                && !stationaryMovement && !draggingAnimation && !formArt && IsTravelAnimation(creature);
            CreatureDef definition = _database.CreatureById(creature.CreatureTypeId);
            int footstepSlot = travelling ? (int)OrdinaryMovementArt.SlotFor(world, definition, creature) : 0;
            bool reaperAction = ReaperActionArt(creature, definition) is not null;
            if (stationaryMovement || bedExitPose || formArt || UsesRawActionAnimation(creature) || reaperAction
                || creature.IdleAction is IdleActionId.Knockdown or IdleActionId.GetUp
                // Between pulses the chair shows art 25 (0x0048C124), which the install ships as a still, seated model, not a clip:
                // the art is the model to draw (ElectricChairRenderingTests reads the file).
                || creature is { IdleAction: IdleActionId.TortureChair, TortureVisualVariant: CreatureState.NoTortureVisualVariant })
            {
                mesh = animation;
            }

            if (creature.Activity == CreatureActivity.Dead || downedPose)
            {
                mesh = _creatureCorpses[creature.CreatureTypeId];
            }

            if (AttachedWheel(world, creature) is { } wheel)
            {
                mesh = animation;
                posX = wheel.PosX;
                posY = wheel.PosY;
                height = wheel.Height;
                yaw = wheel.MeshYaw;
                pitch = wheel.Pitch;
                roll = wheel.Roll;
                if (pitch == 0)
                {
                    int side = (wheel.Heading >> 9) & 3;
                    posX += Dx8[side * 2] * 0x1C2;
                    posY += Dy8[side * 2] * 0x1C2;
                }
                else
                {
                    height += 0x200;
                }

                previousX = posX;
                previousY = posY;
                previousHeight = height;
            }

            yield return new CreatureView(
                creature.Id,
                creature.OwnerPlayerId,
                posX,
                posY,
                mesh,
                animation,
                creature.GoldHeld, height, yaw, pitch, roll, previousX, previousY,
                playsAnimation || creationJump, draggingAnimation || formArt || (creature.Activity != CreatureActivity.Dying && !meleeAnimation && !castAnimation
                    && !IsFallbackLanding(creature) && !trainingAnimation && !entranceAnimation
                    && !IsDropRecoveryAnimation(creature) && !creationJump && !SlapRules.IsReaction(creature.Dk2StateId)
                    && !UsesRawActionAnimation(creature) && !reaperAction
                    && creature.IdleAction is not (IdleActionId.Knockdown or IdleActionId.GetUp)),
                draggingAnimation || formArt ? null : creationJump ? new GameTick(creature.StateEnteredTick + 1)
                    : reaperAction ? ReaperActionStart(creature, definition)
                    : trainingAnimation ? new GameTick(creature.TrainingActionStartedTick)
                    : meleeAnimation || castAnimation ? new GameTick(creature.SwingStartTick)
                    : IsFallbackLanding(creature) || IsDropStun(creature) ? new GameTick(creature.DroppedTick)
                    : (entranceAnimation || IsEatingAnimation(creature) || IsDropRecoveryAnimation(creature)
                        || SlapRules.IsReaction(creature.Dk2StateId)
                        || IsWorkshopWorkAnimation(creature, world.CurrentTick)) && creature.StateEnteredTick >= 0
                    ? new GameTick(creature.StateEnteredTick) : null,
                !meleeAnimation && !castAnimation && !trainingAnimation && !entranceAnimation && !stationaryMovement && !draggingAnimation
                    && !formArt && IsTravelAnimation(creature) ? MovementAnimationSpeed(creature) : null,
                animationPaused: creature.FrozenTicks > 0,
                animationDeferred: draggingAnimation,
                previousHeight: previousHeight,
                animationInitialMovementSpeed: !stationaryMovement && !draggingAnimation && !formArt && IsTravelAnimation(creature)
                    ? new Fp32(creature.Body.MaxSpeed >> 4) : null,
                // DK2's body is a new thing (0x00487C70) without +0x92, and LOL-DiePose has no point 10001: a corpse
                // gives off no gem dust, though our creature keeps the bit (Q907).
                gemCarrier: creature.GemCarrier && creature.Activity != CreatureActivity.Dead,
                burningRed: CreatureBurningVisual.ShowsRed(creature, definition.Flags),
                footstepMarks: footstepSlot == 0 ? default : definition.FootstepMarksOf(footstepSlot),
                soundCategory: definition.SoundCategory,
                // Creature +0x3EA bit 21 (0x00488CB2): grounded, on a Water tile. Ours tests the tile and the flight rule the
                // water speed uses; the native gate also compares the height with the tile's (+0x26), unread (STRONGLY INFERRED).
                wading: !flying && _database.TerrainById(world.Tile(position).TerrainId).IsWater)
            {
                // Segmented clips use the current segment for both endpoints:
                // the runtime keeps no previous segment flags.
                AnimationPose = !draggingAnimation && !formArt && (UsesRawActionAnimation(creature)
                    || creature.IdleAction is IdleActionId.GetUp or IdleActionId.Whip or IdleActionId.Knockdown)
                    ? new CreatureAnimationPose(creature.ActionAnimationPreviousPhase, creature.ActionAnimationPhase,
                        creature.ActionAnimationFlags, creature.ActionAnimationFlags) : null,
                PreviousHeading = creature.LandingPending || IsLandingTurn(creature, world.CurrentTick)
                    ? new Dk2Angle((ushort)creature.PreviousHeading) : null,
                Alpha = ReaperDrawAlpha(creature, definition),
                WhiteTint = (definition.Flags & CreatureFlags.IsHorny) == CreatureFlags.IsHorny,
                UniqueSkin = UniqueCreatureSkin.Wears(world, _database, creature),
                FireFeet = HornyFireFeet.KindOf(creature, definition, _database.TerrainById(world.Tile(position).TerrainId)),
                HeadFire = FireyHead.CreatureBurns(creature),
                ChairCrackle = ChairVictimArcs.Shows(creature),
                Trails = _trailMarks.Of(creature, definition, IsClip(creature, animation, "fighting") || animation == _meleePreviews[creature.CreatureTypeId],
                    IsClip(creature, animation, "casting"), world.CurrentTick),
                FloorHeight = FloorHeightRules.At(world, _database, creature.PosX, creature.PosY),
            };
        }
    }

    private bool IsClip(CreatureState creature, AssetRef animation, string clip)
    {
        return animation == _creatureAnimations[creature.CreatureTypeId][clip];
    }

    /// <summary>Objects attached through the native drag slot share art 19 with bodies (0x0048BE50).
    /// The managed object slot also holds the Portal Gem through native +0x3C3, which does not select drag art.</summary>
    private static bool IsDraggingThing(WorldState world, CreatureState creature)
    {
        return creature.CarriedCreatureId >= 0
            || (creature.CarriedObjectId >= 0 && world.ObjectById(creature.CarriedObjectId) is ObjectState thing
                && thing.BeingDragged);
    }

    /// <summary>
    /// Every object, in the simulation's own order (which is spawn order).
    ///
    /// <para>Spawn order rather than tile order, deliberately and for the same
    /// reason creatures are: it is the order the simulation holds them in, so a
    /// renderer that diffs two frames sees a stable sequence, and an object that
    /// moves does not jump position in the list.</para>
    /// </summary>
    public IEnumerable<ObjectView> Objects(WorldState world)
    {
        if (world is null)
        {
            throw new ArgumentNullException(nameof(world));
        }

        foreach (ObjectState instance in world.Objects)
        {
            if (!instance.DrawEnabled || instance.InHand || LevelGemIdle.IsInCarrierArms(instance))
            {
                continue;
            }

            if (instance.ObjectTypeId == HatcheryRules.EggObjectId && instance.ProcessState == 24
                && instance.ProcessAgeTicks < 16)
            {
                continue;
            }

            var position = new TilePos(
                instance.TileIndex % world.Width, instance.TileIndex / world.Width);
            if (!IsVisible(world, position) || BedHidden(world, instance))
            {
                continue;
            }

            yield return Placed(world, instance, position);
        }
    }

    private static bool IsBedExitPose(CreatureState creature, GameTick tick)
    {
        return creature.Dk2StateId == ImpStates.Wandering && creature.LastBedExitTick.Value >= 0
        && creature.LastBedExitTick.Value == tick.Value - 1;
    }

    /// <summary>
    /// The animation key for a creature's current activity.
    ///
    /// <para>The mapping is <c>CreatureActivity</c> → the snake_case name in
    /// <see cref="AssetCatalogue.CreatureAnimations"/>, and the two lists are
    /// asserted equal by <c>AssetCatalogueTests</c> — so a new activity fails a
    /// test rather than silently rendering as nothing.</para>
    /// </summary>
    public AssetRef AnimationFor(WorldState world, CreatureState creature, GameTick tick)
    {
        if (world is null)
        {
            throw new ArgumentNullException(nameof(world));
        }
        if (creature is null)
        {
            throw new ArgumentNullException(nameof(creature));
        }

        CreatureDef definition = _database.CreatureById(creature.CreatureTypeId);
        if (UsesDownedPose(creature))
        {
            return _creatureAnimations[creature.CreatureTypeId]["dead"];
        }
        if (FormArt(creature, tick) is AssetRef form)
        {
            return form;
        }
        if (IsDraggingThing(world, creature) && !CreatureDeathRules.IsDying(creature)
            && !IsCreationJump(creature, tick) && !creature.PossessionFlightForm && creature.ChickenTicks == 0
            && creature.IdleAction != IdleActionId.TortureChair && ReaperActionArt(creature, definition) is null)
        {
            return _creatureAnimations[creature.CreatureTypeId]["carrying_body"];
        }
        if (UsesRawActionAnimation(creature))
        {
            string role = (creature.ActionAnimationFlags & ActionAnimationFlags.Alternate) != 0
                ? "preview_alternate"
                : AssetCatalogue.CreaturePreviewAnimation(AnimationTimingRules.ResolveArtSlot(definition, creature.ActionArtSlot));
            return AssetRef.ForCreature(definition.Name, AssetKind.Animation, role);
        }
        if (ReaperActionArt(creature, definition) is int reaperArt)
        {
            return AssetRef.ForCreature(definition.Name, AssetKind.Animation, AssetCatalogue.CreaturePreviewAnimation(reaperArt));
        }
        if (creature.IdleAction is IdleActionId.GetUp or IdleActionId.Whip or IdleActionId.Knockdown)
        {
            return (creature.ActionAnimationFlags & ActionAnimationFlags.Alternate) != 0
                ? AssetRef.ForCreature(definition.Name, AssetKind.Animation, "preview_alternate")
                : _creatureAnimations[creature.CreatureTypeId][creature.IdleAction switch
                {
                    IdleActionId.Whip => "whipping",
                    IdleActionId.Knockdown => "stunned",
                    _ => "getting_up",
                }];
        }
        if (creature.IdleAction == IdleActionId.TortureChair)
        {
            // The chooser's chair arm (0x0048C124): art 25 while the variant byte is 0xFF, an electrocute art while a pulse
            // holds it. Ours takes the creature's own art wherever its record names one, as DK2 does with Torture Details on.
            return _creatureAnimations[creature.CreatureTypeId][AssetCatalogue.ElectricChairAnimation(
                creature.TortureVisualVariant == CreatureState.NoTortureVisualVariant ? null : creature.TortureVisualVariant)];
        }
        if (IsBedExitPose(creature, tick))
        {
            return _creatureAnimations[creature.CreatureTypeId]["moving_to_job"];
        }

        if (IsCreationJump(creature, tick))
        {
            return _creatureAnimations[creature.CreatureTypeId]["creation_jump"];
        }

        string clip = creature.Activity == CreatureActivity.CarryingBody && creature.CarriedCreatureId < 0
            ? "moving_to_job" : ActivityKeySegment(creature.Activity);
        bool plainMovement = false;
        if (creature.Dk2StateId == PortalRules.JoiningState)
        {
            clip = "entrance";
        }
        else if (IsDropRecoveryAnimation(creature))
        {
            // The drop's -Fallback runs on into the stun: action 52 keeps a matching clip still playing (0x004967B7).
            clip = creature.Dk2StateId == DropLandingRules.GettingUpState
            ? "getting_up" : IsDropStun(creature) ? "landing" : "stunned";
        }
        else if (SlapRules.IsReaction(creature.Dk2StateId))
        {
            clip = "slapped";   // action 19, the -Recoil clip (0x0046F1F0)
        }
        else if (IsTrainingAnimation(creature))
        {
            clip = creature.TrainingActionId == (byte)TrainingActionKind.Spell ? "casting" : "fighting";
        }
        else if (creature.Dk2StateId == DropLandingRules.LandingState)
        {
            clip = IsFallbackLanding(creature) ? "landing" : "idle";
        }
        else if (IsMeleeAnimation(creature, tick))
        {
            clip = "fighting";
        }
        else if (IsCastAnimation(creature, tick))
        {
            clip = "casting";
        }
        else if (IsWorkshopWorkAnimation(creature, tick))
        {
            clip = "working";
        }
        else if (IsEatingAnimation(creature))
        {
            clip = "eating";
        }
        // The chooser has no arm for the thrown states, so a thrown worker stands (0x0048BE50).
        else if (creature.Activity == CreatureActivity.Thrown
            || (creature.ActionArtSlot == OrdinaryStandingArtSlot && !CreatureCurrentAction.IsRunning(creature, tick)))
        {
            clip = "movement_idle";
        }
        // A still shuffler keeps its shuffle: the chooser's standing arm excludes mode 2 (0x0048C32B).
        else if (!creature.Possessed && IsTravelAnimation(creature) && MovementAnimationSpeed(creature).Raw == 0
            && creature.SpeedMode != CreatureSpeedMode.Shuffle)
        {
            clip = "movement_idle";
        }
        else if (IsStillShuffle(creature, tick))
        {
            clip = "moving_to_job";
            plainMovement = true;
        }
        else if (creature.Activity is CreatureActivity.Imprisoned or CreatureActivity.AtWork or CreatureActivity.PitFighting or CreatureActivity.Idle or CreatureActivity.Fighting
                     or CreatureActivity.Following
            && IsTravelAnimation(creature))
        {
            clip = creature.Running ? "running" : "moving_to_job";
            plainMovement = true;
        }
        else if (creature.Activity == CreatureActivity.Working
            && definition.Name.Equals("Imp", StringComparison.OrdinalIgnoreCase))
        {
            clip = creature.LastTaskKind switch
            {
                ImpTaskKind.Claim => "claiming",
                ImpTaskKind.Reinforce or ImpTaskKind.Fix => "reinforcing",
                _ => clip,
            };
        }
        else if (creature.Activity is CreatureActivity.Fighting or CreatureActivity.Following)
        {
            clip = "idle";
        }
        else if (creature.Running && IsTravelAnimation(creature))
        {
            clip = "running";
            plainMovement = true;
        }
        else if (IsTravelAnimation(creature))
        {
            plainMovement = true;
        }

        if (plainMovement && !CreatureCurrentAction.IsRunning(creature, tick))
        {
            return OrdinaryMovementAnimation(world, creature, definition, clip);
        }
        return _creatureAnimations[creature.CreatureTypeId][clip];
    }

    /// <summary>The chooser's moving arms with no action running (0x0048C3AB-0x0048C4E2, <see cref="OrdinaryMovementArt"/>):
    /// the drunk (34), shuffle (38) and enemy-floor (40) walks draw their own art. A slot the creature lacks resolves as
    /// 0x00494880 does, to the walk (slot 1), so a drunk runner without art 34 walks. Otherwise the travel clip stands.</summary>
    private AssetRef OrdinaryMovementAnimation(WorldState world, CreatureState creature, CreatureDef definition, string clip)
    {
        MovementArtSlot asked = OrdinaryMovementArt.SlotFor(world, definition, creature);
        int resolved = AnimationTimingRules.ResolveArtSlot(definition, (int)asked);
        Dictionary<string, AssetRef> clips = _creatureAnimations[creature.CreatureTypeId];
        // Drawn only as a clip: every shipped 34, 38 and 40 is a type-6 animation, a still resource would keep the travel clip.
        if (resolved is (int)MovementArtSlot.Drunken or (int)MovementArtSlot.Shuffling or (int)MovementArtSlot.EnemyFloor
            && definition.ArtSlot(resolved).ResourceType == AnimatedArtType)
        {
            return clips[MovementArtRoles[resolved]!];
        }
        return resolved == (int)MovementArtSlot.Walking && asked == MovementArtSlot.Drunken && clip == "running"
            ? clips["moving_to_job"] : clips[clip];
    }

    /// <summary>A creature in shuffle mode (+0x3BB 2) with no route and no action running: the chooser asks its shuffle art
    /// still or moving (0x0048C32B). Not mirrored, the declared low residue of Q994: the action table's gate on the
    /// override (0x006E41AC, unread) and the earlier carrier and state-76 arms, which the view orders by its own clips.</summary>
    private static bool IsStillShuffle(CreatureState creature, GameTick tick)
    {
        return creature.SpeedMode == CreatureSpeedMode.Shuffle && !creature.Possessed && !IsTravelAnimation(creature)
            && !CreatureCurrentAction.IsRunning(creature, tick);
    }

    private const byte AnimatedArtType = 6;

    /// <summary>The preview role of each movement art slot (34, 38, 40), indexed by slot; null elsewhere.</summary>
    private static readonly string?[] MovementArtRoles = BuildMovementArtRoles();

    private static string?[] BuildMovementArtRoles()
    {
        string?[] roles = new string?[CreatureDef.ArtSlotCount];
        foreach (MovementArtSlot slot in new[] { MovementArtSlot.Drunken, MovementArtSlot.Shuffling, MovementArtSlot.EnemyFloor })
        {
            roles[(int)slot] = AssetCatalogue.CreaturePreviewAnimation((int)slot);
        }
        return roles;
    }

    /// <summary>The chooser's form arms, after its dying arm and a new worker's jump (0x0048C080, 0x0048C0B0): a creature
    /// in flight form (+0x3E6 bit 11) draws object 12's art #0 (the Bat's), one under the Chicken spell (timer +0x44B)
    /// object 9's (the Chicken's), whatever its state or action; null otherwise. A body is a separate thing (0x004B0F20).
    /// The Chicken's rate scalar (its body speed) is not mirrored: the clip plays at its own rate.</summary>
    private AssetRef? FormArt(CreatureState creature, GameTick tick)
    {
        if (creature.Activity is CreatureActivity.Dying or CreatureActivity.Dead || IsCreationJump(creature, tick))
        {
            return null;
        }
        return creature.PossessionFlightForm ? _batArt : creature.ChickenTicks > 0 ? _chickenArt : null;
    }

    private readonly AssetRef? _batArt, _chickenArt;

    // Enable only the existing source mappings whose action is represented by this view.
    // Other job actions still need their own art slots and clocks.
    public bool PlaysMappedAnimation(WorldState world, CreatureState creature, GameTick tick)
    {
        if (world is null)
        {
            throw new ArgumentNullException(nameof(world));
        }
        if (creature is null)
        {
            throw new ArgumentNullException(nameof(creature));
        }
        return FormArt(creature, tick) is not null || IsStillShuffle(creature, tick) || IsDraggingThing(world, creature) || UsesRawActionAnimation(creature) || creature.IdleAction is IdleActionId.Knockdown or IdleActionId.GetUp
        || ReaperActionArt(creature, _database.CreatureById(creature.CreatureTypeId)) is not null
        || creature.Dk2StateId is DropLandingRules.LandingState or PortalRules.JoiningState || IsTrainingAnimation(creature)
        || IsMeleeAnimation(creature, tick) || IsCastAnimation(creature, tick)
        || IsEatingAnimation(creature) || IsDropRecoveryAnimation(creature) || SlapRules.IsReaction(creature.Dk2StateId)
        || IsWorkshopWorkAnimation(creature, tick) || creature.Activity switch
        {
            CreatureActivity.Idle or CreatureActivity.Sleeping or CreatureActivity.Dying or CreatureActivity.Fighting
                or CreatureActivity.BeingTortured or CreatureActivity.CarryingBody or CreatureActivity.Thrown => true,
            CreatureActivity.Working => creature.LastTaskKind is ImpTaskKind.Excavate or ImpTaskKind.Mine
                or ImpTaskKind.Claim or ImpTaskKind.Reinforce or ImpTaskKind.Fix,
            _ => IsTravelAnimation(creature),
        };
    }

    /// <summary>The resolved art a Reaper's own action plays (campaign-win-sequence.md §3, keeper-spell-reaper.md): the
    /// landing's 59 (art 3), the roar's 46 (art 35) and the pickup's 47 (art 23), in the states that start them and in
    /// the departure that keeps 47 or starts 46; null for any other creature or state. The simulation keeps these
    /// actions in <see cref="CreatureState.ReaperActionId"/>, not in the shared action clock.</summary>
    private static int? ReaperActionArt(CreatureState creature, CreatureDef definition)
    {
        if ((definition.Flags & CreatureFlags.IsHorny) != CreatureFlags.IsHorny || creature.ReaperActionId == 0
            || creature.Dk2StateId is not (FinaleRules.AppearState or FinaleRules.RoarState or FinaleRules.PickUpGemState
                or ReaperRules.GreetingState or ReaperRules.DepartingState))
        {
            return null;
        }

        int art = creature.ReaperActionId switch
        {
            FinaleRules.ArrivalAction => FinaleRules.ArrivalArt,
            FinaleRules.RoarAction => ReaperRules.RoarArt,
            FinaleRules.PickupAction => FinaleRules.PickupArt,
            _ => 0,
        };
        return art == 0 ? null : AnimationTimingRules.ResolveArtSlot(definition, art);
    }

    /// <summary>When a Reaper's action clip started: its state's entry, but for the pickup's action 47 kept into the departure.
    /// State 242 (<c>0x00474CE5</c>) leaves a running action 47 alone, so the clip goes on from the pickup's start and holds
    /// its last frame, the gem raised, while the Reaper fades; the start is the action's end less its counted hold.</summary>
    private static GameTick? ReaperActionStart(CreatureState creature, CreatureDef definition)
    {
        if (creature.Dk2StateId == ReaperRules.DepartingState && creature.ReaperActionId == FinaleRules.PickupAction)
        {
            return new GameTick(creature.ActionUntilTick - AnimationTimingRules.CountedHoldTicks(definition, FinaleRules.PickupArt, 1));
        }

        return creature.StateEnteredTick >= 0 ? new GameTick(creature.StateEnteredTick) : null;
    }

    /// <summary>A Reaper's fade (creature <c>+0x8F</c>) in the states that write it: the finale's vanish and landing
    /// (228, 230) and the summoned Reaper's materializing and departure (236, 242); opaque otherwise.</summary>
    private static byte ReaperDrawAlpha(CreatureState creature, CreatureDef definition)
    {
        return (definition.Flags & CreatureFlags.IsHorny) == CreatureFlags.IsHorny
            && creature.Dk2StateId is FinaleRules.VanishState or FinaleRules.AppearState
                or ReaperRules.MaterializingState or ReaperRules.DepartingState
            ? creature.ReaperAlpha : byte.MaxValue;
    }

    private static bool UsesRawActionAnimation(CreatureState creature)
    {
        return creature.IdleAction is IdleActionId.Alarm or IdleActionId.CryptRest || CasinoActionRules.IsCasinoAction(creature.IdleAction)
            || CombatPitSystem.IsSpectatorCheer(creature.CombatPitAction) || SwingsAtTile(creature);
    }

    // A tunneller's dig (actions 1 and 2) and a hero's blow at a room (action 11) play art 5, the melee swing.
    private static bool SwingsAtTile(CreatureState creature)
    {
        return creature.Activity == CreatureActivity.AtWork && creature.ActionArtSlot != 0
            && (creature.Tunnel.Digging || creature.ClaimAction.Kind == ClaimActionKind.AttackRoom);
    }

    private static bool UsesDownedPose(CreatureState creature)
    {
        const int downedPoseArtSlot = 41;
        return creature.Activity == CreatureActivity.Dying && creature.ActionArtSlot == downedPoseArtSlot;
    }

    private readonly Dictionary<byte, int> _meleeHoldTicks = [];
    private void PrunePortalPoses(WorldState world)
    {
        if (!ReferenceEquals(_portalPoseWorld, world))
        {
            _portalPoseWorld = world;
            _portalPoseTick = world.CurrentTick;
            _portalPoses.Clear();
            _stalePortalPoseIds.Clear();
            return;
        }
        if (_portalPoseTick == world.CurrentTick)
        {
            return;
        }

        _portalPoseTick = world.CurrentTick;
        _stalePortalPoseIds.Clear();
        foreach (KeyValuePair<int, (CreatureState Creature, GameTick JoiningTick, GameTick? ExitTick)> entry in _portalPoses)
        {
            CreatureState? creature = world.CreatureById(entry.Key);
            if (creature is null || !ReferenceEquals(creature, entry.Value.Creature)
                || (entry.Value.ExitTick.HasValue && entry.Value.ExitTick != world.CurrentTick)
                || (creature.Dk2StateId != PortalRules.JoiningState
                    && world.CurrentTick.Value - entry.Value.JoiningTick.Value > 1))
            {
                _stalePortalPoseIds.Add(entry.Key);
            }
        }
        foreach (int id in _stalePortalPoseIds)
        {
            _portalPoses.Remove(id);
        }

        _stalePortalPoseIds.Clear();
    }

    private bool PortalExitIsRelocation(WorldState world, CreatureState creature)
    {
        if (creature.Dk2StateId == PortalRules.JoiningState)
        {
            _portalPoses[creature.Id] = (creature, world.CurrentTick, null);
            return false;
        }
        if (!_portalPoses.TryGetValue(creature.Id, out (CreatureState Creature, GameTick JoiningTick, GameTick? ExitTick) previous)
            || !ReferenceEquals(previous.Creature, creature))
        {
            return false;
        }

        if (previous.ExitTick.HasValue)
        {
            if (previous.ExitTick == world.CurrentTick)
            {
                return true;
            }

            _portalPoses.Remove(creature.Id);
            return false;
        }
        if (world.CurrentTick.Value - previous.JoiningTick.Value > 1)
        {
            _portalPoses.Remove(creature.Id);
            return false;
        }
        // Entrance already moved the mesh; interpolating its root from the centre repeats that motion.
        _portalPoses[creature.Id] = (creature, previous.JoiningTick, world.CurrentTick);
        return true;
    }

    private static bool IsDropRecoveryAnimation(CreatureState creature)
    {
        return creature.Dk2StateId is DropLandingRules.StunnedState or DropLandingRules.GettingUpState;
    }

    private static bool IsTrainingAnimation(CreatureState creature)
    {
        return creature.CurrentJob == JobType.Train && creature.TrainingActionId != 0
            && creature.TrainingActionStartedTick >= 0 && !creature.InHand
            && CreatureStateMachine.UpdatingCategory(creature) == CreatureStateCategory.Training;
    }

    /// <summary>State 76's chooser arm (<c>0x0048C256</c>): anyone but an evil worker gets art slot 24, the
    /// <c>-Fallback</c> clip, installed at once and played once; an evil worker loops slot 20.</summary>
    private bool IsFallbackLanding(CreatureState creature)
    {
        return creature.Dk2StateId == DropLandingRules.LandingState && FallsBackOnLanding(creature);
    }

    private bool FallsBackOnLanding(CreatureState creature)
    {
        return (_database.CreatureById(creature.CreatureTypeId).Flags & (CreatureFlags.IsWorker | CreatureFlags.IsEvil))
            != (CreatureFlags.IsWorker | CreatureFlags.IsEvil);
    }

    /// <summary>The stun a hand drop's landing set, the turn after the drop: its art is the clip the fall started.</summary>
    private bool IsDropStun(CreatureState creature)
    {
        return creature.Dk2StateId == DropLandingRules.StunnedState && creature.StateEnteredTick == creature.DroppedTick + 1
            && FallsBackOnLanding(creature);
    }

    /// <summary>The turn a hand drop landed: the previous height is still the fall's (<c>HandSystem</c>'s landing).</summary>
    private static bool IsLandingTurn(CreatureState creature, GameTick tick)
    {
        return creature.LastPosZ == DropLandingRules.FallingHeight && creature.PosZ == 0
            && tick.Value == creature.DroppedTick + 2;
    }

    /// <summary>Action 32 runs in state 65 (<c>0x00470860</c>): the manufacturer plays art slot 22, or the melee swing
    /// DK2 falls back to when the creature has none (<c>0x00494880</c>), from the turn state 64 begins the action,
    /// which is state 65's entry, to its end (<see cref="WorkshopStep"/>; ADR-0685).</summary>
    private static bool IsWorkshopWorkAnimation(CreatureState creature, GameTick tick)
    {
        return creature.Dk2StateId == WorkshopStep.WorkingState && !creature.InHand
        && tick.Value < creature.ActionUntilTick;
    }

    private static bool IsEatingAnimation(CreatureState creature)
    {
        // 95: a hand-fed creature's action 26 plays art 13 (0x00463BC2), as the hatchery's meal does in 94.
        return creature.Dk2StateId is EatingRules.AfterMealState or PrisonRules.AfterEatingState or DropDeliveryRules.HandFedEatingState;
    }

    private readonly Dictionary<byte, int> _castHoldTicks = [];
    /// <summary>A worker plays its slot-32 jump (imp-jump(iw)) for the one update the chooser sees it in state 214:
    /// the update after its creation, whose physical pass drops it to the floor. 0x0048BE50's 214 arm installs the
    /// clip at once, and on the next update the landing's state 11 installs the standing pose at once, so only the
    /// clip's opening frames show (imp-create-position.md, "State 214 animation"). The creation turn keeps the
    /// ordinary pose.</summary>
    private bool IsCreationJump(CreatureState creature, GameTick tick)
    {
        return creature.Dk2StateId == ImpCreationRules.FallingState && creature.StateEnteredTick >= 0
        && tick.Value == creature.StateEnteredTick + 1 && IsWorker(creature);
    }

    private bool IsWorker(CreatureState creature)
    {
        return (_database.CreatureById(creature.CreatureTypeId).Flags & CreatureFlags.IsWorker) != 0;
    }

    /// <summary>The turn of creation: <see cref="ImpCreationRules"/> starts both heights at the birth height and its
    /// first step moves the previous one.</summary>
    private static bool IsCreationTurn(CreatureState creature)
    {
        return creature.PosZ == ImpCreationRules.BirthHeightAboveFloor && creature.LastPosZ == ImpCreationRules.BirthHeightAboveFloor
        && creature.CreationVelocityZ == 0;
    }

    /// <summary>HYPOTHESIS: the worker arm makes the creature at shot Z + 0x20, which construction copies into the
    /// previous position +0xF6, then moves only the current one to Z + 0x800; drawn from previous to current, the
    /// worker rises over its creation turn before it falls (imp-create-position.md). The draw's use of +0xF6 is unread.</summary>
    private const int CreationPreviousHeight = 0x20;

    private bool IsCastAnimation(CreatureState creature, GameTick tick)
    {
        // A corpse keeps the swing it died in (Die skips EndAction), but DK2's body is a new thing drawing only its
        // death pose (0x00487C70, art 41), so no swing clip plays on it (Q907: the Lord kept swinging after he died).
        if (creature.Activity == CreatureActivity.Dead)
        {
            return false;
        }

        if (creature.SwingInProgress)
        {
            return creature.SwingKind is DK2.Simulation.Combat.SpellRules.SpellCast
                or DK2.Simulation.Combat.SpellRules.FreeAimCast;
        }

        if (creature.Possessed
            || creature.Activity is not (CreatureActivity.Fighting or CreatureActivity.PitFighting)
            || creature.SwingTargetKind == DK2.Simulation.Combat.FightTargetKind.None
            || creature.SwingSpellSlot >= creature.SpellStamps.Length
            || creature.SpellStamps[creature.SwingSpellSlot] != creature.SwingStartTick
            || creature.AttackType is not (DK2.Simulation.Combat.CombatRules.AttackMode.SpellAtCreature
                or DK2.Simulation.Combat.CombatRules.AttackMode.SpellAtThing
                or DK2.Simulation.Combat.CombatRules.AttackMode.SpellAtAlly))
        {
            return false;
        }

        if (!_castHoldTicks.TryGetValue(creature.CreatureTypeId, out int hold))
        {
            CreatureDef definition = _database.CreatureById(creature.CreatureTypeId);
            int slot = AnimationTimingRules.ResolveArtSlot(definition, 6);
            _castHoldTicks[creature.CreatureTypeId] = hold = AnimationTimingRules.ActionHoldTicks(definition.ArtSlot(slot));
        }
        long elapsed = tick.Value - creature.SwingStartTick;
        return elapsed >= 0 && elapsed < hold;
    }

    private bool IsMeleeAnimation(CreatureState creature, GameTick tick)
    {
        // As IsCastAnimation: a corpse draws its death pose, never the swing it died in.
        if (creature.Activity == CreatureActivity.Dead || creature.SwingKind != DK2.Simulation.Combat.SpellRules.MeleeSwing)
        {
            return false;
        }

        if (creature.SwingInProgress)
        {
            return true;
        }

        if (creature.Activity is not (CreatureActivity.Fighting or CreatureActivity.PitFighting)
            || creature.SwingTargetKind == DK2.Simulation.Combat.FightTargetKind.None
            || creature.TimeLastUsedMelee - creature.MeleeStampDelay != creature.SwingStartTick
            || creature.AttackType is not (DK2.Simulation.Combat.CombatRules.AttackMode.MeleeAtCreature
                or DK2.Simulation.Combat.CombatRules.AttackMode.MeleeAtThing))
        {
            return false;
        }

        if (!_meleeHoldTicks.TryGetValue(creature.CreatureTypeId, out int hold))
        {
            _meleeHoldTicks[creature.CreatureTypeId] = hold = AnimationTimingRules.ActionHoldTicks(
                _database.CreatureById(creature.CreatureTypeId).ArtSlot(5));
        }

        long elapsed = tick.Value - creature.SwingStartTick;
        return elapsed >= 0 && elapsed < hold;
    }

    private static bool IsTravelAnimation(CreatureState creature)
    {
        return creature.Activity switch
        {
            CreatureActivity.Fighting => creature.HasRoute,
            CreatureActivity.AtWork or CreatureActivity.PitFighting or CreatureActivity.Idle or CreatureActivity.Following => creature.HasRoute
                && creature.Dk2StateId is 6 or 7,
            CreatureActivity.MovingToJob or CreatureActivity.DeliveringGold or CreatureActivity.GoingToSleep
                or CreatureActivity.Leaving or CreatureActivity.FetchingGold or CreatureActivity.SeekingLair
                or CreatureActivity.FetchingBody or CreatureActivity.CarryingBody or CreatureActivity.FetchingObject
                or CreatureActivity.CarryingObject or CreatureActivity.SeekingFood or CreatureActivity.FetchingChicken
                or CreatureActivity.SeekingWages or CreatureActivity.GoingToJob or CreatureActivity.Fleeing
                or CreatureActivity.Withdrawing or CreatureActivity.GoingToBody or CreatureActivity.Rescuing
                or CreatureActivity.HeedingCallToArms or CreatureActivity.Imprisoned
                or CreatureActivity.Reporting or CreatureActivity.RaisingAlarm => creature.HasRoute,
            // The finale Reaper's walk to the gem (state 234) walks like any route (campaign-win-sequence.md §3).
            CreatureActivity.ReaperArriving => creature.HasRoute && creature.Dk2StateId == FinaleRules.WalkState,
            _ => false,
        };
    }

    private static Fp32 MovementAnimationSpeed(CreatureState creature)
    {
        if (creature.Possessed)
        {
            long dx = (long)creature.PosX - creature.LastPosX;
            long dy = (long)creature.PosY - creature.LastPosY;
            return new Fp32(unchecked((int)(((dx * dx) >> 12) + ((dy * dy) >> 12))));
        }
        int x = Math.Abs(creature.Body.Vel.X >> 4);
        int y = Math.Abs(creature.Body.Vel.Y >> 4);
        return new Fp32(x + y - (Math.Min(x, y) >> 1));
    }

    /// <summary>
    /// <c>MovingToJob</c> → <c>moving_to_job</c>. A <c>switch</c> rather than
    /// reflection over the enum name, so adding an activity without deciding its
    /// animation does not compile.
    /// </summary>
    public static string ActivityKeySegment(CreatureActivity activity)
    {
        return activity switch
        {
            CreatureActivity.Idle => "idle",
            CreatureActivity.MovingToJob => "moving_to_job",
            CreatureActivity.Working => "working",
            CreatureActivity.DeliveringGold => "delivering_gold",
            CreatureActivity.GoingToSleep => "going_to_sleep",
            CreatureActivity.Sleeping => "sleeping",
            CreatureActivity.Dying => "dying",
            CreatureActivity.Leaving => "leaving",
            CreatureActivity.FetchingGold => "fetching_gold",
            CreatureActivity.SeekingLair => "seeking_lair",
            CreatureActivity.Dead => "dead",
            CreatureActivity.FetchingBody => "fetching_body",
            CreatureActivity.CarryingBody => "carrying_body",
            CreatureActivity.Imprisoned => "imprisoned",
            CreatureActivity.FetchingObject => "fetching_object",
            CreatureActivity.CarryingObject => "carrying_object",
            CreatureActivity.SeekingFood => "seeking_food",
            CreatureActivity.FetchingChicken => "fetching_chicken",
            CreatureActivity.SeekingWages => "seeking_wages",
            CreatureActivity.GoingToJob => "going_to_job",
            CreatureActivity.AtWork => "at_work",
            CreatureActivity.Fighting => "fighting",
            CreatureActivity.Fleeing => "fleeing",
            CreatureActivity.Withdrawing => "withdrawing",
            CreatureActivity.RaisingAlarm => "raising_alarm",
            CreatureActivity.Reporting => "reporting",
            CreatureActivity.Frozen => "frozen",
            CreatureActivity.Stunned => "stunned",
            CreatureActivity.Celebrating => "celebrating",
            CreatureActivity.CollectingWinnings => "collecting_winnings",
            CreatureActivity.GoingToBody => "going_to_body",
            CreatureActivity.BeingTortured => "being_tortured",
            CreatureActivity.Rescuing => "rescuing",
            CreatureActivity.PitFighting => "pit_fighting",
            CreatureActivity.HeedingCallToArms => "heeding_call_to_arms",
            CreatureActivity.BeingLifted => "being_lifted",
            CreatureActivity.HeldInHand => "held_in_hand",
            CreatureActivity.Chicken => "chicken",
            CreatureActivity.JackInTheBox => "jack_in_the_box",
            CreatureActivity.UnbuiltHandler => "unbuilt_handler",
            CreatureActivity.ReaperArriving => "reaper_arriving",
            CreatureActivity.Slapped => "slapped",
            CreatureActivity.Following => "following",
            CreatureActivity.Arriving => "arriving",
            CreatureActivity.PossessionCarried => "possession_carried",
            CreatureActivity.Thrown => "thrown",
            CreatureActivity.RunningFromThreat => "running_from_threat",
            _ => throw new ArgumentOutOfRangeException(
                nameof(activity), activity, "No animation key for this activity."),
        };
    }

    private static int HealthPermille(int health, int maxHealth)
    {
        if (maxHealth <= 0)
        {
            return 1000;
        }

        long permille = (long)health * 1000 / maxHealth;
        return permille < 0 ? 0 : permille > 1000 ? 1000 : (int)permille;
    }

    public bool CanShowTile(WorldState world, TilePos position)
    {
        if (world is null)
        {
            throw new ArgumentNullException(nameof(world));
        }

        if (!world.Contains(position))
        {
            return false;
        }

        if (!world.FogOfWarEnabled)
        {
            return true;
        }

        return world.Tile(position).IsExploredBy(_viewingPlayerId) || AdmitsUnexplored(world, position);
    }

    private bool IsVisible(WorldState world, TilePos position)
    {
        return CanShowTile(world, position);
    }
}
