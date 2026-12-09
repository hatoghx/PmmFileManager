namespace MmdAssetMethods.Pmm;

internal sealed class PmmText
{
    private byte[] _bytes;
    private System.Text.Encoding _encoding;

    internal string Value
    {
        get => _encoding.GetString(_bytes);
        set => _bytes = _encoding.GetBytes(value ?? "");
    }

    internal byte[] Bytes => _bytes;

    internal PmmText(string value, System.Text.Encoding encoding)
    {
        _encoding = encoding;
        _bytes = encoding.GetBytes(value ?? "");
    }

    internal PmmText(byte[] bytes, System.Text.Encoding encoding)
    {
        _encoding = encoding;
        _bytes = bytes.ToArray();
    }

    internal void SetEncoding(System.Text.Encoding encoding)
    {
        _encoding = encoding;
    }

    internal PmmText DeepCopy() => new(_bytes, _encoding);
}
