namespace MmdAssetMethods.Pmm.IO;

/// <summary>
/// Reads and writes PMM data using an encoding supplied by the caller.
/// </summary>
public static class PmmEncoding
{
    /// <summary>Reads a PMM file using the specified encoding.</summary>
    public static void Read(string filePath, PolygonMovieMaker pmm, System.Text.Encoding encoding)
        => PmmFileReader.Read(filePath, pmm, encoding);

    /// <summary>Reads PMM data using the specified encoding.</summary>
    public static void Read(BinaryReader reader, PolygonMovieMaker pmm, System.Text.Encoding encoding)
        => PmmFileReader.Read(reader, pmm, encoding);

    /// <summary>Reads a PMM file using the specified code page.</summary>
    public static void Read(string filePath, PolygonMovieMaker pmm, int codePage)
        => Read(filePath, pmm, Encoding.Get(codePage));

    /// <summary>Reads PMM data using the specified code page.</summary>
    public static void Read(BinaryReader reader, PolygonMovieMaker pmm, int codePage)
        => Read(reader, pmm, Encoding.Get(codePage));

    /// <summary>Writes a PMM file using the specified encoding.</summary>
    public static void Write(string filePath, PolygonMovieMaker pmm, System.Text.Encoding encoding)
        => PmmFileWriter.Write(filePath, pmm, encoding);

    /// <summary>Writes a PMM file using the specified encoding and overlong-text handling.</summary>
    public static void Write(string filePath, PolygonMovieMaker pmm, System.Text.Encoding encoding, bool truncateOverlongText)
        => PmmFileWriter.Write(filePath, pmm, encoding, truncateOverlongText);

    /// <summary>Writes PMM data using the specified encoding.</summary>
    public static void Write(BinaryWriter writer, PolygonMovieMaker pmm, System.Text.Encoding encoding)
        => PmmFileWriter.Write(writer, pmm, encoding);

    /// <summary>Writes PMM data using the specified encoding and overlong-text handling.</summary>
    public static void Write(BinaryWriter writer, PolygonMovieMaker pmm, System.Text.Encoding encoding, bool truncateOverlongText)
        => PmmFileWriter.Write(writer, pmm, encoding, truncateOverlongText);

    /// <summary>Writes a PMM file using the specified code page.</summary>
    public static void Write(string filePath, PolygonMovieMaker pmm, int codePage)
        => Write(filePath, pmm, Encoding.Get(codePage));

    /// <summary>Writes a PMM file using the specified code page and overlong-text handling.</summary>
    public static void Write(string filePath, PolygonMovieMaker pmm, int codePage, bool truncateOverlongText)
        => Write(filePath, pmm, Encoding.Get(codePage), truncateOverlongText);

    /// <summary>Writes PMM data using the specified code page.</summary>
    public static void Write(BinaryWriter writer, PolygonMovieMaker pmm, int codePage)
        => Write(writer, pmm, Encoding.Get(codePage));

    /// <summary>Writes PMM data using the specified code page and overlong-text handling.</summary>
    public static void Write(BinaryWriter writer, PolygonMovieMaker pmm, int codePage, bool truncateOverlongText)
        => Write(writer, pmm, Encoding.Get(codePage), truncateOverlongText);
}
