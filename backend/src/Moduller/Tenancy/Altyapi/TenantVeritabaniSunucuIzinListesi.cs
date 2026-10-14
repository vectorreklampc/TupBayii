using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text.RegularExpressions;

namespace TupBayiProje.Moduller.Tenancy.Altyapi;

// TBP-60: tenant DB sunuculari icin operator sahipli kanonik "host:port" izin listesi.
// Host kucuk harf DNS adi, kanonik IPv4 ya da koseli parantezli kanonik IPv6'dir ("[::1]:5432"; Master'da "::1" saklanir).
// Girdiler ve Master degerleri normallestirilmez; eslesme ordinal ve birebirdir. Gecersiz girdi degeri hataya yazilmaz.
internal sealed partial class TenantVeritabaniSunucuIzinListesi
{
    private readonly HashSet<(string Sunucu, int Port)> _girdiler = [];

    internal TenantVeritabaniSunucuIzinListesi(IEnumerable<string> girdiler)
    {
        ArgumentNullException.ThrowIfNull(girdiler);

        foreach (var girdi in girdiler)
        {
            if (girdi is null || !KanonikCoz(girdi, out var sunucu, out var port))
            {
                throw new ArgumentException("Izin listesi girdisi kanonik host:port degil.", nameof(girdiler));
            }

            _girdiler.Add((sunucu, port));
        }
    }

    internal bool IzinliMi(string sunucu, int port) => _girdiler.Contains((sunucu, port));

    private static bool KanonikCoz(string girdi, out string sunucu, out int port)
    {
        sunucu = string.Empty;
        port = 0;

        var eslesme = GirdiDeseni().Match(girdi);
        if (!eslesme.Success)
        {
            return false;
        }

        port = int.Parse(eslesme.Groups["port"].ValueSpan, CultureInfo.InvariantCulture);
        if (port > 65535)
        {
            return false;
        }

        if (eslesme.Groups["ipv6"].Success)
        {
            sunucu = eslesme.Groups["ipv6"].Value;
            return IPAddress.TryParse(sunucu, out var ipv6)
                && ipv6.AddressFamily == AddressFamily.InterNetworkV6
                && ipv6.ScopeId == 0
                && !ipv6.IsIPv4MappedToIPv6
                && string.Equals(ipv6.ToString(), sunucu, StringComparison.Ordinal);
        }

        sunucu = eslesme.Groups["dns"].Value;
        if (sunucu.Length > 253)
        {
            return false;
        }

        // Son etiketi sayisal gorunen (veya IP olarak cozulebilen) adlar DNS sayilmaz; resolver bunlari
        // inet_aton kisaltmasi/oktal/hex IPv4 olarak yorumlayabilir. Yalniz kanonik dort-oktet IPv4 kabul edilir.
        var sonEtiket = sunucu[(sunucu.LastIndexOf('.') + 1)..];
        if (SayisalEtiketDeseni().IsMatch(sonEtiket) || IPAddress.TryParse(sunucu, out _))
        {
            return IPAddress.TryParse(sunucu, out var ipv4)
                && ipv4.AddressFamily == AddressFamily.InterNetwork
                && string.Equals(ipv4.ToString(), sunucu, StringComparison.Ordinal);
        }

        return true;
    }

    // Kucuk harf DNS etiketleri (IPv4 dahil) veya koseli parantezli IPv6 adayi; sonda nokta, sema, kimlik bilgisi,
    // yol ve bosluk yoktur. IPv6 adayi IPAddress ile kanonikligi ayrica dogrulanir. Port onde sifirsiz ondalik sayidir.
    [GeneratedRegex(
        @"\A(?:(?<dns>[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?(?:\.[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?)*)|\[(?<ipv6>[0-9a-f:.]{2,45})\]):(?<port>[1-9][0-9]{0,4})\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex GirdiDeseni();

    [GeneratedRegex(@"\A(?:[0-9]+|0x[0-9a-f]*)\z", RegexOptions.CultureInvariant)]
    private static partial Regex SayisalEtiketDeseni();
}
