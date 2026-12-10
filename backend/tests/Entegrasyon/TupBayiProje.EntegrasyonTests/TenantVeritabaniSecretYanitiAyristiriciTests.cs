using System.Text;
using TupBayiProje.Moduller.Tenancy.Altyapi;
using Xunit;

namespace TupBayiProje.EntegrasyonTests;

// TBP-60: OpenBao KV v2 ham yaniti guvenilmezdir; zarf, surum metadata'si ve tek "password" alani birebir dogrulanir.
// Hata yalniz sabit sinif tasir; govde, referans veya parola mesaja ve ic istisnaya yazilmaz.
public sealed class TenantVeritabaniSecretYanitiAyristiriciTests
{
    private const string Parola = "Gizli-Parola_9x!Q";
    private const string Referans = "tenants/0192f0a0-0000-7000-8000-000000000001/db";

    private const string Metadata =
        """{"created_time":"2026-10-14T07:00:00.000000Z","custom_metadata":null,"deletion_time":"","destroyed":false,"version":3}""";

    [Fact]
    public void GecerliYanit_ParolayiDegistirmedenDoner()
    {
        var parola = Ayristir(Yanit(IcData(Parola)));

        Assert.Equal(Parola, parola.Deger);
        Assert.DoesNotContain(Parola, parola.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("a")]
    [InlineData(" ic bosluklu parola ")]
    [InlineData("turkce-\x00E7\x011F\x0131\x015F-\x0130\x015E")]
    [InlineData("emoji-\U0001F511")]
    public void SinirIcindekiParola_Kabul(string deger)
    {
        Assert.Equal(deger, Ayristir(Yanit(IcData(deger))).Deger);
    }

    [Fact]
    public void AzamiUzunluktakiParola_Kabul_BirFazlasiReddedilir()
    {
        var sinirda = new string('p', TenantVeritabaniSecretYanitiAyristirici.AzamiParolaKarakteri);

        Assert.Equal(sinirda, Ayristir(Yanit(IcData(sinirda))).Deger);
        SinifBekle(TenantVeritabaniSecretHataSinifi.SecretGecersiz, Yanit(IcData(sinirda + "p")));
    }

    [Fact]
    public void CustomMetadataYoksaVeyaNesneyse_Kabul()
    {
        const string metadataCustomYok =
            """{"created_time":"t","deletion_time":"","destroyed":false,"version":1}""";
        const string metadataCustomNesne =
            """{"created_time":"t","custom_metadata":{"sahip":"tbp"},"deletion_time":"","destroyed":false,"version":1}""";

        Assert.Equal(Parola, Ayristir(Yanit(IcData(Parola), metadataCustomYok)).Deger);
        Assert.Equal(Parola, Ayristir(Yanit(IcData(Parola), metadataCustomNesne)).Deger);
    }

    [Fact]
    public void BosVeyaSinirAsanGovde_YanitGecersiz()
    {
        SinifBekle(TenantVeritabaniSecretHataSinifi.YanitGecersiz, string.Empty);

        var dolgu = new string(' ', TenantVeritabaniSecretYanitiAyristirici.AzamiGovdeBayti);
        SinifBekle(TenantVeritabaniSecretHataSinifi.YanitGecersiz, Yanit(IcData(Parola)) + dolgu);
    }

    [Fact]
    public void SinirdakiGovde_Kabul()
    {
        var yanit = Yanit(IcData(Parola));
        var dolgu = new string(' ', TenantVeritabaniSecretYanitiAyristirici.AzamiGovdeBayti - Encoding.UTF8.GetByteCount(yanit));

        Assert.Equal(Parola, Ayristir(yanit + dolgu).Deger);
    }

    // Tekrarli anahtar her nesne seviyesinde reddedilir; son deger kazanimi ile parola ezilemez.
    [Theory]
    [InlineData("""{"data":{"data":{"password":"x"},"metadata":M},"data":{"data":{"password":"y"},"metadata":M}}""")]
    [InlineData("""{"data":{"data":{"password":"x"},"data":{"password":"y"},"metadata":M}}""")]
    [InlineData("""{"data":{"data":{"password":"x"},"metadata":M,"metadata":M}}""")]
    [InlineData("""{"data":{"data":{"password":"x","password":"y"},"metadata":M}}""")]
    [InlineData("""{"data":{"data":{"password":"x"},"metadata":{"created_time":"t","deletion_time":"","destroyed":false,"destroyed":true,"version":1}}}""")]
    [InlineData("""{"warnings":null,"warnings":null,"data":{"data":{"password":"x"},"metadata":M}}""")]
    [InlineData("""{"data":{"data":{"password":"x"},"metadata":{"created_time":"t","custom_metadata":{"a":"1","a":"2"},"deletion_time":"","destroyed":false,"version":1}}}""")]
    public void TekrarliAnahtar_YanitGecersiz(string sablon)
    {
        SinifBekle(TenantVeritabaniSecretHataSinifi.YanitGecersiz, sablon.Replace("M", Metadata, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("\"metin\"")]
    [InlineData("{}")]
    [InlineData("{\"data\":null}")]
    [InlineData("{\"data\":[]}")]
    [InlineData("{\"data\":{}}")]
    [InlineData("{\"data\":{\"data\":{\"password\":\"x\"}}}")]
    [InlineData("{\"data\":{\"metadata\":M}}")]
    [InlineData("{\"data\":{\"data\":{\"password\":\"x\"},\"metadata\":null}}")]
    [InlineData("{\"data\":{\"data\":\"x\",\"metadata\":M}}")]
    [InlineData("{\"data\":{\"data\":[],\"metadata\":M}}")]
    [InlineData("{\"data\":{\"data\":null,\"metadata\":M}}")]
    [InlineData("{\"data\":{\"data\":{\"password\":\"x\"},\"metadata\":M,\"ek\":1}}")]
    [InlineData("{\"data\":{\"data\":{\"password\":\"x\"},\"metadata\":M},\"wrap_info\":{\"token\":\"t\"}}")]
    [InlineData("{\"data\":{\"data\":{\"password\":\"x\"},\"metadata\":M},\"auth\":{}}")]
    [InlineData("{\"data\":{\"data\":{\"password\":\"x\"},\"metadata\":M},\"extra\":1}")]
    [InlineData("{\"data\":{\"data\":{\"password\":\"x\"},\"metadata\":M},\"mount_type\":\"transit\"}")]
    [InlineData("{\"data\":{\"data\":{\"password\":\"x\"},\"metadata\":M},\"mount_type\":\"\\ud800\"}")]
    [InlineData("{\"data\":{\"data\":{\"password\":\"x\"},\"metadata\":M},\"lease_duration\":-1}")]
    [InlineData("{\"data\":{\"data\":{\"password\":\"x\"},\"metadata\":M},\"warnings\":[1]}")]
    [InlineData("{\"data\":{\"data\":{\"password\":\"x\"},\"metadata\":M},}")]
    [InlineData("{\"data\":{\"data\":{\"password\":\"x\"},\"metadata\":M}} // yorum")]
    [InlineData("{\"data\":{\"data\":{\"password\":\"x\"},\"metadata\":M}}{}")]
    [InlineData("{\"data\":{\"data\":{\"password\":\"x\"},\"metadata\":M}")]
    [InlineData("{\"data\":{\"data\":{\"password\":\"x\"},\"metadata\":M},\"warnings\":[[[[[[[[1]]]]]]]]}")]
    [InlineData("{\"data\":{\"data\":{\"password\":\"x\"},\"metadata\":M,\"\\ud800\":1}}")]
    [InlineData("{\"data\":{\"data\":{\"password\":\"x\"},\"metadata\":{\"created_time\":\"t\",\"\\udc00\":1}}}")]
    public void BozukZarf_YanitGecersiz(string sablon)
    {
        SinifBekle(TenantVeritabaniSecretHataSinifi.YanitGecersiz, sablon.Replace("M", Metadata, StringComparison.Ordinal));
    }

    [Fact]
    public void BilinenUstAlanlar_Kabul()
    {
        var yanit = $$"""
            {"request_id":"r","lease_id":"","renewable":false,"lease_duration":0,"data":{"data":{"password":"{{Parola}}"},"metadata":{{Metadata}}},"wrap_info":null,"warnings":null,"auth":null,"mount_type":"kv"}
            """;

        Assert.Equal(Parola, Ayristir(yanit).Deger);
    }

    [Theory]
    [InlineData("""{"deletion_time":"","destroyed":false,"version":1}""")]
    [InlineData("""{"created_time":"t","destroyed":false,"version":1}""")]
    [InlineData("""{"created_time":"t","deletion_time":"","version":1}""")]
    [InlineData("""{"created_time":"t","deletion_time":"","destroyed":false}""")]
    [InlineData("""{"created_time":1,"deletion_time":"","destroyed":false,"version":1}""")]
    [InlineData("""{"created_time":"t","deletion_time":null,"destroyed":false,"version":1}""")]
    [InlineData("""{"created_time":"t","deletion_time":"","destroyed":"false","version":1}""")]
    [InlineData("""{"created_time":"t","deletion_time":"","destroyed":0,"version":1}""")]
    [InlineData("""{"created_time":"t","deletion_time":"","destroyed":false,"version":0}""")]
    [InlineData("""{"created_time":"t","deletion_time":"","destroyed":false,"version":-1}""")]
    [InlineData("""{"created_time":"t","deletion_time":"","destroyed":false,"version":1.5}""")]
    [InlineData("""{"created_time":"t","deletion_time":"","destroyed":false,"version":"1"}""")]
    [InlineData("""{"created_time":"t","deletion_time":"","destroyed":false,"version":null}""")]
    [InlineData("""{"created_time":"t","deletion_time":"","destroyed":false,"version":[1]}""")]
    [InlineData("""{"created_time":"t","deletion_time":"","destroyed":false,"version":{"v":1}}""")]
    [InlineData("""{"created_time":"t","deletion_time":"","destroyed":false,"version":true}""")]
    [InlineData("""{"created_time":"t","deletion_time":"","destroyed":false,"version":false}""")]
    [InlineData("""{"created_time":"t","deletion_time":"","destroyed":false,"version":1,"custom_metadata":"x"}""")]
    [InlineData("""{"created_time":"t","deletion_time":"","destroyed":false,"version":1,"ek":null}""")]
    public void BozukSurumMetadatasi_YanitGecersiz(string metadata)
    {
        SinifBekle(TenantVeritabaniSecretHataSinifi.YanitGecersiz, Yanit(IcData(Parola), metadata));
    }

    // OpenBao silinmis/yok edilmis surumde data'yi null doner; data dolu gelse de surum kullanilmaz.
    [Theory]
    [InlineData("""{"created_time":"t","deletion_time":"2026-10-14T08:00:00Z","destroyed":false,"version":3}""", true)]
    [InlineData("""{"created_time":"t","deletion_time":"","destroyed":true,"version":3}""", true)]
    [InlineData("""{"created_time":"t","deletion_time":"2026-10-14T08:00:00Z","destroyed":true,"version":3}""", true)]
    [InlineData("""{"created_time":"t","deletion_time":"2099-01-01T00:00:00Z","destroyed":false,"version":3}""", false)]
    [InlineData("""{"created_time":"t","deletion_time":"","destroyed":true,"version":3}""", false)]
    public void SilinmisVeyaYokEdilmisSurum_SecretSilinmis(string metadata, bool dataNull)
    {
        var icData = dataNull ? "null" : IcData(Parola);

        SinifBekle(TenantVeritabaniSecretHataSinifi.SecretSilinmis, Yanit(icData, metadata));
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"password":null}""")]
    [InlineData("""{"password":1}""")]
    [InlineData("""{"password":true}""")]
    [InlineData("""{"password":{}}""")]
    [InlineData("""{"password":["x"]}""")]
    [InlineData("""{"Password":"x"}""")]
    [InlineData("""{"parola":"x"}""")]
    [InlineData("""{"password":"x","username":"u"}""")]
    [InlineData("""{"username":"u","password":"x"}""")]
    [InlineData("""{"password":""}""")]
    [InlineData("""{"password":" "}""")]
    [InlineData("""{"password":"\t\n "}""")]
    [InlineData("{\"password\":\"\\u3000\"}")]
    [InlineData("""{"password":"a\u0000b"}""")]
    [InlineData("""{"password":"a\nb"}""")]
    [InlineData("""{"password":"a\rb"}""")]
    [InlineData("""{"password":"a\tb"}""")]
    [InlineData("""{"password":"a\u007fb"}""")]
    [InlineData("""{"password":"a\u0085b"}""")]
    [InlineData("""{"password":"a\ud800b"}""")]
    [InlineData("""{"password":"a\udc00"}""")]
    public void GecersizIcData_SecretGecersiz(string icData)
    {
        SinifBekle(TenantVeritabaniSecretHataSinifi.SecretGecersiz, Yanit(icData));
    }

    [Fact]
    public void GecersizUtf8Govde_YanitGecersiz()
    {
        var bayt = Encoding.UTF8.GetBytes(Yanit(IcData("ab")));
        var indeks = Array.IndexOf(bayt, (byte)'a');
        bayt[indeks] = 0xFF;

        var hata = Assert.Throws<TenantVeritabaniSecretHatasi>(() => TenantVeritabaniSecretYanitiAyristirici.Ayristir(bayt));

        Assert.Equal(TenantVeritabaniSecretHataSinifi.YanitGecersiz, hata.Sinif);
        Assert.Null(hata.InnerException);
    }

    // Hata mesaji, ToString ve ic istisna govdeden, referanstan veya paroladan hicbir parca tasimaz.
    [Theory]
    [InlineData("{\"data\":{\"data\":{\"password\":\"PAROLA\"},\"metadata\":M},\"REFERANS\":}")]
    [InlineData("{\"data\":{\"data\":{\"password\":\"PAROLA\",\"REFERANS\":\"x\"},\"metadata\":M}}")]
    [InlineData("{\"data\":{\"data\":{\"password\":\"PAROLA\\n\"},\"metadata\":M}}")]
    [InlineData("{\"data\":{\"data\":{\"password\":\"PAROLA\"},\"metadata\":M,\"REFERANS\":1}}")]
    [InlineData("PAROLA REFERANS")]
    public void Hata_GovdeReferansVeParolaSizdirmaz(string sablon)
    {
        var govde = sablon
            .Replace("M", Metadata, StringComparison.Ordinal)
            .Replace("PAROLA", Parola, StringComparison.Ordinal)
            .Replace("REFERANS", Referans, StringComparison.Ordinal);

        var hata = Assert.Throws<TenantVeritabaniSecretHatasi>(() => Ayristir(govde));
        var metin = hata.ToString();

        Assert.Null(hata.InnerException);
        Assert.DoesNotContain(Parola, metin, StringComparison.Ordinal);
        Assert.DoesNotContain(Referans, metin, StringComparison.Ordinal);
        Assert.DoesNotContain("tenants/", metin, StringComparison.Ordinal);
        Assert.DoesNotContain("password", metin, StringComparison.Ordinal);
    }

    private static string IcData(string parola) =>
        $$"""{"password":{{System.Text.Json.JsonSerializer.Serialize(parola)}}}""";

    private static string Yanit(string icData, string metadata = Metadata) =>
        $$$"""{"data":{"data":{{{icData}}},"metadata":{{{metadata}}}}}""";

    private static TenantVeritabaniParolasi Ayristir(string govde) =>
        TenantVeritabaniSecretYanitiAyristirici.Ayristir(Encoding.UTF8.GetBytes(govde));

    private static void SinifBekle(TenantVeritabaniSecretHataSinifi beklenen, string govde)
    {
        var hata = Assert.Throws<TenantVeritabaniSecretHatasi>(() => Ayristir(govde));

        Assert.Equal(beklenen, hata.Sinif);
        Assert.Null(hata.InnerException);
    }
}
