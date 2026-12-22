using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;
using TupBayiProje.Moduller.Billing.Altyapi;
using TupBayiProje.Moduller.Billing.Domain;
using TupBayiProje.Moduller.Billing.Sozlesmeler;
using Xunit;

namespace TupBayiProje.EntegrasyonTests;

// TBP-169 / sozlesme §5: webhook inbox — providerOlayId dedup, append-only
// kayit, tek transaction'da state uygulamasi, yetim/sira/karantina dallari
// gercek PostgreSQL'de dogrulanir. Fake adapter internal seam'ler uzerinden
// sonuc mint eder (test dostlugu); WebhookDogrulaAsync'in kriptografisi
// adapter ticket'inin kapsamidir.
[Collection(PostgreSqlKoleksiyonu.Ad)]
public sealed class OdemeSaglayiciOlayAlimiTests
{
    private readonly PostgreSqlKonteyneri postgreSql;

    public OdemeSaglayiciOlayAlimiTests(PostgreSqlKonteyneri postgreSql) =>
        this.postgreSql = postgreSql;

    private static readonly DateTimeOffset Simdi = new(2026, 12, 22, 10, 0, 0, TimeSpan.Zero);

    private static readonly IReadOnlyDictionary<string, string> Basliklar =
        new Dictionary<string, string> { ["x-saglayici-imza"] = "sig" };

    // Alim zamani test Simdi'sinden sonradir — deneme kapanisi
    // ck_odeme_denemesi_sonuc (sonuc_zamani >= baslangic_zamani) saglar.
    private sealed class SabitZaman(DateTimeOffset deger) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => deger;
    }

    private sealed class SahteSaglayici(SaglayiciOlayDogrulamaSonucu sonuc) : IOdemeSaglayicisi
    {
        public Task<SaglayiciOlayDogrulamaSonucu> WebhookDogrulaAsync(
            SaglayiciOlayZarfi zarf, CancellationToken iptal = default) =>
            Task.FromResult(sonuc);

        public Task<SaglayiciDenemeSonucu> DenemeBaslatAsync(
            OdemeDenemeIstegi istek, CancellationToken iptal = default) =>
            throw new NotSupportedException();

        public Task<SaglayiciKomutSonucu> DenemeIptalAsync(
            string saglayiciDenemeId, CancellationToken iptal = default) =>
            throw new NotSupportedException();

        public Task<SaglayiciKomutSonucu> IadeBaslatAsync(
            OdemeIadeIstegi istek, CancellationToken iptal = default) =>
            throw new NotSupportedException();
    }

    private static DogrulanmisSaglayiciOlayVerisi Veri(
        Guid? niyetId,
        string olayId = "evt-1",
        string olayTipi = "payment.succeeded",
        OdemeOlaySonucu sonuc = OdemeOlaySonucu.Basari,
        string? saglayiciDenemeId = null,
        DateTimeOffset? olayZamani = null) =>
        new(niyetId, olayId, olayTipi, olayZamani ?? Simdi, sonuc, saglayiciDenemeId);

    private async Task<BillingMasterVeritabaniBaglami> BaglamKurAsync()
    {
        var baglantiDizesi = await postgreSql.BosVeritabaniOlusturAsync();
        var baglam = PostgreSqlKonteyneri.BillingBaglamiOlustur(baglantiDizesi);
        await baglam.Database.MigrateAsync();
        return baglam;
    }

    private static OdemeNiyeti IslemedekiNiyet(string idempotencyKey = "k-1")
    {
        var niyet = OdemeNiyeti.Baslat(
            Guid.CreateVersion7(), 100m, "TRY", idempotencyKey, Simdi);
        niyet.DenemeyeGonder(Simdi);
        return niyet;
    }

    private static async Task<OdemeOlayAlimSonucu> AlAsync(
        BillingMasterVeritabaniBaglami baglam, SaglayiciOlayDogrulamaSonucu sonuc)
    {
        var alim = new OdemeSaglayiciOlayAlimi(
            baglam, new SahteSaglayici(sonuc), new SabitZaman(Simdi.AddMinutes(1)));
        return await alim.OlayAlAsync(new byte[] { 1, 2, 3 }, Basliklar);
    }

    // Eszamanlik testleri icin: her yarisci kendi DbContext'ini acar ve
    // paylasilan dedup bariyerini yakalar.
    private static async Task<OdemeOlayAlimSonucu> AlAsync(
        string baglantiDizesi, IOdemeSaglayicisi saglayici, DedupOkumaBariyeri bariyer,
        CancellationToken iptal)
    {
        await using var baglam = new BillingMasterVeritabaniBaglami(
            new DbContextOptionsBuilder<BillingMasterVeritabaniBaglami>()
                .UseNpgsql(baglantiDizesi)
                .AddInterceptors(bariyer)
                .Options);
        var alim = new OdemeSaglayiciOlayAlimi(baglam, saglayici, new SabitZaman(Simdi.AddMinutes(1)));
        return await alim.OlayAlAsync(new byte[] { 1, 2, 3 }, Basliklar, iptal);
    }

    // §5.4 yarisini deterministik kuran esitleme + gozlemci:
    // - Rendezvous ReaderExecuted'da: alimin dedup SELECT'i saglayici_olay_id
    //   kosulu tasir; ilk iki okuma veritabaninda CALISTIKTAN sonra kapi
    //   acilir — her iki tx rakibin insert'inden once okur, kaybedenin
    //   insert'i kazananin commit'ini bekleyip 23505 alir. IkinciGecis ve
    //   retry dedup okumalari da ayni filtreye girer ama sayi >2'de
    //   bekletilmez.
    // - Filtre LinqQuery + SELECT ile sinirli: SaveChanges batch'i de reader
    //   uzerinden yurur (INSERT saglayici_olay_id tasir) — CommandSource
    //   olmadan sayac yanlis pozitif uretir.
    // - DedupOkumaSayisi >= 3: kaybedenin ikinci-gecis/retry dedup okumasinin
    //   kaniti — seri calismada 2'de kalir, yalanci yesil olmaz.
    // - BenzersizIhlalSayisi: 23505 SaveChanges batch hatasi olarak yukselir
    //   (DbUpdateException icinde) — komut-hook'lari bu yolu yakalamaz,
    //   SaveChangesFailed kanali izlenir.
    private sealed class DedupOkumaBariyeri : DbCommandInterceptor, ISaveChangesInterceptor, IDbTransactionInterceptor
    {
        private readonly TaskCompletionSource dedupKapi =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource niyetKapi =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int dedupOkumaSayisi;
        private int niyetOkumaSayisi;
        private int sonIslenenOkumaSayisi;
        private int benzersizIhlalSayisi;
        private int concurrenciaSayisi;

        public int DedupOkumaSayisi => dedupOkumaSayisi;

        public int NiyetOkumaSayisi => niyetOkumaSayisi;

        public int SonIslenenOkumaSayisi => sonIslenenOkumaSayisi;

        public int BenzersizIhlalSayisi => benzersizIhlalSayisi;

        public int ConcurrenciaSayisi => concurrenciaSayisi;

        // Ikinci rendezvous: dedup kapisi tek basina yaris garantilemez —
        // kapi acildiktan sonra ilk tx rakip okumadan once commit edip
        // xmin'i uretmeyebilirdi. Niyet okumasinda da esitlenince her iki
        // tx ayni stale state'le yazmaya kosar; kaybeden xmin alip
        // deterministik retry okur.
        private static bool DedupSorgusuMu(DbCommand command, CommandEventData eventData) =>
            LinqSelectMi(command, eventData)
            && command.CommandText.Contains("saglayici_olay_id");

        // Resolve okumasi SingleAsync'tir (LIMIT 2); beyan AnyAsync
        // (EXISTS) da odeme_niyeti okur — ikisi karistirilip yanlis
        // rendezvous kurulmasin diye LIMIT ile ayiklanir.
        private static bool NiyetSorgusuMu(DbCommand command, CommandEventData eventData) =>
            LinqSelectMi(command, eventData)
            && command.CommandText.Contains("odeme_niyeti")
            && command.CommandText.Contains("LIMIT");

        // sonIslenen MaxAsync her UygulaVeyaKarantinala girisinde calisir —
        // uygulanan VE karantinaya dusen olay ayni okumayi yapar; IkinciGecis
        // (unique ihlali yolu) ise bu sorguya hic ulasmaz. Sayac bu yuzden
        // kaybedenin retry'ini dal-seciminden bagimsiz ayirt eder.
        private static bool SonIslenenSorgusuMu(DbCommand command, CommandEventData eventData) =>
            LinqSelectMi(command, eventData)
            && command.CommandText.Contains("odeme_saglayici_olayi")
            && command.CommandText.Contains("max(", StringComparison.OrdinalIgnoreCase)
            && command.CommandText.Contains("odeme_niyeti_id");

        private static bool LinqSelectMi(DbCommand command, CommandEventData eventData) =>
            eventData.CommandSource == CommandSource.LinqQuery
            && command.CommandText.StartsWith("SELECT", StringComparison.Ordinal);

        public override async ValueTask<DbDataReader> ReaderExecutedAsync(
            DbCommand command,
            CommandExecutedEventData eventData,
            DbDataReader result,
            CancellationToken cancellationToken = default)
        {
            if (DedupSorgusuMu(command, eventData)
                && Interlocked.Increment(ref dedupOkumaSayisi) <= 2)
            {
                if (dedupOkumaSayisi == 2)
                {
                    dedupKapi.TrySetResult();
                }
                await dedupKapi.Task.WaitAsync(cancellationToken);
            }
            else if (SonIslenenSorgusuMu(command, eventData))
            {
                Interlocked.Increment(ref sonIslenenOkumaSayisi);
            }
            else if (NiyetSorgusuMu(command, eventData)
                && Interlocked.Increment(ref niyetOkumaSayisi) <= 2)
            {
                if (niyetOkumaSayisi == 2)
                {
                    niyetKapi.TrySetResult();
                }
                await niyetKapi.Task.WaitAsync(cancellationToken);
            }
            return result;
        }

        // 23505 komut veya SaveChanges katmaninda sarilmis gelebilir —
        // her iki hook da sayilir (idempotent: >=1 assert'i etkilenmez).
        public string SonHataTipi = "";
        private void BenzersizIhlalMiSay(Exception hata)
        {
            SonHataTipi += hata.GetType().Name + "|";
            for (var e = hata; e is not null; e = e.InnerException)
            {
                if (e is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
                {
                    Interlocked.Increment(ref benzersizIhlalSayisi);
                    return;
                }
            }
            // Uretim ConcurrenciaIhlaliMi'nin gozettigi iki sinyal:
            // EF xmin kaybettiricisi veya serialization-failure (40001).
            if (hata is DbUpdateConcurrencyException
                || hata is PostgresException { SqlState: PostgresErrorCodes.SerializationFailure })
            {
                Interlocked.Increment(ref concurrenciaSayisi);
            }
        }

        public override void CommandFailed(DbCommand command, CommandErrorEventData eventData) =>
            BenzersizIhlalMiSay(eventData.Exception);

        public override Task CommandFailedAsync(
            DbCommand command,
            CommandErrorEventData eventData,
            CancellationToken cancellationToken = default)
        {
            BenzersizIhlalMiSay(eventData.Exception);
            return Task.CompletedTask;
        }

        public void SaveChangesFailed(DbContextErrorEventData eventData) =>
            BenzersizIhlalMiSay(eventData.Exception);

        public Task SaveChangesFailedAsync(
            DbContextErrorEventData eventData, CancellationToken cancellationToken = default)
        {
            BenzersizIhlalMiSay(eventData.Exception);
            return Task.CompletedTask;
        }

        public InterceptionResult<int> SavingChanges(
            DbContextEventData eventData, InterceptionResult<int> result) => result;

        public ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default) =>
            new(result);

        // Commit hatasi (orn. serialization-failure) komut/SaveChanges
        // kanalina dusmez — transaction hook'undan da sayilir.
        public void TransactionFailed(DbTransaction transaction, TransactionErrorEventData eventData) =>
            BenzersizIhlalMiSay(eventData.Exception);

        public Task TransactionFailedAsync(
            DbTransaction transaction, TransactionErrorEventData eventData, CancellationToken ct = default)
        {
            BenzersizIhlalMiSay(eventData.Exception);
            return Task.CompletedTask;
        }

        public int SavedChanges(SaveChangesCompletedEventData eventData, int result) => result;

        public ValueTask<int> SavedChangesAsync(
            SaveChangesCompletedEventData eventData,
            int result,
            CancellationToken cancellationToken = default) =>
            new(result);
    }

    [Fact]
    public async Task DogrulanmisOlay_NiyetBasariliOlurVeArtefaktTuketilir()
    {
        await using var baglam = await BaglamKurAsync();
        var niyet = IslemedekiNiyet();
        var deneme = OdemeDenemesi.Baslat(niyet.Id, "prov-dnm-1", Simdi);
        baglam.OdemeNiyetleri.Add(niyet);
        baglam.OdemeDenemeleri.Add(deneme);
        await baglam.SaveChangesAsync();

        var sonuc = await AlAsync(baglam, new SaglayiciOlayDogrulamaSonucu.Dogrulanmis(
            Veri(niyet.Id, saglayiciDenemeId: "prov-dnm-1")));

        Assert.Equal(OdemeOlayAlimDurumu.Islendi, sonuc.Durum);
        Assert.NotNull(sonuc.OlayId);

        var yuklenenNiyet = await baglam.OdemeNiyetleri.AsNoTracking().SingleAsync(n => n.Id == niyet.Id);
        Assert.Equal(OdemeNiyetiDurumu.Basarili, yuklenenNiyet.Durum);
        var olay = await baglam.OdemeSaglayiciOlaylari.AsNoTracking().SingleAsync(o => o.Id == sonuc.OlayId);
        Assert.Equal(OdemeOlayIslemeDurumu.Islendi, olay.IslemeDurumu);
        Assert.Equal(niyet.Id, olay.OdemeNiyetiId);
        var yuklenenDeneme = await baglam.OdemeDenemeleri.AsNoTracking().SingleAsync(d => d.Id == deneme.Id);
        Assert.True(yuklenenDeneme.SonuclandiMi);
    }

    [Fact]
    public async Task AyniOlayId_Tekrar_IdempotentEtkisiz()
    {
        await using var baglam = await BaglamKurAsync();
        var niyet = IslemedekiNiyet();
        baglam.OdemeNiyetleri.Add(niyet);
        await baglam.SaveChangesAsync();
        var sonuc = new SaglayiciOlayDogrulamaSonucu.Dogrulanmis(Veri(niyet.Id));
        Assert.Equal(OdemeOlayAlimDurumu.Islendi, (await AlAsync(baglam, sonuc)).Durum);

        var tekrar = await AlAsync(baglam, sonuc);

        Assert.Equal(OdemeOlayAlimDurumu.Tekrar, tekrar.Durum);
        Assert.Equal(1, await baglam.OdemeSaglayiciOlaylari.CountAsync());
        Assert.Equal(OdemeNiyetiDurumu.Basarili,
            (await baglam.OdemeNiyetleri.AsNoTracking().SingleAsync(n => n.Id == niyet.Id)).Durum);
    }

    [Fact]
    public async Task EszamanliAyniOlay_TamBiriIslendiDigeriTekrar()
    {
        // §5.4 atomik dedup claim: iki tx ayni saglayici_olay_id ile yarissa
        // bile sonuc deterministik — kazanan Islendi, kaybeden IkinciGecis
        // (23505) veya retry (xmin) yolundan Tekrar; tek artefakt, tek state
        // etkisi. Bariyer iki dedup okumasini da rakip insert'ten once tutar.
        var baglantiDizesi = await postgreSql.BosVeritabaniOlusturAsync();
        var niyet = IslemedekiNiyet();
        await using (var kurulum = PostgreSqlKonteyneri.BillingBaglamiOlustur(baglantiDizesi))
        {
            await kurulum.Database.MigrateAsync();
            kurulum.OdemeNiyetleri.Add(niyet);
            await kurulum.SaveChangesAsync();
        }

        using var iptal = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var bariyer = new DedupOkumaBariyeri();
        var sonuc = new SaglayiciOlayDogrulamaSonucu.Dogrulanmis(Veri(niyet.Id));
        var sonuclar = await Task.WhenAll(
            AlAsync(baglantiDizesi, new SahteSaglayici(sonuc), bariyer, iptal.Token),
            AlAsync(baglantiDizesi, new SahteSaglayici(sonuc), bariyer, iptal.Token));

        var islendi = Assert.Single(sonuclar, s => s.Durum == OdemeOlayAlimDurumu.Islendi);
        var tekrar = Assert.Single(sonuclar, s => s.Durum == OdemeOlayAlimDurumu.Tekrar);
        Assert.Equal(islendi.OlayId, tekrar.OlayId);
        // Kaybeden ikinci-gecis dedup okumasini yapti — yaris yolu gozlendi.
        Assert.True(bariyer.DedupOkumaSayisi >= 3);

        await using var okuma = PostgreSqlKonteyneri.BillingBaglamiOlustur(baglantiDizesi);
        var olay = await okuma.OdemeSaglayiciOlaylari.SingleAsync();
        Assert.Equal(OdemeOlayIslemeDurumu.Islendi, olay.IslemeDurumu);
        Assert.Equal(OdemeNiyetiDurumu.Basarili,
            (await okuma.OdemeNiyetleri.SingleAsync(n => n.Id == niyet.Id)).Durum);
    }

    [Fact]
    public async Task EszamanliFarkliIcerik_TamBiriIslendiDigeriUyumsuz()
    {
        // Ayni olay id ile iki farkli beyan yarissa kaybeden hicbir yoldan
        // Tekrar sayilamaz — IkinciGecis commit olmus kaydi gorur ve
        // dedup-binding uyusmazligi dondurur. Iki taraf FARKLI niyetlere
        // isaret eder: paylasilan niyet-satiri guncellemesi olmadigindan
        // kaybedenin insert'i deterministik 23505 alir (ayni niyette 23505
        // veya xmin olabilirdi); BenzersizIhlalSayisi bunu sayar.
        var baglantiDizesi = await postgreSql.BosVeritabaniOlusturAsync();
        var niyetA = IslemedekiNiyet("k-a");
        var niyetB = IslemedekiNiyet("k-b");
        await using (var kurulum = PostgreSqlKonteyneri.BillingBaglamiOlustur(baglantiDizesi))
        {
            await kurulum.Database.MigrateAsync();
            kurulum.OdemeNiyetleri.AddRange(niyetA, niyetB);
            await kurulum.SaveChangesAsync();
        }

        using var iptal = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var bariyer = new DedupOkumaBariyeri();
        var sonuclar = await Task.WhenAll(
            AlAsync(baglantiDizesi, new SahteSaglayici(
                new SaglayiciOlayDogrulamaSonucu.Dogrulanmis(Veri(niyetA.Id))), bariyer, iptal.Token),
            AlAsync(baglantiDizesi, new SahteSaglayici(
                new SaglayiciOlayDogrulamaSonucu.Dogrulanmis(Veri(niyetB.Id))), bariyer, iptal.Token));

        Assert.Single(sonuclar, s => s.Durum == OdemeOlayAlimDurumu.Islendi);
        var uyumsuz = Assert.Single(sonuclar, s => s.Durum == OdemeOlayAlimDurumu.Ret);
        Assert.Equal("PAY_OLAY_UYUMSUZ", uyumsuz.Kod);
        Assert.Null(uyumsuz.OlayId);
        // Kaybedenin insert'i unique claim'i kaybetti — 23505 gozlendi.
        Assert.True(bariyer.BenzersizIhlalSayisi >= 1,
            $"dedup={bariyer.DedupOkumaSayisi} ihlal={bariyer.BenzersizIhlalSayisi}");

        await using var okuma = PostgreSqlKonteyneri.BillingBaglamiOlustur(baglantiDizesi);
        Assert.Equal(1, await okuma.OdemeSaglayiciOlaylari.CountAsync());
    }

    [Fact]
    public async Task EszamanliIkiFarkliOlayAyniNiyette_TekIslendiTekKarantina()
    {
        // §5.4 advisory-lock strateji kaniti: niyet satiri xmin + bounded
        // retry ile serilestirilir — iki FARKLI provider olayi ayni niyete
        // yarissa bile dogal satir korumasi tek state etkisi uretir.
        // Kazanan Islendi; kaybeden retry sonrasi ya eski (sira-disi) ya da
        // gecis-uyumsuz olay olarak Karantina'ya duser. Iki artefakt da
        // kalicidir; niyet tek terminal state'te kalir.
        var baglantiDizesi = await postgreSql.BosVeritabaniOlusturAsync();
        var niyet = IslemedekiNiyet();
        await using (var kurulum = PostgreSqlKonteyneri.BillingBaglamiOlustur(baglantiDizesi))
        {
            await kurulum.Database.MigrateAsync();
            kurulum.OdemeNiyetleri.Add(niyet);
            await kurulum.SaveChangesAsync();
        }

        using var iptal = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var bariyer = new DedupOkumaBariyeri();
        // Iki farkli olay id/icerik ayni niyete: dedup cakisir ama claim'ler
        // farkli — insert cakismasi olmaz, serilestirme xmin'ten gelir.
        var yeni = new SaglayiciOlayDogrulamaSonucu.Dogrulanmis(
            Veri(niyet.Id, olayId: "evt-yeni", olayZamani: Simdi.AddMinutes(2)));
        var eski = new SaglayiciOlayDogrulamaSonucu.Dogrulanmis(
            Veri(niyet.Id, olayId: "evt-eski", olayZamani: Simdi));
        var sonuclar = await Task.WhenAll(
            AlAsync(baglantiDizesi, new SahteSaglayici(yeni), bariyer, iptal.Token),
            AlAsync(baglantiDizesi, new SahteSaglayici(eski), bariyer, iptal.Token));

        var islendi = Assert.Single(sonuclar, s => s.Durum == OdemeOlayAlimDurumu.Islendi);
        var karantina = Assert.Single(sonuclar, s => s.Durum == OdemeOlayAlimDurumu.Karantina);
        Assert.NotEqual(islendi.OlayId, karantina.OlayId);
        // Niyet rendezvous'u iki tx'i ayni stale xmin ile yazmaya goturdu:
        // kaybedenin UPDATE'i 0 satir dondurur, EF DbUpdateConcurrencyException
        // firlatir ve ConcurrenciaIhlaliMi yakasi TAM ikinci gecis yapar.
        // Kanit yapisal: retry'lanan BirinciGecis dedup(3.) VE sonIslenen(3.)
        // okumasini tekrarlar; IkinciGecis dedup okur ama sonIslenen'e hic
        // ulasmaz — sonIslenen>=3 yolu dal-seciminden bagimsiz ayirt eder
        // (kaybeden olay sira-disi karantinada da uygulanabilirde de ayni
        // okumayi yapar). Seri calismada her sayac 2'de kalir.
        Assert.True(bariyer.DedupOkumaSayisi >= 3 && bariyer.SonIslenenOkumaSayisi >= 3,
            $"dedup={bariyer.DedupOkumaSayisi} niyet={bariyer.NiyetOkumaSayisi} sonIslenen={bariyer.SonIslenenOkumaSayisi} xmin={bariyer.ConcurrenciaSayisi} uv={bariyer.BenzersizIhlalSayisi}");

        await using var okuma = PostgreSqlKonteyneri.BillingBaglamiOlustur(baglantiDizesi);
        Assert.Equal(2, await okuma.OdemeSaglayiciOlaylari.CountAsync());
        Assert.Single(await okuma.OdemeSaglayiciOlaylari
            .Where(o => o.IslemeDurumu == OdemeOlayIslemeDurumu.Islendi).ToListAsync());
        Assert.Single(await okuma.OdemeSaglayiciOlaylari
            .Where(o => o.IslemeDurumu == OdemeOlayIslemeDurumu.SirasiBelirsiz).ToListAsync());
        Assert.Equal(OdemeNiyetiDurumu.Basarili,
            (await okuma.OdemeNiyetleri.SingleAsync(n => n.Id == niyet.Id)).Durum);
    }

    [Fact]
    public async Task AyniOlayId_FarkliIcerik_UyumsuzRetVeIkinciEtkiYok()
    {
        await using var baglam = await BaglamKurAsync();
        var niyet = IslemedekiNiyet();
        baglam.OdemeNiyetleri.Add(niyet);
        await baglam.SaveChangesAsync();
        await AlAsync(baglam, new SaglayiciOlayDogrulamaSonucu.Dogrulanmis(Veri(niyet.Id)));

        var sonuc = await AlAsync(baglam, new SaglayiciOlayDogrulamaSonucu.Dogrulanmis(
            Veri(niyet.Id, olayTipi: "payment.failed", sonuc: OdemeOlaySonucu.Basarisizlik)));

        Assert.Equal(OdemeOlayAlimDurumu.Ret, sonuc.Durum);
        Assert.Equal("PAY_OLAY_UYUMSUZ", sonuc.Kod);
        Assert.Null(sonuc.OlayId);
        Assert.Equal(1, await baglam.OdemeSaglayiciOlaylari.CountAsync());
    }

    [Fact]
    public async Task AyniOlayId_FarkliDenemeReferansi_Uyumsuz()
    {
        await using var baglam = await BaglamKurAsync();
        var niyet = IslemedekiNiyet();
        baglam.OdemeDenemeleri.Add(OdemeDenemesi.Baslat(niyet.Id, "dnm-1", Simdi));
        baglam.OdemeNiyetleri.Add(niyet);
        await baglam.SaveChangesAsync();
        await AlAsync(baglam, new SaglayiciOlayDogrulamaSonucu.Dogrulanmis(
            Veri(niyet.Id, saglayiciDenemeId: "dnm-1")));

        // Ayni icerik fakat farkli deneme referansi — dedup-binding ihlali.
        var sonuc = await AlAsync(baglam, new SaglayiciOlayDogrulamaSonucu.Dogrulanmis(
            Veri(niyet.Id, saglayiciDenemeId: "dnm-2")));

        Assert.Equal(OdemeOlayAlimDurumu.Ret, sonuc.Durum);
        Assert.Equal("PAY_OLAY_UYUMSUZ", sonuc.Kod);
        Assert.Null(sonuc.OlayId);
    }

    [Fact]
    public async Task KarantinadaDenemeSonradanCozulunce_BirebirTekrarYineTekrar()
    {
        // Dedup-binding degismez payload'a bakar: ilk alimda deneme yoktu ve
        // kayit niyetsiz karantinaya dustu; deneme sonradan yazilsa bile birebir
        // tekrar UYUMSUZ degil Tekrar dondurmelidir.
        await using var baglam = await BaglamKurAsync();
        var veri = Veri(null, saglayiciDenemeId: "dnm-gec");
        var ilkSonuc = await AlAsync(baglam, new SaglayiciOlayDogrulamaSonucu.Dogrulanmis(veri));
        Assert.Equal(OdemeOlayAlimDurumu.Karantina, ilkSonuc.Durum);

        var niyet = IslemedekiNiyet();
        baglam.OdemeNiyetleri.Add(niyet);
        baglam.OdemeDenemeleri.Add(OdemeDenemesi.Baslat(niyet.Id, "dnm-gec", Simdi));
        await baglam.SaveChangesAsync();

        var tekrar = await AlAsync(baglam, new SaglayiciOlayDogrulamaSonucu.Dogrulanmis(veri));

        Assert.Equal(OdemeOlayAlimDurumu.Tekrar, tekrar.Durum);
        Assert.Equal(ilkSonuc.OlayId, tekrar.OlayId);
        Assert.Equal(1, await baglam.OdemeSaglayiciOlaylari.CountAsync());
    }

    [Fact]
    public async Task AyniOlayId_BeyanSonradanEklenirse_Uyumsuz()
    {
        // Ters yon: ilk bildirim beyan tasimiyordu, denemeden cozulup islendi.
        // Ayni olay id bu kez niyet beyaniyla gelirse icerik degismistir —
        // dedup-binding ihlali, Tekrar sayilamaz.
        await using var baglam = await BaglamKurAsync();
        var niyet = IslemedekiNiyet();
        baglam.OdemeNiyetleri.Add(niyet);
        baglam.OdemeDenemeleri.Add(OdemeDenemesi.Baslat(niyet.Id, "dnm-b", Simdi));
        await baglam.SaveChangesAsync();
        Assert.Equal(OdemeOlayAlimDurumu.Islendi,
            (await AlAsync(baglam, new SaglayiciOlayDogrulamaSonucu.Dogrulanmis(
                Veri(null, saglayiciDenemeId: "dnm-b")))).Durum);

        var sonuc = await AlAsync(baglam, new SaglayiciOlayDogrulamaSonucu.Dogrulanmis(
            Veri(niyet.Id, saglayiciDenemeId: "dnm-b")));

        Assert.Equal(OdemeOlayAlimDurumu.Ret, sonuc.Durum);
        Assert.Equal("PAY_OLAY_UYUMSUZ", sonuc.Kod);
        Assert.Null(sonuc.OlayId);
        Assert.Equal(1, await baglam.OdemeSaglayiciOlaylari.CountAsync());
    }

    [Fact]
    public async Task DenemeReferansiBelirsiz_BeyanaRagmenNiyetsizKarantina()
    {
        // Ayni referansi tasiyan iki deneme: referans verilmisse cozumun tek
        // olmasi sart — belirsiz referans niyet beyanini da gecersiz kilar.
        await using var baglam = await BaglamKurAsync();
        var niyetA = IslemedekiNiyet("k-a");
        var niyetB = IslemedekiNiyet("k-b");
        baglam.OdemeNiyetleri.AddRange(niyetA, niyetB);
        baglam.OdemeDenemeleri.AddRange(
            OdemeDenemesi.Baslat(niyetA.Id, "dnm-paylasilan", Simdi),
            OdemeDenemesi.Baslat(niyetB.Id, "dnm-paylasilan", Simdi));
        await baglam.SaveChangesAsync();

        var sonuc = await AlAsync(baglam, new SaglayiciOlayDogrulamaSonucu.Dogrulanmis(
            Veri(niyetA.Id, saglayiciDenemeId: "dnm-paylasilan")));

        Assert.Equal(OdemeOlayAlimDurumu.Karantina, sonuc.Durum);
        var olay = await baglam.OdemeSaglayiciOlaylari.AsNoTracking().SingleAsync(o => o.Id == sonuc.OlayId);
        Assert.Null(olay.OdemeNiyetiId);
    }

    [Fact]
    public async Task DenemeReferansiCozulemez_BeyanaRagmenNiyetsizKarantina()
    {
        // Referans bildirilmis ama hicbir denemeye cozulemiyor — beyan
        // tek basina bag olarak kabul edilmez.
        await using var baglam = await BaglamKurAsync();
        var niyet = IslemedekiNiyet();
        baglam.OdemeNiyetleri.Add(niyet);
        await baglam.SaveChangesAsync();

        var sonuc = await AlAsync(baglam, new SaglayiciOlayDogrulamaSonucu.Dogrulanmis(
            Veri(niyet.Id, saglayiciDenemeId: "dnm-hic-yok")));

        Assert.Equal(OdemeOlayAlimDurumu.Karantina, sonuc.Durum);
        var olay = await baglam.OdemeSaglayiciOlaylari.AsNoTracking().SingleAsync(o => o.Id == sonuc.OlayId);
        Assert.Null(olay.OdemeNiyetiId);
        Assert.Equal(OdemeNiyetiDurumu.Islemede,
            (await baglam.OdemeNiyetleri.AsNoTracking().SingleAsync(n => n.Id == niyet.Id)).Durum);
    }

    [Fact]
    public async Task KapaliDenemeCeliskiliSonuc_KarantinaVeStateDokunulmaz()
    {
        await using var baglam = await BaglamKurAsync();
        var niyet = IslemedekiNiyet();
        var denemeA = OdemeDenemesi.Baslat(niyet.Id, "dnm-a", Simdi);
        baglam.OdemeNiyetleri.Add(niyet);
        baglam.OdemeDenemeleri.Add(denemeA);
        await baglam.SaveChangesAsync();

        // Deneme A Basarisizlik ile kapanir; niyet yeni deneme icin Islemede'ye doner.
        await AlAsync(baglam, new SaglayiciOlayDogrulamaSonucu.Dogrulanmis(
            Veri(niyet.Id, olayId: "evt-1", olayTipi: "payment.failed",
                sonuc: OdemeOlaySonucu.Basarisizlik, saglayiciDenemeId: "dnm-a")));
        baglam.ChangeTracker.Clear();
        var izlenen = await baglam.OdemeNiyetleri.SingleAsync(n => n.Id == niyet.Id);
        izlenen.DenemeyeGonder(Simdi.AddMinutes(1));
        baglam.OdemeDenemeleri.Add(OdemeDenemesi.Baslat(niyet.Id, "dnm-b", Simdi.AddMinutes(1)));
        await baglam.SaveChangesAsync();
        baglam.ChangeTracker.Clear();

        // Kapanmis A'ya ait farkli id'li basari olayi — kanit celiskisi.
        var sonuc = await AlAsync(baglam, new SaglayiciOlayDogrulamaSonucu.Dogrulanmis(
            Veri(niyet.Id, olayId: "evt-2", saglayiciDenemeId: "dnm-a",
                olayZamani: Simdi.AddHours(1))));

        Assert.Equal(OdemeOlayAlimDurumu.Karantina, sonuc.Durum);
        Assert.Equal(OdemeNiyetiDurumu.Islemede,
            (await baglam.OdemeNiyetleri.AsNoTracking().SingleAsync(n => n.Id == niyet.Id)).Durum);
        Assert.Equal("Basarisizlik",
            (await baglam.OdemeDenemeleri.AsNoTracking().SingleAsync(d => d.SaglayiciDenemeId == "dnm-a")).SonucKodu);
    }

    [Fact]
    public async Task KapaliDenemeAyniSonucTekrari_KarantinaVeStateDokunulmaz()
    {
        // A Basarisizlik ile kapanip niyet B icin Islemede'ye dondu; A'ya ait
        // ayni sonuclu gec bildirim yeni state gecisi uretemez — karantina.
        await using var baglam = await BaglamKurAsync();
        var niyet = IslemedekiNiyet();
        baglam.OdemeNiyetleri.Add(niyet);
        baglam.OdemeDenemeleri.Add(OdemeDenemesi.Baslat(niyet.Id, "dnm-a", Simdi));
        await baglam.SaveChangesAsync();
        await AlAsync(baglam, new SaglayiciOlayDogrulamaSonucu.Dogrulanmis(
            Veri(niyet.Id, olayId: "evt-1", olayTipi: "payment.failed",
                sonuc: OdemeOlaySonucu.Basarisizlik, saglayiciDenemeId: "dnm-a")));
        baglam.ChangeTracker.Clear();
        (await baglam.OdemeNiyetleri.SingleAsync(n => n.Id == niyet.Id))
            .DenemeyeGonder(Simdi.AddMinutes(1));
        baglam.OdemeDenemeleri.Add(OdemeDenemesi.Baslat(niyet.Id, "dnm-b", Simdi.AddMinutes(1)));
        await baglam.SaveChangesAsync();
        baglam.ChangeTracker.Clear();

        var sonuc = await AlAsync(baglam, new SaglayiciOlayDogrulamaSonucu.Dogrulanmis(
            Veri(niyet.Id, olayId: "evt-2", olayTipi: "payment.failed",
                sonuc: OdemeOlaySonucu.Basarisizlik, saglayiciDenemeId: "dnm-a",
                olayZamani: Simdi.AddHours(1))));

        Assert.Equal(OdemeOlayAlimDurumu.Karantina, sonuc.Durum);
        Assert.Equal(OdemeNiyetiDurumu.Islemede,
            (await baglam.OdemeNiyetleri.AsNoTracking().SingleAsync(n => n.Id == niyet.Id)).Durum);
    }

    [Fact]
    public async Task Iade_AcikDenemeReferansinda_Karantina()
    {
        // Iade kaniti Basari ile kapanmis eslesen denemedir; acik denemeye
        // referansli iade state'e uygulanamaz.
        await using var baglam = await BaglamKurAsync();
        var niyet = IslemedekiNiyet();
        baglam.OdemeNiyetleri.Add(niyet);
        baglam.OdemeDenemeleri.Add(OdemeDenemesi.Baslat(niyet.Id, "dnm-ok", Simdi));
        await baglam.SaveChangesAsync();
        await AlAsync(baglam, new SaglayiciOlayDogrulamaSonucu.Dogrulanmis(
            Veri(niyet.Id, olayId: "evt-1", saglayiciDenemeId: "dnm-ok")));
        baglam.OdemeDenemeleri.Add(OdemeDenemesi.Baslat(niyet.Id, "dnm-acik", Simdi.AddMinutes(1)));
        await baglam.SaveChangesAsync();

        var sonuc = await AlAsync(baglam, new SaglayiciOlayDogrulamaSonucu.Dogrulanmis(
            Veri(niyet.Id, olayId: "evt-iade", olayTipi: "payment.refunded",
                sonuc: OdemeOlaySonucu.Iade, saglayiciDenemeId: "dnm-acik",
                olayZamani: Simdi.AddHours(1))));

        Assert.Equal(OdemeOlayAlimDurumu.Karantina, sonuc.Durum);
        Assert.Equal(OdemeNiyetiDurumu.Basarili,
            (await baglam.OdemeNiyetleri.AsNoTracking().SingleAsync(n => n.Id == niyet.Id)).Durum);
        Assert.False(
            (await baglam.OdemeDenemeleri.AsNoTracking().SingleAsync(d => d.SaglayiciDenemeId == "dnm-acik"))
            .SonuclandiMi);
    }

    [Fact]
    public async Task Iade_Referanssiz_BasariKapanmisDenemeVarken_Uygulanir()
    {
        await using var baglam = await BaglamKurAsync();
        var niyet = IslemedekiNiyet();
        baglam.OdemeNiyetleri.Add(niyet);
        baglam.OdemeDenemeleri.Add(OdemeDenemesi.Baslat(niyet.Id, "dnm-ok", Simdi));
        await baglam.SaveChangesAsync();
        await AlAsync(baglam, new SaglayiciOlayDogrulamaSonucu.Dogrulanmis(
            Veri(niyet.Id, olayId: "evt-1", saglayiciDenemeId: "dnm-ok")));

        var sonuc = await AlAsync(baglam, new SaglayiciOlayDogrulamaSonucu.Dogrulanmis(
            Veri(niyet.Id, olayId: "evt-iade", olayTipi: "payment.refunded",
                sonuc: OdemeOlaySonucu.Iade, olayZamani: Simdi.AddHours(1))));

        Assert.Equal(OdemeOlayAlimDurumu.Islendi, sonuc.Durum);
        Assert.Equal(OdemeNiyetiDurumu.Iade,
            (await baglam.OdemeNiyetleri.AsNoTracking().SingleAsync(n => n.Id == niyet.Id)).Durum);
    }

    [Fact]
    public async Task Iade_BasariKapanmisDenemede_Uygulanir()
    {
        await using var baglam = await BaglamKurAsync();
        var niyet = IslemedekiNiyet();
        baglam.OdemeNiyetleri.Add(niyet);
        baglam.OdemeDenemeleri.Add(OdemeDenemesi.Baslat(niyet.Id, "dnm-ok", Simdi));
        await baglam.SaveChangesAsync();
        await AlAsync(baglam, new SaglayiciOlayDogrulamaSonucu.Dogrulanmis(
            Veri(niyet.Id, olayId: "evt-1", saglayiciDenemeId: "dnm-ok")));

        var sonuc = await AlAsync(baglam, new SaglayiciOlayDogrulamaSonucu.Dogrulanmis(
            Veri(niyet.Id, olayId: "evt-iade", olayTipi: "payment.refunded",
                sonuc: OdemeOlaySonucu.Iade, saglayiciDenemeId: "dnm-ok",
                olayZamani: Simdi.AddHours(1))));

        Assert.Equal(OdemeOlayAlimDurumu.Islendi, sonuc.Durum);
        Assert.Equal(OdemeNiyetiDurumu.Iade,
            (await baglam.OdemeNiyetleri.AsNoTracking().SingleAsync(n => n.Id == niyet.Id)).Durum);
    }

    [Fact]
    public async Task YetimNiyetBeyani_NiyetsizKarantinaKaydi()
    {
        // Adapter'in bildirdigi niyet DB'de yok — artefakt niyetsiz saklanir;
        // payload beyani fk_odeme_saglayici_olayi_niyet'e baglanamaz.
        await using var baglam = await BaglamKurAsync();
        var sonuc = await AlAsync(baglam, new SaglayiciOlayDogrulamaSonucu.Dogrulanmis(
            Veri(Guid.CreateVersion7())));

        Assert.Equal(OdemeOlayAlimDurumu.Karantina, sonuc.Durum);
        var olay = await baglam.OdemeSaglayiciOlaylari.AsNoTracking().SingleAsync(o => o.Id == sonuc.OlayId);
        Assert.Equal(OdemeOlayIslemeDurumu.SirasiBelirsiz, olay.IslemeDurumu);
        Assert.Null(olay.OdemeNiyetiId);
    }

    [Fact]
    public async Task BeyanVeDenemeEslamesiCelisiyor_NiyetsizKarantina()
    {
        await using var baglam = await BaglamKurAsync();
        var niyetA = IslemedekiNiyet("k-a");
        var niyetB = IslemedekiNiyet("k-b");
        var deneme = OdemeDenemesi.Baslat(niyetB.Id, "prov-dnm-celiski", Simdi);
        baglam.OdemeNiyetleri.AddRange(niyetA, niyetB);
        baglam.OdemeDenemeleri.Add(deneme);
        await baglam.SaveChangesAsync();

        // Beyan A'yi gosterirken deneme referansi B'ye cozuluyor — kanit
        // celiskisi sessiz cozulmez, olay niyetsiz karantinaya gider.
        var sonuc = await AlAsync(baglam, new SaglayiciOlayDogrulamaSonucu.Dogrulanmis(
            Veri(niyetA.Id, saglayiciDenemeId: "prov-dnm-celiski")));

        Assert.Equal(OdemeOlayAlimDurumu.Karantina, sonuc.Durum);
        var olay = await baglam.OdemeSaglayiciOlaylari.AsNoTracking().SingleAsync(o => o.Id == sonuc.OlayId);
        Assert.Null(olay.OdemeNiyetiId);
        Assert.Equal(OdemeNiyetiDurumu.Islemede,
            (await baglam.OdemeNiyetleri.AsNoTracking().SingleAsync(n => n.Id == niyetA.Id)).Durum);
        Assert.Equal(OdemeNiyetiDurumu.Islemede,
            (await baglam.OdemeNiyetleri.AsNoTracking().SingleAsync(n => n.Id == niyetB.Id)).Durum);
    }

    [Fact]
    public async Task NiyetBeyaniYok_DenemeReferansindanCozulur()
    {
        await using var baglam = await BaglamKurAsync();
        var niyet = IslemedekiNiyet();
        var deneme = OdemeDenemesi.Baslat(niyet.Id, "prov-dnm-2", Simdi);
        baglam.OdemeNiyetleri.Add(niyet);
        baglam.OdemeDenemeleri.Add(deneme);
        await baglam.SaveChangesAsync();

        var sonuc = await AlAsync(baglam, new SaglayiciOlayDogrulamaSonucu.Dogrulanmis(
            Veri(null, saglayiciDenemeId: "prov-dnm-2")));

        Assert.Equal(OdemeOlayAlimDurumu.Islendi, sonuc.Durum);
        var olay = await baglam.OdemeSaglayiciOlaylari.AsNoTracking().SingleAsync(o => o.Id == sonuc.OlayId);
        Assert.Equal(niyet.Id, olay.OdemeNiyetiId);
        Assert.Equal(OdemeNiyetiDurumu.Basarili,
            (await baglam.OdemeNiyetleri.AsNoTracking().SingleAsync(n => n.Id == niyet.Id)).Durum);
    }

    [Fact]
    public async Task SiraDisiOlay_KarantinayaGiderStateGeriAlinmaz()
    {
        // §5.3: son Islendi olaydan eski zamanda gelen bildirim state'i
        // geri alamaz — sessiz uygulanmaz, karantina kaydi gorunur kalir.
        await using var baglam = await BaglamKurAsync();
        var niyet = IslemedekiNiyet();
        baglam.OdemeNiyetleri.Add(niyet);
        await baglam.SaveChangesAsync();
        await AlAsync(baglam, new SaglayiciOlayDogrulamaSonucu.Dogrulanmis(
            Veri(niyet.Id, olayId: "evt-yeni", olayZamani: Simdi)));

        var sonuc = await AlAsync(baglam, new SaglayiciOlayDogrulamaSonucu.Dogrulanmis(
            Veri(niyet.Id, olayId: "evt-eski", olayTipi: "payment.failed",
                sonuc: OdemeOlaySonucu.Basarisizlik, olayZamani: Simdi.AddHours(-1))));

        Assert.Equal(OdemeOlayAlimDurumu.Karantina, sonuc.Durum);
        Assert.Equal(OdemeNiyetiDurumu.Basarili,
            (await baglam.OdemeNiyetleri.AsNoTracking().SingleAsync(n => n.Id == niyet.Id)).Durum);
        var olay = await baglam.OdemeSaglayiciOlaylari.AsNoTracking().SingleAsync(o => o.Id == sonuc.OlayId);
        Assert.Equal(OdemeOlayIslemeDurumu.SirasiBelirsiz, olay.IslemeDurumu);
        Assert.Equal(niyet.Id, olay.OdemeNiyetiId);
    }

    [Fact]
    public async Task BilinmiyorSonuc_StateUygulanmazKarantinaKaydi()
    {
        // §5.5: bilinmeyen event turu state'e uygulanmaz; append-only
        // kayit + gorunurluk.
        await using var baglam = await BaglamKurAsync();
        var niyet = IslemedekiNiyet();
        baglam.OdemeNiyetleri.Add(niyet);
        await baglam.SaveChangesAsync();

        var sonuc = await AlAsync(baglam, new SaglayiciOlayDogrulamaSonucu.Dogrulanmis(
            Veri(niyet.Id, olayTipi: "payout.paid", sonuc: OdemeOlaySonucu.Bilinmiyor)));

        Assert.Equal(OdemeOlayAlimDurumu.Karantina, sonuc.Durum);
        Assert.Equal(OdemeNiyetiDurumu.Islemede,
            (await baglam.OdemeNiyetleri.AsNoTracking().SingleAsync(n => n.Id == niyet.Id)).Durum);
        var olay = await baglam.OdemeSaglayiciOlaylari.AsNoTracking().SingleAsync(o => o.Id == sonuc.OlayId);
        Assert.Equal(OdemeOlayIslemeDurumu.SirasiBelirsiz, olay.IslemeDurumu);
    }

    [Fact]
    public async Task StateUygunOlmayanGecis_KarantinaVeStateDokunulmaz()
    {
        // Iade olayi Beklemede/Islemede niyete uygulanamaz — artefakt
        // karantinaya duser, niyet durumu degismez.
        await using var baglam = await BaglamKurAsync();
        var niyet = IslemedekiNiyet();
        baglam.OdemeNiyetleri.Add(niyet);
        await baglam.SaveChangesAsync();

        var sonuc = await AlAsync(baglam, new SaglayiciOlayDogrulamaSonucu.Dogrulanmis(
            Veri(niyet.Id, olayTipi: "payment.refunded", sonuc: OdemeOlaySonucu.Iade)));

        Assert.Equal(OdemeOlayAlimDurumu.Karantina, sonuc.Durum);
        Assert.Equal(OdemeNiyetiDurumu.Islemede,
            (await baglam.OdemeNiyetleri.AsNoTracking().SingleAsync(n => n.Id == niyet.Id)).Durum);
    }

    [Fact]
    public async Task AdapterKarantinaSonucu_DogrulanmisBaglaSirasiBelirsiz()
    {
        await using var baglam = await BaglamKurAsync();
        var niyet = IslemedekiNiyet();
        baglam.OdemeNiyetleri.Add(niyet);
        await baglam.SaveChangesAsync();

        var sonuc = await AlAsync(baglam, new SaglayiciOlayDogrulamaSonucu.Karantina(
            Veri(niyet.Id), "sira-belirsiz"));

        Assert.Equal(OdemeOlayAlimDurumu.Karantina, sonuc.Durum);
        var olay = await baglam.OdemeSaglayiciOlaylari.AsNoTracking().SingleAsync(o => o.Id == sonuc.OlayId);
        Assert.Equal(niyet.Id, olay.OdemeNiyetiId);
        Assert.Equal(OdemeNiyetiDurumu.Islemede,
            (await baglam.OdemeNiyetleri.AsNoTracking().SingleAsync(n => n.Id == niyet.Id)).Durum);
    }

    [Fact]
    public async Task ImzaGecersizVeYukGecersiz_ArtefaktVeEtkiUretmez()
    {
        await using var baglam = await BaglamKurAsync();
        var imza = await AlAsync(baglam, new SaglayiciOlayDogrulamaSonucu.ImzaGecersiz("IMZA_UYUSMUYOR"));
        var yuk = await AlAsync(baglam, new SaglayiciOlayDogrulamaSonucu.YukGecersiz("bozuk json"));

        Assert.Equal(OdemeOlayAlimDurumu.Ret, imza.Durum);
        Assert.Equal("IMZA_UYUSMUYOR", imza.Kod);
        Assert.Equal(OdemeOlayAlimDurumu.Ret, yuk.Durum);
        Assert.Equal("PAY_YUK_GECERSIZ", yuk.Kod);
        Assert.Equal(0, await baglam.OdemeSaglayiciOlaylari.CountAsync());
    }
}
