using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using MacOSRoman;

namespace BinHexReader.Utilities;

/// <summary>
/// A four-character code, such as a file type or creator (<c>TEXT</c>, <c>XCEL</c>), stored without allocating.
/// </summary>
[InlineArray(Size)]
public struct String4 : ISpanFormattable, IEquatable<String4>
{
    /// <summary>
    /// The size of a four-character code in bytes.
    /// </summary>
    public const int Size = 4;

    private byte _element0;

    /// <summary>
    /// Initializes a new instance of the <see cref="String4"/> struct from its four bytes.
    /// </summary>
    /// <param name="data">The four bytes.</param>
    /// <exception cref="ArgumentException">Thrown when <paramref name="data"/> is not four bytes long.</exception>
    public String4(ReadOnlySpan<byte> data)
    {
        if (data.Length != Size)
        {
            throw new ArgumentException($"Data span must be exactly {Size} bytes long.", nameof(data));
        }

        data.CopyTo(AsSpan());
    }

    /// <summary>
    /// Gets the code as a big-endian 32-bit number, as the Mac OS stores an <c>OSType</c>.
    /// </summary>
    public readonly uint Value => BinaryPrimitives.ReadUInt32BigEndian(AsReadOnlySpan());

    /// <summary>
    /// Gets a span over the four bytes.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Span<byte> AsSpan() => MemoryMarshal.CreateSpan(ref _element0, Size);

    /// <summary>
    /// Gets a read-only span over the four bytes.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly ReadOnlySpan<byte> AsReadOnlySpan() => MemoryMarshal.CreateReadOnlySpan(ref Unsafe.AsRef(in _element0), Size);

    /// <summary>
    /// Writes the code's four Mac OS Roman characters without allocating.
    /// </summary>
    /// <param name="destination">The destination.</param>
    /// <param name="charsWritten">The number of characters written.</param>
    /// <returns><see langword="true"/> if the destination had room for four characters.</returns>
    public readonly bool TryFormat(Span<char> destination, out int charsWritten)
    {
        if (destination.Length < Size)
        {
            charsWritten = 0;
            return false;
        }

        charsWritten = MacRoman.GetChars(AsReadOnlySpan(), destination);
        return true;
    }

    /// <inheritdoc/>
    readonly bool ISpanFormattable.TryFormat(Span<char> destination, out int charsWritten, ReadOnlySpan<char> format, IFormatProvider? provider)
        => TryFormat(destination, out charsWritten);

    /// <inheritdoc/>
    readonly string IFormattable.ToString(string? format, IFormatProvider? formatProvider) => ToString();

    /// <inheritdoc/>
    public override readonly string ToString() => MacRoman.GetString(AsReadOnlySpan());

    /// <summary>
    /// Determines whether the code is the given four characters, without allocating.
    /// </summary>
    /// <param name="other">The characters.</param>
    /// <returns><see langword="true"/> if they are the same.</returns>
    public readonly bool Equals(ReadOnlySpan<char> other)
    {
        if (other.Length != Size)
        {
            return false;
        }

        var bytes = AsReadOnlySpan();
        for (int i = 0; i < Size; i++)
        {
            if (MacRoman.GetChar(bytes[i]) != other[i])
            {
                return false;
            }
        }

        return true;
    }

    /// <inheritdoc/>
    public readonly bool Equals(String4 other) => Value == other.Value;

    /// <inheritdoc/>
    public override readonly bool Equals(object? obj) => obj is String4 other && Equals(other);

    /// <inheritdoc/>
    public override readonly int GetHashCode() => (int)Value;

    /// <summary>
    /// Determines whether two codes are equal.
    /// </summary>
    public static bool operator ==(String4 left, String4 right) => left.Equals(right);

    /// <summary>
    /// Determines whether two codes are not equal.
    /// </summary>
    public static bool operator !=(String4 left, String4 right) => !left.Equals(right);

    /// <summary>
    /// Creates a code from four ASCII characters.
    /// </summary>
    /// <param name="value">The characters.</param>
    /// <returns>The code.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="value"/> is not four ASCII characters.</exception>
    public static String4 FromString(ReadOnlySpan<char> value)
    {
        if (value.Length != Size || !System.Text.Ascii.IsValid(value))
        {
            throw new ArgumentException($"Value must be {Size} ASCII characters.", nameof(value));
        }

        var result = new String4();
        for (int i = 0; i < Size; i++)
        {
            result[i] = (byte)value[i];
        }

        return result;
    }

    /// <summary>
    /// Converts the code to a string.
    /// </summary>
    /// <param name="value">The code.</param>
    public static implicit operator string(String4 value) => value.ToString();
}
