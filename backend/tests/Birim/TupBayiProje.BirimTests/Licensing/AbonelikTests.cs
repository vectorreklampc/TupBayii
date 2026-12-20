using TupBayiProje.Moduller.Licensing.Domain;
using Xunit;

namespace TupBayiProje.BirimTests.Licensing;

// TBP-166 SM-SUB-001: abonelik makinesi yalniz tanimli gecisleri uygular;
// tanimlanmamis gecis state degistirmeden kararli SUB_GECIS_GECERSIZ hatasi uretir.
public sealed class AbonelikTests
{
    private static readonly DateTimeOffset Simdi = new(2026, 12, 21, 10, 0, 0, TimeSpan.Zero);

    private static Abonelik YeniAbonelik() => Abonelik.Baslat(
        Guid.CreateVersion7(), trialSuresiGun: 14, donemSuresiGun: 30, graceSuresiGun: 7, cihazLimiti: 3, Simdi);

    [Fact]
    public void Baslat_YeniAbonelik_TrialBaslarVePlanSnapshotTasir()
    {
        var abonelik = YeniAbonelik();

        Assert.Equal(7, abonelik.Id.Version);
        Assert.Equal(AbonelikDurumu.Trial, abonelik.Durum);
        Assert.Equal(Simdi.AddDays(14), abonelik.TrialBitisZamani);
        Assert.Null(abonelik.DonemBitisZamani);
        Assert.Null(abonelik.GraceBitisZamani);
        Assert.Equal(3, abonelik.CihazLimiti);
    }

    [Theory]
    [InlineData(-1, 30, 7, 3)]
    [InlineData(14, 0, 7, 3)]
    [InlineData(14, 30, -1, 3)]
    [InlineData(14, 30, 7, 0)]
    public void Baslat_GecersizPlanParametresi_Reddeder(int trial, int donem, int grace, int limit) =>
        Assert.Throws<ArgumentOutOfRangeException>(
            () => Abonelik.Baslat(Guid.CreateVersion7(), trial, donem, grace, limit, Simdi));

    [Fact]
    public void OdemeIleAktiflestir_Trial_AktifeGecerVeDonemBaslar()
    {
        var abonelik = YeniAbonelik();
        var donemBitis = Simdi.AddDays(30);

        abonelik.OdemeIleAktiflestir(Guid.CreateVersion7(), donemBitis, Simdi);

        Assert.Equal(AbonelikDurumu.Aktif, abonelik.Durum);
        Assert.Equal(donemBitis, abonelik.DonemBitisZamani);
    }

    [Fact]
    public void GraceBaslat_Aktif_GraceAcarVeGraceBitisiniPlanlaHesaplar()
    {
        var abonelik = YeniAbonelik();
        abonelik.OdemeIleAktiflestir(Guid.CreateVersion7(), Simdi.AddDays(30), Simdi);

        abonelik.GraceBaslat(Simdi.AddDays(30));

        Assert.Equal(AbonelikDurumu.Grace, abonelik.Durum);
        Assert.Equal(Simdi.AddDays(37), abonelik.GraceBitisZamani);
    }

    [Fact]
    public void GecisDongusu_GraceOdemeVeAskida_SozlesmeGrafiginiIzler()
    {
        var abonelik = YeniAbonelik();
        abonelik.OdemeIleAktiflestir(Guid.CreateVersion7(), Simdi.AddDays(30), Simdi);
        abonelik.GraceBaslat(Simdi.AddDays(30));

        // SUB-T04: grace'de dogrulanmis odeme geri aktiflestirir.
        abonelik.OdemeIleAktiflestir(Guid.CreateVersion7(), Simdi.AddDays(60), Simdi.AddDays(31));
        Assert.Equal(AbonelikDurumu.Aktif, abonelik.Durum);

        // SUB-T06 -> SUB-T07: operator askisi ve iade.
        abonelik.AskiyaAl(Simdi.AddDays(32));
        abonelik.AskidanIade(Simdi.AddDays(33));
        Assert.Equal(AbonelikDurumu.Aktif, abonelik.Durum);
    }

    [Theory]
    [InlineData(AbonelikDurumu.Iptal)]
    [InlineData(AbonelikDurumu.SuresiDoldu)]
    public void TerminaldenCikis_TanimliDegil_GecersizHataUretir(AbonelikDurumu terminal)
    {
        var abonelik = YeniAbonelik();
        if (terminal == AbonelikDurumu.Iptal)
        {
            abonelik.IptalEt(Simdi);
        }
        else
        {
            abonelik.SuresiDoldur(Simdi);
        }

        foreach (var gecis in new Action[]
        {
            () => abonelik.OdemeIleAktiflestir(Guid.CreateVersion7(), Simdi.AddDays(30), Simdi),
            () => abonelik.GraceBaslat(Simdi),
            () => abonelik.AskiyaAl(Simdi),
            () => abonelik.AskidanIade(Simdi),
            () => abonelik.SuresiDoldur(Simdi),
        })
        {
            var hata = Assert.Throws<InvalidOperationException>(gecis);
            Assert.Contains(Abonelik.HataKoduGecisGecersiz, hata.Message);
        }

        Assert.Equal(terminal, abonelik.Durum);
    }

    [Theory]
    [InlineData("AskiyaAl")]
    [InlineData("GraceBaslat")]
    [InlineData("AskidanIade")]
    public void GecersizGecis_Trial_TanimliOlmayanDallariReddeder(string metot)
    {
        var abonelik = YeniAbonelik();
        // Trial -> Grace ve Trial -> AskidanIade tanimli degildir; Trial -> Askida tanimlidir.
        var gecis = metot switch
        {
            "AskiyaAl" => null, // tanimli — asagida dogrulanir
            "GraceBaslat" => (Action)(() => abonelik.GraceBaslat(Simdi)),
            _ => (Action)(() => abonelik.AskidanIade(Simdi)),
        };

        if (gecis is null)
        {
            abonelik.AskiyaAl(Simdi);
            Assert.Equal(AbonelikDurumu.Askida, abonelik.Durum);
            return;
        }

        var hata = Assert.Throws<InvalidOperationException>(gecis);
        Assert.Contains(Abonelik.HataKoduGecisGecersiz, hata.Message);
        Assert.Equal(AbonelikDurumu.Trial, abonelik.Durum);
    }
}
