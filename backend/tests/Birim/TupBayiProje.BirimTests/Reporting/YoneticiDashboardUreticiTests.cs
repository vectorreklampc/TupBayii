using System.Data;
using System.Data.Common;
using TupBayiProje.Moduller.Accounting.Sozlesmeler;
using TupBayiProje.Moduller.Delivery.Sozlesmeler;
using TupBayiProje.Moduller.Inventory.Sozlesmeler;
using TupBayiProje.Moduller.Reporting.Altyapi;
using TupBayiProje.Moduller.Sales.Sozlesmeler;
using Xunit;

namespace TupBayiProje.BirimTests.Reporting;

// TBP-180 / Rapor-ve-Bildirim sozlesmesi 4: anlik kompozisyonda her
// bilesen uretilmeZamani tasir; kaynak damgasi sunan bilesen
// (finans) kaynakVersiyon'u dogrudan gecirir — uretici damgayi
// yeniden uretmez veya degistirmez.
public sealed class YoneticiDashboardUreticiTests
{
    private static readonly DateTimeOffset Simdi = new(2026, 12, 29, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Gun = new(2026, 12, 29);
    private static readonly DateTimeOffset KaynakDamgasi = new(2026, 12, 29, 11, 30, 0, TimeSpan.Zero);

    [Fact]
    public async Task DashboardUret_BilesenlerVeDamgalar_KompozisyonKurallarinaUyar()
    {
        var satisOzet = new SabitSatisOzet(new SatisGunOzet(2, 200m, 1));
        var uretici = new YoneticiDashboardUretici(
            new SabitSaat(Simdi),
            satisOzet,
            new SabitStokOzet(new StokOzet(5, 0)),
            new SabitFinansOzet(new FinansOzet(
                Gun, 140m, 0m, 70m, 50m, 4, 210m, 1, KaynakDamgasi)),
            new SabitTeslimatOzet(new TeslimatGunOzet(1, 0, 1, 1, 0)));

        await using var baglanti = new SahteBaglanti();
        var dashboard = await uretici.DashboardUretAsync(
            baglanti, Guid.CreateVersion7(), Gun);

        Assert.Equal(Gun, dashboard.Gun);
        Assert.Equal(Simdi, dashboard.UretilmeZamani);
        Assert.Equal(Simdi, dashboard.Satis.UretilmeZamani);
        Assert.Equal(Simdi, dashboard.Stok.UretilmeZamani);
        Assert.Equal(Simdi, dashboard.Finans.UretilmeZamani);
        Assert.Equal(Simdi, dashboard.Teslimat.UretilmeZamani);
        Assert.Equal(KaynakDamgasi, dashboard.Finans.KaynakVersiyon);
        Assert.Equal(200m, dashboard.Satis.TamamlananTutar);
        Assert.Equal(5, dashboard.Stok.DoluAdet);
        Assert.Equal(210m, dashboard.Finans.CariNetBakiye);
        Assert.Equal(1, dashboard.Teslimat.YoldaAdet);
        // 29 Aralik Istanbul gunu: 28 Aralik 21:00Z - 29 Aralik 21:00Z.
        Assert.Equal(
            (new DateTimeOffset(2026, 12, 28, 21, 0, 0, TimeSpan.Zero),
             new DateTimeOffset(2026, 12, 29, 21, 0, 0, TimeSpan.Zero)),
            satisOzet.Aralik);
    }

    [Fact]
    public async Task DashboardUret_FinansDamgasiz_KaynakVersiyonNull()
    {
        var uretici = new YoneticiDashboardUretici(
            new SabitSaat(Simdi),
            new SabitSatisOzet(new SatisGunOzet(0, 0m, 0)),
            new SabitStokOzet(new StokOzet(0, 0)),
            new SabitFinansOzet(new FinansOzet(null, 0m, 0m, 0m, 0m, 0, 0m, 0, null)),
            new SabitTeslimatOzet(new TeslimatGunOzet(0, 0, 0, 0, 0)));

        await using var baglanti = new SahteBaglanti();
        var dashboard = await uretici.DashboardUretAsync(
            baglanti, Guid.CreateVersion7(), Gun);

        Assert.Null(dashboard.Finans.KaynakVersiyon);
        Assert.Null(dashboard.Finans.SonIsGunu);
        Assert.Equal(Simdi, dashboard.Finans.UretilmeZamani);
    }

    private sealed class SahteBaglanti : DbConnection
    {
        [System.Diagnostics.CodeAnalysis.AllowNull]
        public override string ConnectionString { get; set; } = string.Empty;
        public override string Database => "sahte";
        public override string DataSource => "sahte";
        public override string ServerVersion => "0";
        public override ConnectionState State => ConnectionState.Closed;
        public override void ChangeDatabase(string databaseName) { }
        public override void Close() { }
        public override void Open() { }
        protected override DbTransaction BeginDbTransaction(IsolationLevel isolationLevel) =>
            throw new NotSupportedException();
        protected override DbCommand CreateDbCommand() => throw new NotSupportedException();
    }

    private sealed class SabitSaat(DateTimeOffset simdi) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => simdi;
    }

    private sealed class SabitSatisOzet(SatisGunOzet ozet) : ISatisGunOzetSozlesmesi
    {
        public (DateTimeOffset Ilk, DateTimeOffset Son) Aralik { get; private set; }

        public Task<SatisGunOzet> GunlukOzetAsync(
            DbConnection baglanti,
            Guid isletmeId,
            DateTimeOffset ilk,
            DateTimeOffset son,
            CancellationToken iptal = default)
        {
            Aralik = (ilk, son);
            return Task.FromResult(ozet);
        }
    }

    private sealed class SabitStokOzet(StokOzet ozet) : IStokOzetSozlesmesi
    {
        public Task<StokOzet> OzetAsync(
            DbConnection baglanti, Guid isletmeId, CancellationToken iptal = default) =>
            Task.FromResult(ozet);
    }

    private sealed class SabitFinansOzet(FinansOzet ozet) : IFinansOzetSozlesmesi
    {
        public Task<FinansOzet> OzetAsync(
            DbConnection baglanti, Guid isletmeId, CancellationToken iptal = default) =>
            Task.FromResult(ozet);
    }

    private sealed class SabitTeslimatOzet(TeslimatGunOzet ozet) : ITeslimatGunOzetSozlesmesi
    {
        public Task<TeslimatGunOzet> GunlukOzetAsync(
            DbConnection baglanti, Guid isletmeId, DateOnly gun, CancellationToken iptal = default) =>
            Task.FromResult(ozet);
    }
}
