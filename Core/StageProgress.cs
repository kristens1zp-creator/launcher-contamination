namespace MyLauncher.Core;

/// <summary>Прогресс этапа: доля 0..1 и текст статуса.</summary>
public readonly record struct StageProgress(double Fraction, string Message);

/// <summary>Прогресс скачивания файла.</summary>
public readonly record struct DownloadProgress(long BytesReceived, long? TotalBytes)
{
    public double Fraction => TotalBytes is > 0
        ? Math.Clamp((double)BytesReceived / TotalBytes.Value, 0, 1)
        : 0;

    public string ToMessage(string prefix)
    {
        return TotalBytes is > 0
            ? $"{prefix} — {Fraction * 100:0}% ({FormatMegabytes(BytesReceived)} / {FormatMegabytes(TotalBytes.Value)} МБ)"
            : $"{prefix} — {FormatMegabytes(BytesReceived)} МБ";
    }

    private static string FormatMegabytes(long bytes) => (bytes / 1024d / 1024d).ToString("0.0");
}
