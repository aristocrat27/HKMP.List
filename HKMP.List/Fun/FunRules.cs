using System;
using System.IO;
using Newtonsoft.Json;

namespace HKMP.List.Shared;

internal sealed class FunRules
{
    public bool Slash45, Name45, Scream45, Dive45, Parry, Swap, Split;
    public bool Pogo, PogoFlies, PullTerrain, PullSummons, Trails;
    internal const int MinPogoUnits = 3, MaxPogoUnits = 300;
    private const int DefaultPogoUnits = 12;
    public int PogoHeight = 100;
    // Keep the percentage in existing host files and packets. The original pogo uses world units.
    internal int PogoUnits
    {
        get => (int)Math.Round(PogoHeight * (double)DefaultPogoUnits / 100);
        set => PogoHeight = (int)Math.Round(value * 100d / DefaultPogoUnits);
    }

    internal bool AnyPogo => Pogo || PogoFlies;
    internal bool CanPogo(bool fly) => fly ? PogoFlies : Pogo;
    internal FunRules Copy() => (FunRules)MemberwiseClone();
    internal void Validate()
    {
        if (PogoHeight < MinPogoUnits*100/DefaultPogoUnits || PogoHeight > MaxPogoUnits*100/DefaultPogoUnits)
            throw new InvalidDataException("Invalid pogo height");
    }
}

[Serializable]
public sealed class TrailStyle
{
    public bool Enabled = true;
    public int Rgb = 0x83DEFF;
    public int Length = 40;
    public int Width = 26;
    internal bool Valid => Rgb >= 0 && Rgb <= 0xffffff && Length >= 5 && Length <= 200 &&
        Width >= 2 && Width <= 120;
}

internal sealed class SpellChange
{
    public float X, Y;
    public bool Flukes, Impact, Right, Upgraded;
    internal bool Valid => Math.Abs(X) < 10000 && Math.Abs(Y) < 10000 && (!Impact || Flukes);
}
