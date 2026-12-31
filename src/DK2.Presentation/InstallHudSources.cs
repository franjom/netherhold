// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Threading.Tasks;
using DK2.Art;
using DK2.Art.Textures;
using DK2.Data.Model;
using DK2.Data.Text;

namespace DK2.Presentation;

/// <summary>The install files the HUD reads, opened once and shared by its panels and by every engine adapter: engine
/// textures (through the art provider's cache when there is one), the default <c>Text.str</c>, the interface fonts and
/// the KWD art records. Each used to open its own copies, about 30 ms apiece.</summary>
public sealed class InstallHudSources : IDisposable
{
    private readonly InstallArtProvider? _art;
    private readonly Dictionary<string, BitmapFont> _fonts = new Dictionary<string, BitmapFont>();
    private readonly Dictionary<string, Task<BitmapFont>> _pendingFonts = new Dictionary<string, Task<BitmapFont>>();
    private EngineTextureArchive? _opened;
    private Dk2ArtCatalogue? _catalogue;
    private Dk2StringTable? _strings;

    /// <summary>Over the install; with <paramref name="art"/>, its textures and art records are the provider's.
    /// Without it the engine-texture archive is opened on the first texture.</summary>
    public InstallHudSources(string install, InstallArtProvider? art = null)
    {
        Install = install ?? throw new ArgumentNullException(nameof(install));
        TextDirectory = Path.Combine(install, "Data", "Text", "Default");
        _art = art;
        _catalogue = art?.Catalogue;
    }

    public string Install { get; }
    public string TextDirectory { get; }

    /// <summary>The default <c>Text.str</c>, read on first use.</summary>
    public Dk2StringTable Strings
    {
        get
        {
            return _strings ??= Dk2StringTable.Open(Path.Combine(TextDirectory, "Text.str"));
        }
    }

    /// <summary>A <c>Text.str</c> string by id; empty when the table has none.</summary>
    public string Text(uint id)
    {
        return Strings.TryResolve(id, out string text) ? text : string.Empty;
    }

    /// <summary>The install's KWD art records, the art provider's when it read them.</summary>
    public Dk2ArtCatalogue Catalogue
    {
        get
        {
            return _catalogue ??= Dk2ArtCatalogue.Load(Install);
        }
    }

    public RgbaImage Texture(string name)
    {
        return _art != null ? _art.LoadTexture(name) : (_opened ??= EngineTextureArchive.OpenInstall(Install)).Decode(name);
    }

    /// <summary>A model's texture: one the install lacks is white, as DK2's EngineTextureWhite row draws it (<c>0x0057C608</c>).</summary>
    public RgbaImage ModelTexture(string name)
    {
        try
        {
            return Texture(name);
        }
        catch (FileNotFoundException)
        {
            return Texture("White");
        }
    }

    /// <summary>A BF4 font of the default text directory, read once; a font being read by
    /// <see cref="PrefetchFonts"/> is waited for.</summary>
    public BitmapFont Font(string file)
    {
        if (_fonts.TryGetValue(file, out BitmapFont? font))
        {
            return font;
        }

        if (_pendingFonts.TryGetValue(file, out Task<BitmapFont>? pending))
        {
            _pendingFonts.Remove(file);
            font = pending.GetAwaiter().GetResult();
        }
        else
        {
            font = Bf4FontReader.Open(Path.Combine(TextDirectory, file));
        }

        _fonts.Add(file, font);
        return font;
    }

    /// <summary>Reads fonts on worker threads, so a panel's first draw does not pay the ~30 ms a BF4 parse costs
    /// (ADR-0688). Main thread only; the workers only parse.</summary>
    public void PrefetchFonts(IEnumerable<string> files)
    {
        foreach (string file in files)
        {
            if (_fonts.ContainsKey(file) || _pendingFonts.ContainsKey(file))
            {
                continue;
            }

            string path = Path.Combine(TextDirectory, file);
            _pendingFonts.Add(file, Task.Run(() => Bf4FontReader.Open(path)));
        }
    }

    public void Dispose()
    {
        _opened?.Dispose();
        _opened = null;
    }
}
