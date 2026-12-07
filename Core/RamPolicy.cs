namespace MyLauncher.Core;

/// <summary>Рекомендации по объёму памяти для Java.</summary>
public static class RamPolicy
{
    /// <summary>Рекомендуемый объём памяти по общему объёму ОЗУ компьютера.</summary>
    public static int Recommend(int totalRamGb)
    {
        var recommended = Math.Max(1, totalRamGb) switch
        {
            <= 4 => 2,
            <= 8 => 4,
            <= 16 => 6,
            _ => 8,
        };

        return Math.Clamp(recommended, AppConfig.MinRamGb, Max(totalRamGb));
    }

    /// <summary>Максимум, который имеет смысл выделить Java.</summary>
    public static int Max(int totalRamGb) =>
        Math.Clamp(
            Math.Min(AppConfig.MaxRamGb, Math.Max(1, totalRamGb)),
            AppConfig.MinRamGb,
            AppConfig.MaxRamGb);
}
