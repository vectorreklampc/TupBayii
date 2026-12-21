using System.Security.Cryptography;
using TupBayiProje.Moduller.Licensing.Domain;

namespace TupBayiProje.Moduller.Licensing.Altyapi;

// ADR-010 / TBP-172: imzalama yalniz sunucuda. Private key bu sinifin disina
// cikmaz, loglanmaz; cihaza yalniz public key gider. Revoke/askiya alinmis
// lisans veya cihaz icin artefakt uretilmez — mevcut artefakt sure sonunda
// (en cok GecerlilikSuresi) kendiliginden biter, sunucu sync kabulu zaten ret eder.
public sealed class OfflineLisansUretici : IDisposable
{
    public const string HataKoduUretimGecersiz = "OFFLINE_URETIM_GECERSIZ";

    private readonly string anahtarKimligi;
    private readonly ECDsa ozelAnahtar;

    public OfflineLisansUretici(string anahtarKimligi, ECDsa ozelAnahtar)
    {
        ArgumentNullException.ThrowIfNull(ozelAnahtar);
        if (ozelAnahtar.ExportParameters(false).Curve.Oid.Value != OfflineLisansDogrulayici.NistP256Oid)
        {
            throw new ArgumentException(
                $"{HataKoduUretimGecersiz}: anahtar ECDSA P-256 olmalidir.", nameof(ozelAnahtar));
        }

        this.anahtarKimligi = anahtarKimligi;
        this.ozelAnahtar = ozelAnahtar;
    }

    public string Uret(Lisans lisans, Cihaz cihaz, DateTimeOffset simdi)
    {
        ArgumentNullException.ThrowIfNull(lisans);
        ArgumentNullException.ThrowIfNull(cihaz);

        if (cihaz.LisansId != lisans.Id || cihaz.TenantId != lisans.TenantId)
        {
            throw new InvalidOperationException($"{HataKoduUretimGecersiz}: cihaz bu lisansa ait degil.");
        }

        if (lisans.Durum != LisansDurumu.Aktif || cihaz.Durum != CihazDurumu.Aktif)
        {
            throw new InvalidOperationException(
                $"{HataKoduUretimGecersiz}: yalniz Aktif lisans ve Aktif cihaz icin artefakt uretilir.");
        }

        var artefakt = OfflineLisansArtefakti.Olustur(anahtarKimligi, lisans.Id, cihaz.Id, lisans.TenantId, simdi);
        var imza = ozelAnahtar.SignData(
            artefakt.KanonikBayt(), HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        return OfflineLisansDogrulayici.Birlestir(artefakt, imza);
    }

    public byte[] HerkeseAcikAnahtar() => ozelAnahtar.ExportSubjectPublicKeyInfo();

    public void Dispose() => ozelAnahtar.Dispose();
}
