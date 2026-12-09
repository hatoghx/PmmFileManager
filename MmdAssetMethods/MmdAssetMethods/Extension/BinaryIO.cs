using System.Drawing;
using System.Numerics;

namespace MmdAssetMethods.Extension;

/// <summary>
/// BinaryReader向け拡張メソッド
/// </summary>
internal static class BinaryRead
{
    public static byte[] ReadVariableBytes(this BinaryReader reader)
    {
        var byteCount = 0;
        var shift = 0;
        byte current;

        do
        {
            current = reader.ReadByte();
            byteCount |= (current & 0x7f) << shift;
            shift += 7;

            if (shift > 35)
                throw new FormatException("Invalid 7-bit encoded string length.");
        }
        while ((current & 0x80) != 0);

        var bytes = reader.ReadBytes(byteCount);
        if (bytes.Length != byteCount)
            throw new EndOfStreamException();

        return bytes;
    }

    public static (string Value, byte[] Bytes) ReadVariableString(this BinaryReader reader, System.Text.Encoding encoding)
    {
        var bytes = reader.ReadVariableBytes();
        return (encoding.GetString(bytes), bytes);
    }

    public static byte[] ReadFixedBytes(this BinaryReader reader, int length)
    {
        var field = reader.ReadBytes(length);
        if (field.Length != length)
            throw new EndOfStreamException();

        var terminatorIndex = Array.IndexOf(field, (byte)0);
        return terminatorIndex < 0 ? field : field[..terminatorIndex];
    }

    /// <summary>
    /// Reads a 2 dimension vector including two 4-byte floating point values from the current stream and advances the current position of the stream by 8 bytes.
    /// </summary>
    /// <returns>A 2 dimension vector including two 4-byte floating point values read from the current stream.</returns>
    public static Vector2 ReadVector2(this BinaryReader reader) =>
        new(reader.ReadSingle(), reader.ReadSingle());

    /// <summary>
    /// Reads a 3 dimension vector including three 4-byte floating point values from the current stream and advances the current position of the stream by 12 bytes.
    /// </summary>
    /// <returns>A 3 dimension vector including three 4-byte floating point values read from the current stream.</returns>
    public static Vector3 ReadVector3(this BinaryReader reader) =>
        new(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());

    /// <summary>
    /// Reads a 4 dimension vector including four 4-byte floating point values from the current stream and advances the current position of the stream by 16 bytes.
    /// </summary>
    /// <returns>A 4 dimension vector including four 4-byte floating point values read from the current stream.</returns>
    public static Vector4 ReadVector4(this BinaryReader reader) =>
        new(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());

    /// <summary>
    /// Reads a quaternion including four 4-byte floating point values from the current stream and advances the current position of the stream by 16 bytes.
    /// </summary>
    /// <returns>A quaternion including four 4-byte floating point values read from the current stream.</returns>
    public static Quaternion ReadQuaternion(this BinaryReader reader) =>
        new(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());

    /// <summary>
    /// 指定文字数の文字列をバイナリから読み込む
    /// </summary>
    /// <param name="reader">リーダー</param>
    /// <param name="length">文字数</param>
    /// <param name="encoding">エンコード形式</param>
    /// <param name="endChar">終端文字 この文字以降を読み飛ばす</param>
    /// <returns>読み込んだ文字列</returns>
    public static string ReadString(this BinaryReader reader, int length, System.Text.Encoding encoding, char? endChar)
    {
        var readBytes = reader.ReadBytes(length);
        string str = encoding.GetString(readBytes);
        if (endChar is null)
            return str;

        return str.IndexOf(endChar.Value) switch
        {
            < 0 => str,
            int i => str.Remove(i)
        };
    }

    /// <summary>
    /// <para>[0, 1]の浮動小数点数で表された色情報をバイナリから読み込む</para>
    /// <para>{R, G, B, A}の順で読み込む</para>
    /// </summary>
    /// <returns>読み込んだ浮動小数点数表現色</returns>
    public static ColorF ReadSingleRGBA(this BinaryReader reader)
    {
        float red = reader.ReadSingle();
        float green = reader.ReadSingle();
        float blue = reader.ReadSingle();
        float alpha = reader.ReadSingle();

        return ColorF.FromARGB(alpha, red, green, blue);
    }

    /// <summary>
    /// <para>[0, 1]の浮動小数点数で表された色情報をバイナリから読み込む</para>
    /// <para>{R, G, B}の順で読み込む</para>
    /// </summary>
    /// <returns>読み込んだ浮動小数点数表現色</returns>
    public static ColorF ReadSingleRGB(this BinaryReader reader) =>
        ColorF.FromARGB(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
}

/// <summary>
/// BinaryWriter向け拡張メソッド
/// </summary>
internal static class BinaryWrite
{
    public static void WriteVariableBytes(this BinaryWriter writer, byte[] value, int maxByteCount, bool truncateOverlongText)
    {
        if (maxByteCount < 0)
            throw new ArgumentOutOfRangeException(nameof(maxByteCount));

        var byteCount = truncateOverlongText ? Math.Min(value.Length, maxByteCount) : value.Length;
        Write7BitEncodedInt(writer, byteCount);
        writer.Write(value, 0, byteCount);
    }

    public static void WriteFixedBytes(this BinaryWriter writer, byte[] value, int length)
    {
        if (length <= 0)
            throw new ArgumentOutOfRangeException(nameof(length));

        var field = new byte[length];
        Array.Copy(value, field, Math.Min(value.Length, length - 1));
        writer.Write(field);
    }

    private static void Write7BitEncodedInt(BinaryWriter writer, int value)
    {
        var remaining = (uint)value;
        while (remaining >= 0x80)
        {
            writer.Write((byte)(remaining | 0x80));
            remaining >>= 7;
        }
        writer.Write((byte)remaining);
    }

    public static void WriteVariableString(this BinaryWriter writer, string value, System.Text.Encoding encoding)
    {
        var bytes = encoding.GetBytes(value);
        Write7BitEncodedInt(writer, bytes.Length);
        writer.Write(bytes);
    }

    public static void WriteVariableString(this BinaryWriter writer, string value, System.Text.Encoding encoding, int maxByteCount, bool truncateOverlongText)
    {
        if (maxByteCount < 0)
            throw new ArgumentOutOfRangeException(nameof(maxByteCount));

        if (truncateOverlongText)
        {
            var bytes = EncodeAndTruncate(value, encoding, maxByteCount);
            Write7BitEncodedInt(writer, bytes.Length);
            writer.Write(bytes);
            return;
        }

        writer.WriteVariableString(value, encoding);

    }

    /// <summary>
    /// Writes a 2 dimension vector including two four-byte floating-point value to the current stream and advances the stream position by 8 bytes.
    /// </summary>
    /// <param name="writer">The binary writer to which the value will be written.</param>
    /// <param name="value">The 2 dimension vector including two four-byte floating-point value to write.</param>
    public static void Write(this BinaryWriter writer, Vector2 value)
    {
        writer.Write(value.X);
        writer.Write(value.Y);
    }

    /// <summary>
    /// Writes a 3 dimension vector including three four-byte floating-point value to the current stream and advances the stream position by 12 bytes.
    /// </summary>
    /// <param name="writer">The binary writer to which the value will be written.</param>
    /// <param name="value">The 3 dimension vector including three four-byte floating-point value to write.</param>
    public static void Write(this BinaryWriter writer, Vector3 value)
    {
        writer.Write(value.X);
        writer.Write(value.Y);
        writer.Write(value.Z);
    }

    /// <summary>
    /// Writes a 4 dimension vector including four four-byte floating-point value to the current stream and advances the stream position by 16 bytes.
    /// </summary>
    /// <param name="writer">The binary writer to which the value will be written.</param>
    /// <param name="value">The 4 dimension vector including four four-byte floating-point value to write.</param>
    public static void Write(this BinaryWriter writer, Vector4 value)
    {
        writer.Write(value.X);
        writer.Write(value.Y);
        writer.Write(value.Z);
        writer.Write(value.W);
    }

    /// <summary>
    /// Writes a quaternion including four four-byte floating-point value to the current stream and advances the stream position by 16 bytes.
    /// </summary>
    /// <param name="writer">The binary writer to which the value will be written.</param>
    /// <param name="value">The quaternion including four four-byte floating-point value to write.</param>
    public static void Write(this BinaryWriter writer, Quaternion value)
    {
        writer.Write(value.X);
        writer.Write(value.Y);
        writer.Write(value.Z);
        writer.Write(value.W);
    }

    /// <summary>
    /// 指定長で文字列をバイナリに書き込み
    /// <para>文字列の最後には<c>'\0'</c>が付加される</para>
    /// </summary>
    /// <param name="writer">値を書き込むためのバイナリライター</param>
    /// <param name="value">書き込む文字列</param>
    /// <param name="length">書き込む長さ</param>
    /// <param name="encoding">エンコード形式</param>
    /// <param name="filler">余った領域に充填する文字</param>
    public static void Write(this BinaryWriter writer, string value, int length, System.Text.Encoding encoding, char filler = '\0')
    {
        if (length <= 0)
            throw new ArgumentOutOfRangeException(nameof(length));

        // 指定されたバイト長を維持した書き込み用配列を生成
        var bytesToWrite = new byte[length];
        var fillerBytes = encoding.GetBytes(new[] { filler });
        if (fillerBytes.Any(b => b != 0))
        {
            for (var i = 0; i < bytesToWrite.Length; i++)
                bytesToWrite[i] = fillerBytes[i % fillerBytes.Length];
        }

        //書き込み用配列に文字列を転写
        var encoded = EncodeAndTruncate(value, encoding, length);
        encoded.CopyTo(bytesToWrite, 0);
        if (encoded.Length < length) bytesToWrite[encoded.Length] = 0;

        writer.Write(bytesToWrite);
    }

    private static byte[] EncodeAndTruncate(string value, System.Text.Encoding encoding, int maxByteCount)
    {
        if (maxByteCount < 0)
            throw new ArgumentOutOfRangeException(nameof(maxByteCount));

        var encodedBytes = encoding.GetBytes(value);
        if (encodedBytes.Length <= maxByteCount) return encodedBytes;
        var charCount = value.Length;
        while (charCount > 0 && encoding.GetByteCount(value[..charCount]) > maxByteCount) charCount--;
        return encoding.GetBytes(value[..charCount]);
    }

    /// <summary>
    /// 浮動小数点色をバイナリに書き込み
    /// </summary>
    /// <param name="writer">値を書き込むためのバイナリライター</param>
    /// <param name="value">書き込む色</param>
    /// <param name="isWriteAlpha">アルファ値の情報を書き込むか</param>
    public static void Write(this BinaryWriter writer, ColorF value, bool isWriteAlpha)
    {
        writer.Write(value.R);
        writer.Write(value.G);
        writer.Write(value.B);
        if (isWriteAlpha)
            writer.Write(value.A);
    }

    /// <summary>
    /// 4バイト整数色をバイナリに書き込み
    /// </summary>
    /// <param name="writer">値を書き込むためのバイナリライター</param>
    /// <param name="value">書き込む色</param>
    /// <param name="isWriteAlpha">アルファ値の情報を書き込むか</param>
    public static void Write(this BinaryWriter writer, Color value, bool isWriteAlpha)
    {
        writer.Write((int)value.R);
        writer.Write((int)value.G);
        writer.Write((int)value.B);
        if (isWriteAlpha)
            writer.Write((int)value.A);
    }
}
