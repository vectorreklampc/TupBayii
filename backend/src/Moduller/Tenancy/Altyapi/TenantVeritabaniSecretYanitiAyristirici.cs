using System.Buffers;
using System.Text;
using System.Text.Json;

namespace TupBayiProje.Moduller.Tenancy.Altyapi;

// TBP-60: OpenBao KV v2 "tenant-db/data/tenants/<id>/db" okumasinin ham yanit govdesini guvenilmez girdi olarak
// ayristirir. Govde sinirli, her nesnede tekrarli anahtar yasak; zarf KV v2 bicimindedir ve ic data yalniz tek bir
// "password" dizesi tasir. Silinmis/yok edilmis surum reddedilir. Hata sinifi sabittir; govde, referans veya parola
// hicbir istisna mesajina, ic istisnaya ya da ToString ciktisina yazilmaz.
internal static class TenantVeritabaniSecretYanitiAyristirici
{
    // Tek parola ve KV v2 metadata'si tasiyan zarf pratikte 1 KiB altindadir; 16 KiB custom_metadata ve sunucu
    // alanlarina pay birakirken JsonDocument tahsisini sinirlar. Govdeyi okuyan katman en fazla bu sinir+1 bayt okur.
    internal const int AzamiGovdeBayti = 16 * 1024;

    // Uretilen DB parolalari 32-88 karakterdir; 256 karakter elle girilen guclu parolaya da yeter, fazlasi hatadir.
    internal const int AzamiParolaKarakteri = 256;

    // Zarf derinligi en fazla 4'tur (kok > data > metadata > custom_metadata); fazlasi ayristirilmadan reddedilir.
    private static readonly JsonDocumentOptions BelgeSecenekleri = new()
    {
        AllowDuplicateProperties = false,
        AllowTrailingCommas = false,
        CommentHandling = JsonCommentHandling.Disallow,
        MaxDepth = 8,
    };

    internal static TenantVeritabaniParolasi Ayristir(ReadOnlyMemory<byte> govde)
    {
        if (govde.IsEmpty || govde.Length > AzamiGovdeBayti)
        {
            throw Hata(TenantVeritabaniSecretHataSinifi.YanitGecersiz);
        }

        JsonDocument belge;
        try
        {
            belge = JsonDocument.Parse(govde, BelgeSecenekleri);
        }
        catch (Exception hata) when (hata is JsonException or InvalidOperationException)
        {
            // JSON ayrisma hatasi govdeden token parcasi tasiyabilir; tekrarli anahtar denetimi
            // bozuk UTF-16 anahtarinda InvalidOperationException da atabilir. Ic hata baglanmaz.
            throw Hata(TenantVeritabaniSecretHataSinifi.YanitGecersiz);
        }

        using (belge)
        {
            try
            {
                return Dogrula(belge.RootElement);
            }
            catch (InvalidOperationException hata) when (hata is not TenantVeritabaniSecretHatasi)
            {
                // Anahtar veya dizedeki kacisli tek surrogate okumada patlar; ic istisna olarak baglanmaz.
                throw Hata(TenantVeritabaniSecretHataSinifi.YanitGecersiz);
            }
        }
    }

    private static TenantVeritabaniParolasi Dogrula(JsonElement kok)
    {
        // Sarmalanmis (wrap) veya auth yaniti secret okumasi degildir; diger ust alanlar secret tasimaz.
        if (kok.ValueKind != JsonValueKind.Object
            || !kok.TryGetProperty("data", out var zarf)
            || zarf.ValueKind != JsonValueKind.Object
            || !NullVeyaYok(kok, "wrap_info")
            || !NullVeyaYok(kok, "auth"))
        {
            throw Hata(TenantVeritabaniSecretHataSinifi.YanitGecersiz);
        }

        foreach (var alan in kok.EnumerateObject())
        {
            var deger = alan.Value;
            var gecerli = alan.Name switch
            {
                "data" => deger.ValueKind == JsonValueKind.Object,
                "request_id" or "lease_id" => deger.ValueKind == JsonValueKind.String,
                "renewable" => deger.ValueKind is JsonValueKind.True or JsonValueKind.False,
                "lease_duration" => deger.ValueKind == JsonValueKind.Number
                    && deger.TryGetInt64(out var saniye) && saniye >= 0,
                "mount_type" => deger.ValueKind == JsonValueKind.String && deger.GetString() == "kv",
                "wrap_info" or "auth" => deger.ValueKind == JsonValueKind.Null,
                "warnings" => deger.ValueKind == JsonValueKind.Null
                    || deger.ValueKind == JsonValueKind.Array
                        && deger.EnumerateArray().All(uyari => uyari.ValueKind == JsonValueKind.String),
                _ => false,
            };
            if (!gecerli)
            {
                throw Hata(TenantVeritabaniSecretHataSinifi.YanitGecersiz);
            }
        }

        JsonElement? icData = null;
        JsonElement? metadata = null;
        foreach (var alan in zarf.EnumerateObject())
        {
            switch (alan.Name)
            {
                case "data":
                    icData = alan.Value;
                    break;
                case "metadata":
                    metadata = alan.Value;
                    break;
                default:
                    throw Hata(TenantVeritabaniSecretHataSinifi.YanitGecersiz);
            }
        }

        if (icData is not { } secret
            || secret.ValueKind is not (JsonValueKind.Object or JsonValueKind.Null)
            || metadata is not { ValueKind: JsonValueKind.Object } surum
            || !SurumMetadatasiniOku(surum, out var silinmis))
        {
            throw Hata(TenantVeritabaniSecretHataSinifi.YanitGecersiz);
        }

        // OpenBao silinmis/yok edilmis surumde data'yi null doner; ileri tarihli deletion_time da kabul edilmez.
        if (silinmis)
        {
            throw Hata(TenantVeritabaniSecretHataSinifi.SecretSilinmis);
        }

        if (secret.ValueKind == JsonValueKind.Null)
        {
            throw Hata(TenantVeritabaniSecretHataSinifi.YanitGecersiz);
        }

        return new TenantVeritabaniParolasi(ParolayiOku(secret));
    }

    // KV v2 surum metadata'si: created_time, deletion_time, destroyed, version zorunlu; custom_metadata istege bagli.
    private static bool SurumMetadatasiniOku(JsonElement metadata, out bool silinmis)
    {
        silinmis = false;
        var olusturmaVar = false;
        var silmeVar = false;
        var yokEdildiVar = false;
        var surumVar = false;

        foreach (var alan in metadata.EnumerateObject())
        {
            var deger = alan.Value;
            switch (alan.Name)
            {
                case "created_time" when deger.ValueKind == JsonValueKind.String:
                    olusturmaVar = true;
                    break;
                case "deletion_time" when deger.ValueKind == JsonValueKind.String:
                    silmeVar = true;
                    silinmis |= deger.GetString()!.Length != 0;
                    break;
                case "destroyed" when deger.ValueKind is JsonValueKind.True or JsonValueKind.False:
                    yokEdildiVar = true;
                    silinmis |= deger.GetBoolean();
                    break;
                case "version" when deger.ValueKind == JsonValueKind.Number
                    && deger.TryGetInt32(out var surum) && surum >= 1:
                    surumVar = true;
                    break;
                case "custom_metadata" when deger.ValueKind is JsonValueKind.Object or JsonValueKind.Null:
                    break;
                default:
                    return false;
            }
        }

        return olusturmaVar && silmeVar && yokEdildiVar && surumVar;
    }

    // Ic data tam olarak { "password": "<parola>" } olmalidir; parola normallestirilmez, yalniz dogrulanir.
    private static string ParolayiOku(JsonElement secret)
    {
        string? parola = null;
        foreach (var alan in secret.EnumerateObject())
        {
            if (parola is not null || alan.Name != "password" || alan.Value.ValueKind != JsonValueKind.String)
            {
                throw Hata(TenantVeritabaniSecretHataSinifi.SecretGecersiz);
            }

            try
            {
                parola = alan.Value.GetString()!;
            }
            catch (InvalidOperationException)
            {
                throw Hata(TenantVeritabaniSecretHataSinifi.SecretGecersiz);
            }
        }

        if (parola is null
            || parola.Length > AzamiParolaKarakteri
            || string.IsNullOrWhiteSpace(parola)
            || !KontrolsuzVeGecerliUtf16(parola))
        {
            throw Hata(TenantVeritabaniSecretHataSinifi.SecretGecersiz);
        }

        return parola;
    }

    // Kacisli tek surrogate ("\ud800") ve C0/DEL/C1 kontrol karakterleri reddedilir.
    private static bool KontrolsuzVeGecerliUtf16(string deger)
    {
        var kalan = deger.AsSpan();
        while (!kalan.IsEmpty)
        {
            if (Rune.DecodeFromUtf16(kalan, out var karakter, out var uzunluk) != OperationStatus.Done
                || Rune.IsControl(karakter))
            {
                return false;
            }

            kalan = kalan[uzunluk..];
        }

        return true;
    }

    private static bool NullVeyaYok(JsonElement nesne, string ad) =>
        !nesne.TryGetProperty(ad, out var deger) || deger.ValueKind == JsonValueKind.Null;

    private static TenantVeritabaniSecretHatasi Hata(TenantVeritabaniSecretHataSinifi sinif) => new(sinif);
}

// Dogrulanmis tenant DB parolasi. Varsayilan ToString yalniz tip adini yazar; record degildir ki deger sizmasin.
internal sealed class TenantVeritabaniParolasi
{
    internal TenantVeritabaniParolasi(string deger) => Deger = deger;

    internal string Deger { get; }
}

internal enum TenantVeritabaniSecretHataSinifi
{
    // Govde sinir disi, JSON degil, tekrarli anahtarli veya KV v2 zarfi/surum metadata'si bozuk.
    YanitGecersiz,

    // Surum silinmis (deletion_time dolu) veya yok edilmis (destroyed true).
    SecretSilinmis,

    // Zarf gecerli fakat ic data tek ve gecerli bir "password" dizesi degil.
    SecretGecersiz,
}

// Mesaj yalniz sabit siniftan uretilir; govde, secret referansi, parola veya tenant kimligi tasimaz.
#pragma warning disable CA1032, CA1064 // Serbest mesajli kurucular deger sizdirabilir; tip Tenancy disina acilmaz.
internal sealed class TenantVeritabaniSecretHatasi(TenantVeritabaniSecretHataSinifi sinif)
    : InvalidOperationException($"Tenant veritabani secret yaniti kullanilamaz: {sinif}.")
#pragma warning restore CA1032, CA1064
{
    public TenantVeritabaniSecretHataSinifi Sinif { get; } = sinif;
}
