namespace BinHexReader;

/// <summary>
/// The Finder flags of a file (<c>fdFlags</c> in its Finder information).
/// </summary>
[Flags]
public enum FinderFlags : ushort
{
    /// <summary>No flags.</summary>
    None = 0,

    /// <summary>The file is on the desktop (<c>kIsOnDesk</c>).</summary>
    IsOnDesk = 0x0001,

    /// <summary>The three bits of the file's label colour (<c>kColor</c>); see <see cref="FinderFlagsExtensions.GetColor"/>.</summary>
    ColorMask = 0x000E,

    /// <summary>Not used (<c>kIsShared</c> on volumes).</summary>
    IsShared = 0x0040,

    /// <summary>The file has no INIT resources (<c>kHasNoINITs</c>).</summary>
    HasNoInits = 0x0080,

    /// <summary>The Finder has recorded the file's bundle information (<c>kHasBeenInited</c>).</summary>
    HasBeenInited = 0x0100,

    /// <summary>The file has a custom icon (<c>kHasCustomIcon</c>).</summary>
    HasCustomIcon = 0x0400,

    /// <summary>The file is stationery (<c>kIsStationery</c>).</summary>
    IsStationery = 0x0800,

    /// <summary>The file's name cannot be changed (<c>kNameLocked</c>).</summary>
    NameLocked = 0x1000,

    /// <summary>The file has a bundle resource (<c>kHasBundle</c>).</summary>
    HasBundle = 0x2000,

    /// <summary>The file is invisible (<c>kIsInvisible</c>).</summary>
    IsInvisible = 0x4000,

    /// <summary>The file is an alias (<c>kIsAlias</c>).</summary>
    IsAlias = 0x8000,
}

/// <summary>
/// Helpers for <see cref="FinderFlags"/>.
/// </summary>
public static class FinderFlagsExtensions
{
    /// <summary>
    /// Gets the file's label colour, 0 (none) to 7.
    /// </summary>
    /// <param name="flags">The flags.</param>
    /// <returns>The colour index.</returns>
    public static int GetColor(this FinderFlags flags) => ((int)(flags & FinderFlags.ColorMask)) >> 1;
}
