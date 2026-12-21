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
            () => abonelik.OdemeIleYenile(Guid.CreateVersion7(), Simdi.AddDays(60), Simdi),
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

    [Fact]
    public void OdemeIleYenile_AktifKesintisizUzar_BitisMevcuttanDevam()
    {
        // TBP-171 SUB-T10 kabul kriteri: 31 Ocak bitis + 29 Ocak'ta Subat
        // odemesi -> kesintisiz Aktif, yeni bitis 28 Subat.
        var abonelik = YeniAbonelik();
        var ocakSonu = new DateTimeOffset(2027, 1, 31, 0, 0, 0, TimeSpan.Zero);
        var subatSonu = new DateTimeOffset(2027, 2, 28, 0, 0, 0, TimeSpan.Zero);
        abonelik.OdemeIleAktiflestir(Guid.CreateVersion7(), ocakSonu, Simdi);

        abonelik.OdemeIleYenile(
            Guid.CreateVersion7(), subatSonu, new DateTimeOffset(2027, 1, 29, 0, 0, 0, TimeSpan.Zero));

        Assert.Equal(AbonelikDurumu.Aktif, abonelik.Durum);
        Assert.Equal(subatSonu, abonelik.DonemBitisZamani);
    }

    [Fact]
    public void OdemeIleYenile_TekrarVeEskiBildirim_BitisiDegistirmez()
    {
        var abonelik = YeniAbonelik();
        var ilkNiyet = Guid.CreateVersion7();
        abonelik.OdemeIleAktiflestir(ilkNiyet, Simdi.AddDays(30), Simdi);
        var yenilemeNiyeti = Guid.CreateVersion7();
        abonelik.OdemeIleYenile(yenilemeNiyeti, Simdi.AddDays(60), Simdi.AddDays(25));
        var guncelleme = abonelik.GuncellemeZamani;

        // Ayni niyet bildiriminin tekrari -> no-op. Izole kanit icin daha ileri
        // bitis tasinir: dedup kolu olmasa bu cagri bitisi uzatirdi; monotonik
        // guard'a degil niyet dedup'ina takildigi boylece ayristirilir.
        abonelik.OdemeIleYenile(yenilemeNiyeti, Simdi.AddDays(90), Simdi.AddDays(26));
        // Ilk niyetin geciken bildirimi tekrar ulasti -> no-op.
        abonelik.OdemeIleYenile(ilkNiyet, Simdi.AddDays(30), Simdi.AddDays(26));
        // Farkli niyet ama eski veya esit bitis tasiyan bildirim -> no-op.
        abonelik.OdemeIleYenile(Guid.CreateVersion7(), Simdi.AddDays(45), Simdi.AddDays(26));
        abonelik.OdemeIleYenile(Guid.CreateVersion7(), Simdi.AddDays(60), Simdi.AddDays(26));

        Assert.Equal(AbonelikDurumu.Aktif, abonelik.Durum);
        Assert.Equal(Simdi.AddDays(60), abonelik.DonemBitisZamani);
        Assert.Equal(yenilemeNiyeti, abonelik.SonOdemeNiyetiId);
        Assert.Equal(guncelleme, abonelik.GuncellemeZamani);
    }

    [Fact]
    public void OdemeIleYenile_ArdisikYenilemeler_BitisIleriyeUzar()
    {
        var abonelik = YeniAbonelik();
        abonelik.OdemeIleAktiflestir(Guid.CreateVersion7(), Simdi.AddDays(30), Simdi);

        abonelik.OdemeIleYenile(Guid.CreateVersion7(), Simdi.AddDays(60), Simdi);
        abonelik.OdemeIleYenile(Guid.CreateVersion7(), Simdi.AddDays(90), Simdi);

        Assert.Equal(Simdi.AddDays(90), abonelik.DonemBitisZamani);
    }

    [Theory]
    [InlineData("Trial")]
    [InlineData("Grace")]
    [InlineData("Askida")]
    [InlineData("Iptal")]
    [InlineData("SuresiDoldu")]
    public void OdemeIleYenile_AktifOlmayanDurum_Reddeder(string durum)
    {
        var abonelik = YeniAbonelik();
        switch (durum)
        {
            case "Grace":
                abonelik.OdemeIleAktiflestir(Guid.CreateVersion7(), Simdi.AddDays(30), Simdi);
                abonelik.GraceBaslat(Simdi.AddDays(30));
                break;
            case "Askida":
                abonelik.AskiyaAl(Simdi);
                break;
            case "Iptal":
                abonelik.IptalEt(Simdi);
                break;
            case "SuresiDoldu":
                abonelik.SuresiDoldur(Simdi);
                break;
        }

        var hata = Assert.Throws<InvalidOperationException>(
            () => abonelik.OdemeIleYenile(Guid.CreateVersion7(), Simdi.AddDays(60), Simdi));
        Assert.Contains(Abonelik.HataKoduGecisGecersiz, hata.Message);
    }

    [Fact]
    public void OdemeIleYenile_DonemBitisOlmayanAktifKayit_FailClosed()
    {
        // Veri butunlugu ihlali senaryosu: Aktif ama DonemBitisZamani bos
        // (Trial'dan operator askisi/iadesi ile uretilebilen bozuk durum).
        // Sessiz no-op yerine kararli SUB_DONEM_BITIS_YOK. Public API ile
        // SonOdemeNiyetiId dolu + bitis bos durumu uretilemediginden dedup
        // oncelik sirasi burada kanitlanamaz; ihlalin her cagrida gorunur
        // kaldigi dogrulanir.
        var abonelik = YeniAbonelik();
        abonelik.AskiyaAl(Simdi);
        abonelik.AskidanIade(Simdi.AddDays(1));
        Assert.Equal(AbonelikDurumu.Aktif, abonelik.Durum);
        Assert.Null(abonelik.DonemBitisZamani);

        var niyet = Guid.CreateVersion7();
        var hata = Assert.Throws<InvalidOperationException>(
            () => abonelik.OdemeIleYenile(niyet, Simdi.AddDays(60), Simdi.AddDays(2)));
        Assert.Contains(Abonelik.HataKoduDonemBitisYok, hata.Message);

        // Ayni niyetin tekrari da no-op'a donmez — ihlal her seferinde gorunur.
        var tekrar = Assert.Throws<InvalidOperationException>(
            () => abonelik.OdemeIleYenile(niyet, Simdi.AddDays(60), Simdi.AddDays(3)));
        Assert.Contains(Abonelik.HataKoduDonemBitisYok, tekrar.Message);
        Assert.Equal(AbonelikDurumu.Aktif, abonelik.Durum);
        Assert.Null(abonelik.DonemBitisZamani);
    }

    [Fact]
    public void OdemeIleAktiflestir_AktifAbonelik_ReddederYenilemeKolunaAit()
    {
        // Regresyon: grafikteki Aktif->Aktif self-loop yalniz SUB-T10
        // OdemeIleYenile'nindir. Bu kol Aktif'ten cagrilirsa dedup ve monotonik
        // bitis korumalari bypass edilirdi — kaynak durum acikca reddedilir.
        var abonelik = YeniAbonelik();
        var niyet = Guid.CreateVersion7();
        abonelik.OdemeIleAktiflestir(niyet, Simdi.AddDays(30), Simdi);

        var hata = Assert.Throws<InvalidOperationException>(
            () => abonelik.OdemeIleAktiflestir(Guid.CreateVersion7(), Simdi.AddDays(10), Simdi));
        Assert.Contains(Abonelik.HataKoduGecisGecersiz, hata.Message);
        Assert.Equal(AbonelikDurumu.Aktif, abonelik.Durum);
        Assert.Equal(Simdi.AddDays(30), abonelik.DonemBitisZamani);
        Assert.Equal(niyet, abonelik.SonOdemeNiyetiId);
    }

    [Fact]
    public void OdemeIleYenile_BosNiyetId_Reddeder() =>
        Assert.Throws<ArgumentException>(
            () => YeniAbonelik().OdemeIleYenile(Guid.Empty, Simdi.AddDays(60), Simdi));
}
