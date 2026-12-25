using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Xunit;

namespace TupBayiProje.EntegrasyonTests;

// Gercek HTTP yanitini contracts/openapi.json bilesen semasiyla karsilastirir:
// beklenen sekil koddan degil contract'tan okunur. Yalniz yanit semalarinin
// kullandigi anahtarlar desteklenir; taninmayan anahtar sessizce gecilmez.
// JSON Schema'dan siki: beyan edilmemis alan da ihlaldir, cunku yanlis adla
// yazilan opsiyonel alani istemci sessizce bos okur.
internal static class SozlesmeSemasi
{
    private static readonly JsonElement Belge = BelgeyiOku();
    private static readonly JsonElement Semalar =
        Belge.GetProperty("components").GetProperty("schemas");

    public static void UygunOlmali(string semaAdi, JsonElement deger)
    {
        var ihlaller = new List<string>();
        Dogrula(Semalar.GetProperty(semaAdi), deger, semaAdi, ihlaller);
        Assert.True(ihlaller.Count == 0, string.Join(Environment.NewLine, ihlaller));
    }

    // Kod yalniz dondugu durumun listesinde olmali: baska bir durumda da
    // yazarsa istemci yanlis dali kurar.
    public static void HataKoduBeyanliOlmali(string operasyon, HttpStatusCode durum, string kod)
    {
        var kodlar = Belge.GetProperty("paths").EnumerateObject()
            .SelectMany(yol => yol.Value.EnumerateObject())
            .Single(uc => uc.Value.ValueKind == JsonValueKind.Object &&
                uc.Value.TryGetProperty("operationId", out var ad) && ad.GetString() == operasyon)
            .Value.GetProperty("x-error-codes");
        var durumlar = kodlar.EnumerateObject()
            .Where(liste => liste.Value.EnumerateArray().Any(aday => aday.GetString() == kod))
            .Select(liste => liste.Name);
        Assert.Equal([durum.ToString("D")], durumlar);
    }

    private static void Dogrula(JsonElement sema, JsonElement deger, string yol, List<string> ihlaller)
    {
        foreach (var kural in sema.EnumerateObject())
        {
            switch (kural.Name)
            {
                case "$ref":
                    var hedef = kural.Value.GetString()!.Split('/')[^1];
                    Dogrula(Semalar.GetProperty(hedef), deger, yol, ihlaller);
                    break;
                case "oneOf":
                    Kosul(kural.Value.EnumerateArray().Count(secenek => Uyar(secenek, deger)) == 1);
                    break;
                case "type":
                    Kosul(kural.Value.ValueKind == JsonValueKind.Array
                        ? kural.Value.EnumerateArray().Any(tip => TipUyar(tip.GetString()!, deger))
                        : TipUyar(kural.Value.GetString()!, deger));
                    break;
                case "enum":
                    Kosul(kural.Value.EnumerateArray().Any(aday => JsonElement.DeepEquals(aday, deger)));
                    break;
                case "format" when deger.ValueKind == JsonValueKind.String:
                    Kosul(BicimUyar(kural.Value.GetString()!, deger));
                    break;
                case "pattern" when deger.ValueKind == JsonValueKind.String:
                    Kosul(Regex.IsMatch(deger.GetString()!, kural.Value.GetString()!));
                    break;
                case "minimum" when deger.ValueKind == JsonValueKind.Number:
                    Kosul(deger.GetDecimal() >= kural.Value.GetDecimal());
                    break;
                case "required" when deger.ValueKind == JsonValueKind.Object:
                    foreach (var ad in kural.Value.EnumerateArray().Select(ad => ad.GetString()!))
                    {
                        if (!deger.TryGetProperty(ad, out _))
                        {
                            ihlaller.Add($"{yol}.{ad}: zorunlu alan yok");
                        }
                    }

                    break;
                case "properties" when deger.ValueKind == JsonValueKind.Object:
                    foreach (var alan in deger.EnumerateObject())
                    {
                        if (kural.Value.TryGetProperty(alan.Name, out var alanSemasi))
                        {
                            Dogrula(alanSemasi, alan.Value, $"{yol}.{alan.Name}", ihlaller);
                        }
                        else
                        {
                            ihlaller.Add($"{yol}.{alan.Name}: contract'ta beyan edilmemis");
                        }
                    }

                    break;
                case "items" when deger.ValueKind == JsonValueKind.Array:
                    foreach (var (sira, oge) in deger.EnumerateArray().Index())
                    {
                        Dogrula(kural.Value, oge, $"{yol}[{sira}]", ihlaller);
                    }

                    break;
                case "description" or "format" or "pattern" or "minimum" or "required"
                    or "properties" or "additionalProperties" or "items":
                    break;
                default:
                    throw new NotSupportedException($"{yol}: desteklenmeyen sema anahtari '{kural.Name}'");
            }

            void Kosul(bool uygun)
            {
                if (!uygun)
                {
                    ihlaller.Add($"{yol}: {deger.GetRawText()} <> {kural.Name} {kural.Value.GetRawText()}");
                }
            }
        }
    }

    private static bool Uyar(JsonElement sema, JsonElement deger)
    {
        var ihlaller = new List<string>();
        Dogrula(sema, deger, string.Empty, ihlaller);
        return ihlaller.Count == 0;
    }

    private static bool TipUyar(string tip, JsonElement deger) => tip switch
    {
        "null" => deger.ValueKind == JsonValueKind.Null,
        "string" => deger.ValueKind == JsonValueKind.String,
        "number" => deger.ValueKind == JsonValueKind.Number,
        "integer" => deger.ValueKind == JsonValueKind.Number && deger.TryGetInt64(out _),
        "boolean" => deger.ValueKind is JsonValueKind.True or JsonValueKind.False,
        "array" => deger.ValueKind == JsonValueKind.Array,
        "object" => deger.ValueKind == JsonValueKind.Object,
        _ => throw new NotSupportedException($"desteklenmeyen tip '{tip}'"),
    };

    private static bool BicimUyar(string bicim, JsonElement deger) => bicim switch
    {
        "uuid" => deger.TryGetGuid(out _),
        "date-time" => deger.TryGetDateTimeOffset(out _),
        _ => throw new NotSupportedException($"desteklenmeyen bicim '{bicim}'"),
    };

    private static JsonElement BelgeyiOku()
    {
        for (var dizin = new DirectoryInfo(AppContext.BaseDirectory); dizin is not null; dizin = dizin.Parent)
        {
            var yol = Path.Combine(dizin.FullName, "contracts", "openapi.json");
            if (File.Exists(yol))
            {
                using var belge = JsonDocument.Parse(File.ReadAllText(yol));
                return belge.RootElement.Clone();
            }
        }

        throw new InvalidOperationException("contracts/openapi.json bulunamadi.");
    }
}
