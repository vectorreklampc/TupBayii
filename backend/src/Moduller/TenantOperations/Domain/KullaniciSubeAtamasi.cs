namespace TupBayiProje.Moduller.TenantOperations.Domain;

// SOT-OPS-003: tenant kullanici referansi ve sube atamasi. KullaniciId Identity
// `kullanici` kaydina mantiksal referanstir — tenant DB ile Master DB arasinda
// fiziksel FK kurulamaz (sozlesme 2.3); dogrulama uygulama katmaninda yapilir.
// Ayni kullanicinin baska tenant'taki atamasi bu kaydi etkilemez (tenant DB
// zaten fiziksel olarak ayridir). Bir kullanicinin birden fazla subeye atamasi
// olabilir; ayni (kullanici, sube) ciftinin tek aktif kaydini DB zorlar.
public sealed class KullaniciSubeAtamasi
{
    private KullaniciSubeAtamasi(Guid id, Guid isletmeId, Guid subeId, Guid kullaniciId)
    {
        Id = id;
        IsletmeId = isletmeId;
        SubeId = subeId;
        KullaniciId = kullaniciId;
    }

    public Guid Id { get; private set; }

    public Guid IsletmeId { get; private set; }

    // Fiziksel FK: ayni tenant DB icindeki sube'ye (bilesik FK ile isletme
    // tutarliligi korunur — depo'daki kalip).
    public Guid SubeId { get; private set; }

    // Identity `kullanici` kimligi; FK'siz mantiksal referans (sozlesme 2.3).
    public Guid KullaniciId { get; private set; }

    public DateTimeOffset OlusturmaZamani { get; private set; }

    public DateTimeOffset? PasiflestirmeZamani { get; private set; }

    public bool AktifMi => PasiflestirmeZamani is null;

    public static KullaniciSubeAtamasi Olustur(
        Guid isletmeId, Guid subeId, Guid kullaniciId, DateTimeOffset simdi)
    {
        if (isletmeId == Guid.Empty)
        {
            throw new ArgumentException("Isletme kimligi bos olamaz.", nameof(isletmeId));
        }

        if (subeId == Guid.Empty)
        {
            throw new ArgumentException("Sube kimligi bos olamaz.", nameof(subeId));
        }

        if (kullaniciId == Guid.Empty)
        {
            throw new ArgumentException("Kullanici kimligi bos olamaz.", nameof(kullaniciId));
        }

        var atama = new KullaniciSubeAtamasi(Guid.CreateVersion7(), isletmeId, subeId, kullaniciId);
        atama.OlusturmaZamani = simdi.ToUniversalTime();
        return atama;
    }

    // Atama kaldirma geri alinmaz; tekrar cagri ilk zamani korur.
    public void Pasiflestir(DateTimeOffset simdi) => PasiflestirmeZamani ??= simdi.ToUniversalTime();
}
