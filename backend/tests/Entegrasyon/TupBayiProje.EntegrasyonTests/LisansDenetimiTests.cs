using Microsoft.EntityFrameworkCore;
using TupBayiProje.Moduller.Licensing.Altyapi;
using TupBayiProje.Moduller.Licensing.Domain;
using Xunit;

namespace TupBayiProje.EntegrasyonTests;

// TBP-174 / SOT-LIC-001 §4 erisim matrisi: gercek PostgreSQL'de lisans + cihaz
// state'inden kararli sonuc (Acik veya LIC_*/DEV_REVOKED) dogrulanir.
[Collection(PostgreSqlKoleksiyonu.Ad)]
public sealed class LisansDenetimiTests
{
    private static readonly DateTimeOffset Simdi = new(2026, 12, 22, 10, 0, 0, TimeSpan.Zero);

    private readonly PostgreSqlKonteyneri postgreSql;

    public LisansDenetimiTests(PostgreSqlKonteyneri postgreSql) =>
        this.postgreSql = postgreSql;

    private async Task<(string Dize, Guid TenantId, Lisans Lisans)> KurAsync(
        LisansDurumu lisansDurumu, CihazDurumu? cihazDurumu)
    {
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        var tenantId = Guid.CreateVersion7();
        await using var baglam = PostgreSqlKonteyneri.LicensingBaglamiOlustur(dize);
        await baglam.Database.MigrateAsync();
        var abonelik = Abonelik.Baslat(tenantId, 14, 30, 7, 3, Simdi);
        var lisans = Lisans.Olustur(abonelik, Simdi);
        switch (lisansDurumu)
        {
            case LisansDurumu.Aktif:
                lisans.Aktiflestir(Simdi);
                break;
            case LisansDurumu.Askida:
                lisans.Aktiflestir(Simdi);
                lisans.AskiyaAl(Simdi);
                break;
            case LisansDurumu.GeriAlindi:
                lisans.Aktiflestir(Simdi);
                lisans.GeriAl(Simdi);
                break;
            case LisansDurumu.Beklemede:
                break;
            default:
                throw new InvalidOperationException();
        }

        baglam.AddRange(abonelik, lisans);
        if (cihazDurumu is not null)
        {
            var cihaz = Cihaz.Kaydet(lisans, "kasa-1", Simdi);
            switch (cihazDurumu)
            {
                case CihazDurumu.Aktif:
                    cihaz.Aktiflestir(Simdi);
                    break;
                case CihazDurumu.Askida:
                    cihaz.Aktiflestir(Simdi);
                    cihaz.AskiyaAl(Simdi);
                    break;
                case CihazDurumu.GeriAlindi:
                    cihaz.Aktiflestir(Simdi);
                    cihaz.GeriAl(Simdi);
                    break;
            }

            baglam.Add(cihaz);
        }

        await baglam.SaveChangesAsync();
        return (dize, tenantId, lisans);
    }

    private static async Task<string?> KodAsync(string dize, Guid tenantId, Guid cihazId)
    {
        await using var baglam = PostgreSqlKonteyneri.LicensingBaglamiOlustur(dize);
        var sonuc = await new LisansDenetimi(baglam).ErisimKontrolAsync(tenantId, cihazId);
        return sonuc.Acik ? "ACIK" : sonuc.RetKodu;
    }

    private static async Task<Guid> CihazIdAsync(string dize)
    {
        await using var baglam = PostgreSqlKonteyneri.LicensingBaglamiOlustur(dize);
        return await baglam.Set<Cihaz>().Select(c => c.Id).SingleAsync();
    }

    public static IEnumerable<object?[]> Matris()
    {
        yield return new object?[] { LisansDurumu.Aktif, CihazDurumu.Aktif, "ACIK" };
        yield return new object?[] { LisansDurumu.Askida, CihazDurumu.Aktif, "LIC_SUSPENDED" };
        yield return new object?[] { LisansDurumu.Askida, CihazDurumu.Askida, "LIC_SUSPENDED" };
        yield return new object?[] { LisansDurumu.GeriAlindi, CihazDurumu.Aktif, "LIC_EXPIRED" };
        yield return new object?[] { LisansDurumu.Beklemede, CihazDurumu.Aktif, "LIC_EXPIRED" };
        yield return new object?[] { LisansDurumu.Aktif, CihazDurumu.Kayitli, "DEV_REVOKED" };
        yield return new object?[] { LisansDurumu.Aktif, CihazDurumu.Askida, "DEV_REVOKED" };
        yield return new object?[] { LisansDurumu.Aktif, CihazDurumu.GeriAlindi, "DEV_REVOKED" };
        yield return new object?[] { LisansDurumu.Aktif, null, "DEV_REVOKED" };
    }

    [Theory]
    [MemberData(nameof(Matris))]
    public async Task Matris_DurumlaraGoreKarar(LisansDurumu lisans, CihazDurumu? cihaz, string beklenen)
    {
        var (dize, tenantId, _) = await KurAsync(lisans, cihaz);
        var cihazId = cihaz is null ? Guid.CreateVersion7() : await CihazIdAsync(dize);

        Assert.Equal(beklenen, await KodAsync(dize, tenantId, cihazId));
    }

    [Fact]
    public async Task LisansYoksa_KodYokDoner()
    {
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        await using var baglam = PostgreSqlKonteyneri.LicensingBaglamiOlustur(dize);
        await baglam.Database.MigrateAsync();

        Assert.Equal("LIC_YOK", await KodAsync(dize, Guid.CreateVersion7(), Guid.CreateVersion7()));
    }

    [Fact]
    public async Task BaskaTenantinLisansVeCihaziGorunmez()
    {
        var (dize, tenantId, _) = await KurAsync(LisansDurumu.Aktif, CihazDurumu.Aktif);
        var cihazId = await CihazIdAsync(dize);
        var yabanci = Guid.CreateVersion7();

        // Yabanci tenant: lisans bulunamaz -> LIC_YOK (sizinti yok).
        Assert.Equal("LIC_YOK", await KodAsync(dize, yabanci, cihazId));
        // Gercek tenant, ama cihaz baska lisansa ait gibi gorunmesin diye id
        // dogru — lisans tek oldugundan zaten ayni tenant'ta kaldi.
        Assert.Equal("ACIK", await KodAsync(dize, tenantId, cihazId));
    }

    [Fact]
    public async Task EskiGeriAlinmisArtiYeniAktifLisans_CihazKendiLisansinaKararVerir()
    {
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        var tenantId = Guid.CreateVersion7();
        await using (var baglam = PostgreSqlKonteyneri.LicensingBaglamiOlustur(dize))
        {
            await baglam.Database.MigrateAsync();
            var eskiAbonelik = Abonelik.Baslat(tenantId, 14, 30, 7, 3, Simdi);
            var eskiLisans = Lisans.Olustur(eskiAbonelik, Simdi);
            eskiLisans.Aktiflestir(Simdi);
            var eskiCihaz = Cihaz.Kaydet(eskiLisans, "eski", Simdi);
            eskiCihaz.Aktiflestir(Simdi);
            eskiLisans.GeriAl(Simdi);
            eskiCihaz.GeriAl(Simdi);
            var yeniAbonelik = Abonelik.Baslat(tenantId, 14, 30, 7, 3, Simdi);
            var yeniLisans = Lisans.Olustur(yeniAbonelik, Simdi);
            yeniLisans.Aktiflestir(Simdi);
            var yeniCihaz = Cihaz.Kaydet(yeniLisans, "yeni", Simdi);
            yeniCihaz.Aktiflestir(Simdi);
            baglam.AddRange(eskiAbonelik, eskiLisans, eskiCihaz, yeniAbonelik, yeniLisans, yeniCihaz);
            await baglam.SaveChangesAsync();
        }

        var eskiCihazId = await baglamCihazIdAsync(dize, "eski");
        var yeniCihazId = await baglamCihazIdAsync(dize, "yeni");
        Assert.Equal("ACIK", await KodAsync(dize, tenantId, yeniCihazId));
        Assert.Equal("LIC_EXPIRED", await KodAsync(dize, tenantId, eskiCihazId));
    }

    private static async Task<Guid> baglamCihazIdAsync(string dize, string ad)
    {
        await using var baglam = PostgreSqlKonteyneri.LicensingBaglamiOlustur(dize);
        return await baglam.Set<Cihaz>().Where(c => c.Ad == ad).Select(c => c.Id).SingleAsync();
    }
}
