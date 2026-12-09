using MmdAssetMethods.Common;

namespace MmdAssetMethods.Pmm;

/// <summary>
/// 背景メディア情報
/// </summary>
public class PmmBackGroundMedia : ICloneable
{
    private PmmText _audio = new("", MmdAssetMethods.Encoding.Get(932));
    private PmmText _video = new("", MmdAssetMethods.Encoding.Get(932));
    private PmmText _image = new("", MmdAssetMethods.Encoding.Get(932));
    private bool _hasAudio;
    private bool _hasVideo;
    private bool _hasImage;

    /// <summary>
    /// 音声ファイルへのパス
    /// null ならなし
    /// </summary>
    public string? Audio
    {
        get => _hasAudio ? _audio.Value : null;
        set
        {
            _hasAudio = value is not null;
            if (value is not null)
                _audio.Value = value;
        }
    }

    /// <summary>
    /// 背景色は黒か
    /// </summary>
    public bool IsBlack { get; set; } = false;

    /// <summary>
    /// 背景AVIへのパス
    /// null ならなし
    /// </summary>
    public string? Video
    {
        get => _hasVideo ? _video.Value : null;
        set
        {
            _hasVideo = value is not null;
            if (value is not null)
                _video.Value = value;
        }
    }
    /// <summary>
    /// 背景AVIの表示スケール
    /// </summary>
    public float VideoScale { get; set; } = 1;
    /// <summary>
    /// 背景AVIの表示位置
    /// </summary>
    public Point2<int> VideoOffset { get; set; } = new(0, 0);

    /// <summary>
    /// 背景画像へのパス
    /// null ならなし
    /// </summary>
    public string? Image
    {
        get => _hasImage ? _image.Value : null;
        set
        {
            _hasImage = value is not null;
            if (value is not null)
                _image.Value = value;
        }
    }

    internal byte[] AudioBytes => _audio.Bytes;
    internal byte[] VideoBytes => _video.Bytes;
    internal byte[] ImageBytes => _image.Bytes;

    internal void SetAudioBytes(byte[] bytes, bool exists, System.Text.Encoding encoding)
    {
        _audio = new(bytes, encoding);
        _hasAudio = exists;
    }

    internal void SetVideoBytes(byte[] bytes, bool exists, System.Text.Encoding encoding)
    {
        _video = new(bytes, encoding);
        _hasVideo = exists;
    }

    internal void SetImageBytes(byte[] bytes, bool exists, System.Text.Encoding encoding)
    {
        _image = new(bytes, encoding);
        _hasImage = exists;
    }

    internal void SetTextEncoding(System.Text.Encoding encoding)
    {
        _audio.SetEncoding(encoding);
        _video.SetEncoding(encoding);
        _image.SetEncoding(encoding);
    }
    /// <summary>
    /// 背景画像のスケール
    /// </summary>
    public float ImageScale { get; set; } = 1;
    /// <summary>
    /// 背景画像の表示位置
    /// </summary>
    public Point2<int> ImageOffset { get; set; } = new(0, 0);

    /// <inheritdoc/>
    public object Clone() => DeepCopy();

    /// <summary>
    /// ディープコピー
    /// </summary>
    /// <returns>複製</returns>
    public PmmBackGroundMedia DeepCopy() => new()
    {
        _audio = this._audio.DeepCopy(),
        _video = this._video.DeepCopy(),
        _image = this._image.DeepCopy(),
        _hasAudio = this._hasAudio,
        _hasVideo = this._hasVideo,
        _hasImage = this._hasImage,
        IsBlack = this.IsBlack,
        VideoScale = this.VideoScale,
        VideoOffset = this.VideoOffset with { },
        ImageScale = this.ImageScale,
        ImageOffset = this.ImageOffset with { },
    };
}
