using TupBayiProje.Moduller.Notifications.Altyapi;
using TupBayiProje.Moduller.Tenancy.Altyapi;
using TupBayiProje.Moduller.Tenancy.Sozlesmeler;

namespace TupBayiProje.Api;

// TBP-185 (2/2): bildirim isleyicisinin host dongusu. Master'daki tum
// tenant'lari SentetikTenantBaglamiSaglayici ile cozer (tenant kimligi
// client'tan gelmez), her biri icin ayr scope'ta baglanti acip tek tur
// tarama yapar. Tenant hatasi diger tenant'lari durdurmaz; log'a
// tenant-safe kimlik disinda bilgi yazilmaz.
public sealed partial class BildirimIsleyiciServisi(
    IServiceScopeFactory scopeFactory,
    IConfiguration yapilandirma,
    ILogger<BildirimIsleyiciServisi> log) : BackgroundService
{
    private static readonly TimeSpan VarsayilanAralik = TimeSpan.FromSeconds(30);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var masterDize = yapilandirma.GetConnectionString("Master")
            ?? throw new InvalidOperationException("ConnectionStrings:Master eksik.");
        var aralik = yapilandirma.GetValue("Bildirim:TaramaAraligiSaniye", 30) is { } s && s > 0
            ? TimeSpan.FromSeconds(s)
            : VarsayilanAralik;

        using var zamanlayici = new PeriodicTimer(aralik);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await TurAsync(masterDize, stoppingToken);
            }
            catch (Exception hata) when (hata is not OperationCanceledException)
            {
                TurHatasi(log, hata);
            }

            try
            {
                await zamanlayici.WaitForNextTickAsync(stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    private async Task TurAsync(string masterDize, CancellationToken iptal)
    {
        IReadOnlyList<DogrulanmisTenantBaglami> tenantlar;
        try
        {
            tenantlar = await SentetikTenantBaglamiSaglayici.TumunuCozAsync(masterDize, iptal);
        }
        catch (InvalidOperationException)
        {
            return;
        }

        foreach (var tenantBaglami in tenantlar)
        {
            iptal.ThrowIfCancellationRequested();
            try
            {
                await using var kapsam = scopeFactory.CreateAsyncScope();
                var cozucu = kapsam.ServiceProvider.GetRequiredService<TenantBaglantiCozucusu>();
                var saat = kapsam.ServiceProvider.GetRequiredService<TimeProvider>();
                var secenekler = new BildirimIsleyiciSecenekleri(
                    yapilandirma.GetValue("Bildirim:AzamiDeneme", 5),
                    TimeSpan.FromMinutes(yapilandirma.GetValue("Bildirim:KilitSuresiDakika", 5)));
                var isleyici = new BildirimIsleyici(saat, secenekler);
                await using var kiralama = await cozucu.CozAsync(tenantBaglami, iptal);
                await using var baglanti = await kiralama.OpenConnectionAsync(iptal);
                await isleyici.TaramaAsync(baglanti, tenantBaglami, iptal);
            }
            catch (Exception hata) when (hata is not OperationCanceledException)
            {
                // Provision edilmemis veya erisilemez tenant turu
                // durdurmaz; hata kodu/state secret tasimaz.
                TenantAtlandi(log, tenantBaglami.TenantId, hata);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Bildirim tarama turu hata verdi.")]
    private static partial void TurHatasi(ILogger log, Exception hata);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Bildirim taramasi tenant {TenantId} icin atlandi.")]
    private static partial void TenantAtlandi(ILogger log, Guid tenantId, Exception hata);
}
