namespace TupBayiProje.Moduller.TenantOperations.Domain;

// SOT-OPS-001: sube tanimi. Isletmeye aittir; tenant DB'nin tup semasinda tutulur.
// Pasiflestirme idempotent ve geri alinamaz — silme yerine zaman damgasi tasir.
public sealed class Sube
{
    public const int AdAzamiUzunlugu = 120;

    private Sube(Guid id, Guid isletmeId, string ad)
    {
        Id = id;
        IsletmeId = isletmeId;
        Ad = ad;
    }

    public Guid Id { get; private set; }

    public Guid IsletmeId { get; private set; }

    public string Ad { get; private set; }

    public DateTimeOffset OlusturmaZamani { get; private set; }

    public DateTimeOffset GuncellemeZamani { get; private set; }

    // Ilk pasif zamani korunur (Kullanici.Pasiflestir ile ayni idempotent kural).
    public DateTimeOffset? PasiflestirmeZamani { get; private set; }

    public static Sube Olustur(Guid isletmeId, string ad, DateTimeOffset simdi)
    {
        if (isletmeId == Guid.Empty)
        {
            throw new ArgumentException("Isletme kimligi bos olamaz.", nameof(isletmeId));
        }

        var sube = new Sube(Guid.CreateVersion7(), isletmeId, AdNormallestir(ad));
        sube.OlusturmaZamani = sube.GuncellemeZamani = simdi.ToUniversalTime();
        return sube;
    }

    public void YenidenAdlandir(string ad, DateTimeOffset simdi)
    {
        Ad = AdNormallestir(ad);
        GuncellemeZamani = simdi.ToUniversalTime();
    }

    public void Pasiflestir(DateTimeOffset simdi) => PasiflestirmeZamani ??= simdi.ToUniversalTime();

    private static string AdNormallestir(string ad)
    {
        ArgumentNullException.ThrowIfNull(ad);

        var normal = ad.Trim();
        if (normal.Length is 0 || normal.Length > AdAzamiUzunlugu)
        {
            throw new ArgumentException(
                $"Sube adi 1-{AdAzamiUzunlugu} karakter olmalidir.", nameof(ad));
        }

        return normal;
    }
}
