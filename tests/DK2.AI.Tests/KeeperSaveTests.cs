// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using DK2.Core;
using DK2.Data.Model;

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
