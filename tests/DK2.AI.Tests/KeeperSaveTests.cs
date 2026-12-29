// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using DK2.Core;
using DK2.Data.Model;
using DK2.Pathfinding;

namespace DK2.AI.Tests;

public class KeeperSaveTests
{
    private static readonly JsonSerializerOptions Fields = new JsonSerializerOptions { IncludeFields = true };

    /// <summary>Every public field of the state gets a value of its own, so a field added later and not saved fails here.</summary>
    [Fact]
    public void EveryFieldOfTheStateComesBack()
    {
        KeeperAI saved = Keeper(1);
        int next = 1;
        foreach (FieldInfo field in typeof(KeeperAIState).GetFields(BindingFlags.Public | BindingFlags.Instance).Where(f => !f.IsInitOnly))
        {
            object value = Value(Nullable.GetUnderlyingType(field.FieldType) ?? field.FieldType, next++);
            field.SetValue(saved.State, value);
        }

        saved.State.GoldDeposits.Add(new GoldDeposit(new TilePos(5, 6), 700));
        for (int i = 0; i < saved.State.Breaches.Length; i++)
        {
            saved.State.Breaches[i].TunnelsLeft = (byte)(i + 1);
            saved.State.Breaches[i].Start[i % 8] = new TilePos(i + 1, 2);
            saved.State.Breaches[i].End[i % 8] = new TilePos(3, i + 1);
        }

        // Two received and one spent leaves the head off its first slot.
        Assert.True(saved.State.Responses.TryReceive(() => new KeeperThreatResponse(30, new TilePos(1, 2))));
        Assert.True(saved.State.Responses.TryReceive(() => new KeeperThreatResponse(-40, new TilePos(3, 4))));
        saved.State.Responses.Dispatch(1, _ => new KeeperResponseAttempt(false, null));

        KeeperAI back = Keeper(2);
        back.State.GoldDeposits.Add(new GoldDeposit(new TilePos(9, 9), 1));
        using var stream = new MemoryStream(Bytes(saved));
        back.Read(new BinaryReader(stream));

        Assert.Equal(stream.Length, stream.Position);
        Assert.Equal(JsonSerializer.Serialize(saved.State, Fields), JsonSerializer.Serialize(back.State, Fields));
        Assert.Equal(saved.State.Responses.Current, back.State.Responses.Current);
        Assert.Equal(new KeeperThreatResponse(-40, new TilePos(3, 4)), back.State.Responses.Current);
        Assert.Equal(Bytes(saved), Bytes(back));
    }

    /// <summary>One at a time, so that no two can be swapped.</summary>
    [Fact]
    public void EachFlagComesBackAlone()
    {
        foreach (FieldInfo flag in typeof(KeeperAIState).GetFields().Where(f => f.FieldType == typeof(bool)))
        {
            KeeperAI saved = Keeper(1), back = Keeper(2);
            flag.SetValue(saved.State, true);
            back.Read(new BinaryReader(new MemoryStream(Bytes(saved))));
            Assert.Equal(JsonSerializer.Serialize(saved.State, Fields), JsonSerializer.Serialize(back.State, Fields));
        }
    }

    /// <summary>The fields that change between turns, by name: a new one belongs in KeeperAI.Save.cs, then here.</summary>
    [Fact]
    public void NothingElseOfAKeeperChangesBetweenTurns()
    {
        Assert.Equal(["State", "_directionsFixed", "_rng", "_routes"], Names(typeof(KeeperAI),
            "_area", "_isRoomAvailable", "_p", "_playerActivationOrder", "PlayerId"));
        Assert.Equal(["Count", "_head", "_slots"], Names(typeof(KeeperResponseQueue)));
        // The router is made from the mesh, and Builds only counts.
        Assert.Equal(["_bytes", "_mesh", "_restored", "_width"], Names(typeof(KeeperRouteCache), "_router", "Builds"));
        // What the field test above cannot reach: a state property with storage of its own.
        Assert.Equal(["Responses"], typeof(KeeperAIState).GetProperties().Where(p => p.CanWrite || Backed(p)).Select(p => p.Name));
    }

    [Fact]
    public void TheDirectionsStayFixed()
    {
        FieldInfo directions = typeof(KeeperAI).GetField("_directionsFixed", BindingFlags.NonPublic | BindingFlags.Instance)!;
        KeeperAI saved = Keeper(1), back = Keeper(2);
        directions.SetValue(saved, true);
        back.Read(new BinaryReader(new MemoryStream(Bytes(saved))));
        Assert.True((bool)directions.GetValue(back)!);
    }

    /// <summary>The locate cache comes back moved as the keeper's questions left it, also when saved again before a question.</summary>
    [Fact]
    public void TheRouteMeshComesBackWithItsLocateCache()
    {
        FieldInfo routes = typeof(KeeperAI).GetField("_routes", BindingFlags.NonPublic | BindingFlags.Instance)!;
        KeeperAI saved = Keeper(1), back = Keeper(2), again = Keeper(3);
        var grid = new Ground();
        var points = new List<NavPoint>();
        MeshRouter router = ((KeeperRouteCache)routes.GetValue(saved)!).RouterFor(grid);
        byte[] unasked = Bytes(saved);
        Assert.True(router.TryRoute(new NavPoint(1664, 1152), new NavPoint(384, 384), KeeperView.StagingWalker(1), points));
        byte[] asked = Bytes(saved);
        Assert.NotEqual(unasked, asked);

        back.Read(new BinaryReader(new MemoryStream(asked)));
        again.Read(new BinaryReader(new MemoryStream(Bytes(back))));
        ((KeeperRouteCache)routes.GetValue(again)!).RouterFor(grid);

        Assert.Equal(asked, Bytes(again));
    }

    private sealed class Ground : INavByteGrid
    {
        public int Width { get; } = 8;
        public int Height { get; } = 6;

        public byte NavByte(int x, int y)
        {
            return x == 4 && y is > 0 and < 5 ? NavBytes.Solid : NavBytes.Floor;
        }
    }

    private static IEnumerable<string> Names(Type type, params string[] fixedOnes)
    {
        return type.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
            .Select(f => f.Name.StartsWith('<') ? f.Name[1..f.Name.IndexOf('>')] : f.Name)
            .Except(fixedOnes).Order(StringComparer.Ordinal);
    }

    private static bool Backed(PropertyInfo property)
    {
        return property.DeclaringType!.GetField($"<{property.Name}>k__BackingField", BindingFlags.NonPublic | BindingFlags.Instance) is not null;
    }

    private static byte[] Bytes(KeeperAI keeper)
    {
        using var stream = new MemoryStream();
        keeper.Write(new BinaryWriter(stream));
        return stream.ToArray();
    }

    private static KeeperAI Keeper(ulong seed)
    {
        return new KeeperAI(new PlayerId(4), (KeeperAIParameters)RuntimeHelpers.GetUninitializedObject(typeof(KeeperAIParameters)), new SimRandom(seed));
    }

    private static object Value(Type type, int n)
    {
        return type == typeof(bool) ? true
            : type == typeof(TilePos) ? new TilePos(n, n + 1)
            : type.IsEnum ? Enum.ToObject(type, n)
            : Convert.ChangeType(n, type, System.Globalization.CultureInfo.InvariantCulture);
    }
}
