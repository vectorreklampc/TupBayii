namespace TupBayiProje.Moduller.TenantOperations.Domain;

// SOT-OPS-001: isletme profili. Tenant basina tek isletme kaydi vardir; tenant DB'nin
// tup semasinda tutulur ve tek yazma yetkisi Tenant Operations modulundedir.
public sealed class Isletme
{
    public const int UnvanAzamiUzunlugu = 200;
    public const int VergiNumarasiAzamiUzunlugu = 32;

    private Isletme(Guid id, string unvan)
    {
        Id = id;
        Unvan = unvan;
    }

    public Guid Id { get; private set; }

    public string Unvan { get; private set; }

    public string? VergiNumarasi { get; private set; }

    public DateTimeOffset OlusturmaZamani { get; private set; }

    public DateTimeOffset GuncellemeZamani { get; private set; }

    public static Isletme Olustur(string unvan, DateTimeOffset simdi)
    {
        var isletme = new Isletme(Guid.CreateVersion7(), UnvanNormallestir(unvan));
        isletme.OlusturmaZamani = isletme.GuncellemeZamani = simdi.ToUniversalTime();
        return isletme;
    }

    // Vergi numarasi bos string yerine null tutulur: ayni anlam icin tek temsil.
    public void Guncelle(string unvan, string? vergiNumarasi, DateTimeOffset simdi)
    {
        Unvan = UnvanNormallestir(unvan);
        VergiNumarasi = VergiNumarasiNormallestir(vergiNumarasi);
        GuncellemeZamani = simdi.ToUniversalTime();
    }

    private static string UnvanNormallestir(string unvan)
    {
        ArgumentNullException.ThrowIfNull(unvan);

        var normal = unvan.Trim();
        if (normal.Length is 0 || normal.Length > UnvanAzamiUzunlugu)
        {
            throw new ArgumentException(
                $"Unvan 1-{UnvanAzamiUzunlugu} karakter olmalidir.", nameof(unvan));
        }

        return normal;
    }

    private static string? VergiNumarasiNormallestir(string? vergiNumarasi)
    {
        var normal = vergiNumarasi?.Trim();
        if (string.IsNullOrEmpty(normal))
        {
            return null;
        }

        if (normal.Length > VergiNumarasiAzamiUzunlugu)
        {
            throw new ArgumentException(
                $"Vergi numarasi en fazla {VergiNumarasiAzamiUzunlugu} karakter olabilir.", nameof(vergiNumarasi));
        }

        return normal;
    }
}
