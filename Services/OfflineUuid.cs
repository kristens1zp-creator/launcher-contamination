using System.Security.Cryptography;
using System.Text;

namespace MyLauncher.Services;

public static class OfflineUuid
{
    /// <summary>MD5-UUID v3 от строки "OfflinePlayer:ник".</summary>
    public static string FromName(string nickname)
    {
        var hash = MD5.HashData(Encoding.UTF8.GetBytes("OfflinePlayer:" + nickname));

        // version 3 и вариант RFC 4122
        hash[6] = (byte)((hash[6] & 0x0F) | 0x30);
        hash[8] = (byte)((hash[8] & 0x3F) | 0x80);

        var hex = Convert.ToHexString(hash).ToLowerInvariant();
        return $"{hex[..8]}-{hex[8..12]}-{hex[12..16]}-{hex[16..20]}-{hex[20..]}";
    }
}
