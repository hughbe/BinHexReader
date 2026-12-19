using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using MacOSRoman;

namespace BinHexReader.Utilities;

/// <summary>
/// A Mac OS Roman string of up to 63 bytes, such as a file name, stored without allocating.
/// </summary>
[InlineArray(Size)]
public struct String63 : ISpanFormattable, IEquatable<String63>
{
    /// <summary>
    /// The most bytes the string holds.
    /// </summary>
    public const int Size = 63;

    private byte _element0;

    /// <summary>
    /// Initializes a new instance of the <see cref="String63"/> struct from its bytes.
    /// </summary>
    /// <param name="data">The bytes, at most <see cref="Size"/>.</param>
    /// <exception cref="ArgumentException">Thrown when <paramref name="data"/> is longer than <see cref="Size"/> bytes.</exception>
    public String63(ReadOnlySpan<byte> data)
    {
        if (data.Length > Size)
        {
            throw new ArgumentException($"Data span must be at most {Size} bytes long.", nameof(data));
        }

        data.CopyTo(AsSpan());
    }

    /// <summary>
    /// Gets the length of the string in bytes: up to the first NUL, or <see cref="Size"/>.
    /// </summary>
    public readonly int Length
    {
        get
        {
            int length = AsReadOnlySpan().IndexOf((byte)0);
            return length < 0 ? Size : length;
        }
    }

    /// <summary>
    /// Gets a span over all <see cref="Size"/> bytes.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Span<byte> AsSpan() => MemoryMarshal.CreateSpan(ref _element0, Size);

    /// <summary>
    /// Gets a read-only span over all <see cref="Size"/> bytes.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly ReadOnlySpan<byte> AsReadOnlySpan() => MemoryMarshal.CreateReadOnlySpan(ref Unsafe.AsRef(in _element0), Size);

    /// <summary>
    /// Gets the string's bytes, without the NUL padding.
    /// </summary>
    public readonly ReadOnlySpan<byte> Bytes => AsReadOnlySpan()[..Length];

    /// <summary>
    /// Writes the string's characters without allocating.
    /// </summary>
    /// <param name="destination">The destination.</param>
    /// <param name="charsWritten">The number of characters written.</param>
    /// <returns><see langword="true"/> if the destination had room.</returns>
    public readonly bool TryFormat(Span<char> destination, out int charsWritten)
    {
        var bytes = Bytes;
        if (destination.Length < bytes.Length)
        {
            charsWritten = 0;
            return false;
        }

        charsWritten = MacRoman.GetChars(bytes, destination);
        return true;
    }

    /// <inheritdoc/>
    readonly bool ISpanFormattable.TryFormat(Span<char> destination, out int charsWritten, ReadOnlySpan<char> format, IFormatProvider? provider)
        => TryFormat(destination, out charsWritten);

    /// <inheritdoc/>
    readonly string IFormattable.ToString(string? format, IFormatProvider? formatProvider) => ToString();

    /// <inheritdoc/>
    public override readonly string ToString() => MacRoman.GetString(Bytes);

    /// <summary>
    /// Determines whether the string is the given characters, without allocating.
    /// </summary>
    /// <param name="other">The characters.</param>
    /// <returns><see langword="true"/> if they are the same.</returns>
    public readonly bool Equals(ReadOnlySpan<char> other)
    {
        var bytes = Bytes;
        if (other.Length != bytes.Length)
        {
            return false;
        }

        for (int i = 0; i < bytes.Length; i++)
        {
            if (MacRoman.GetChar(bytes[i]) != other[i])
            {
                return false;
            }
        }

        return true;
    }

    /// <inheritdoc/>
    public readonly bool Equals(String63 other) => AsReadOnlySpan().SequenceEqual(other.AsReadOnlySpan());

    /// <inheritdoc/>
    public override readonly bool Equals(object? obj) => obj is String63 other && Equals(other);

    /// <inheritdoc/>
    public override readonly int GetHashCode()
    {
        var hash = new HashCode();
        hash.AddBytes(Bytes);
        return hash.ToHashCode();
    }

    /// <summary>
    /// Determines whether two strings are equal.
    /// </summary>
    public static bool operator ==(String63 left, String63 right) => left.Equals(right);

    /// <summary>
    /// Determines whether two strings are not equal.
    /// </summary>
    public static bool operator !=(String63 left, String63 right) => !left.Equals(right);

    /// <summary>
    /// Converts the string to a <see cref="string"/>.
    /// </summary>
    /// <param name="value">The string.</param>
    public static implicit operator string(String63 value) => value.ToString();
}
