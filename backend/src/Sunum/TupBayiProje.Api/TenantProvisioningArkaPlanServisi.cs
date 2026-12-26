using TupBayiProje.Moduller.Tenancy.Altyapi;

namespace TupBayiProje.Api;

// TBP-187 / SOT-PRV-001 / K8: provisioning kuyrugunu ve tenant migration
// kuyrugunu kosan host dongusu. Bir turda sirayla:
//   1) bekleyen provisioning isleri (DB + sema + runtime rol + OpenBao secret +
//      hedef surume migration isi),
//   2) migration toplayici turu (yeni acilan ve bekleyen isler dahil),
//   3) geride kalan mevcut tenant'lara yeni surum isi (TenantMigrationSurumTarayici).
// Yonetim baglantisi yalniz bu dongu icinde kullanilir; istek yolu bu dizeye
// erisemez. Tenant basina hata diger isleri durdurmaz; log'a secret veya baglanti
// dizesi yazilmaz.
public sealed partial class TenantProvisioningArkaPlanServisi(
    IServiceScopeFactory scopeFactory,
    IConfiguration yapilandirma,
    ITenantVeritabaniSecretSaglayicisi secretSaglayici,
    ILogger<TenantProvisioningArkaPlanServisi> log) : BackgroundService
{
    private static readonly TimeSpan VarsayilanAralik = TimeSpan.FromSeconds(15);
    private const int TurBasinaAzamiIs = 5;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var yonetimDizesi = yapilandirma.GetConnectionString("TenantYonetim")
            ?? throw new InvalidOperationException("ConnectionStrings:TenantYonetim eksik.");
        var aralik = yapilandirma.GetValue("Provisioning:TaramaAraligiSaniye", 15) is { } s && s > 0
            ? TimeSpan.FromSeconds(s)
            : VarsayilanAralik;
        var hedef = TenantMigrationKatalogu.EnSonSurumId;

        using var zamanlayici = new PeriodicTimer(aralik);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await TurAsync(yonetimDizesi, hedef, stoppingToken);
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

    private async Task TurAsync(string yonetimDizesi, string hedef, CancellationToken iptal)
    {
        await using var kapsam = scopeFactory.CreateAsyncScope();
        var isleyici = kapsam.ServiceProvider.GetRequiredService<TenantProvisioningIsleyici>();
        var toplayici = kapsam.ServiceProvider.GetRequiredService<TenantMigrationToplayici>();
        var tarayici = kapsam.ServiceProvider.GetRequiredService<TenantMigrationSurumTarayici>();

        for (var i = 0; i < TurBasinaAzamiIs; i++)
        {
            var durum = await isleyici.SiradakiIsiIsleAsync(
                yonetimDizesi, hedef, secretSaglayici, iptal);
            if (durum is null)
            {
                break;
            }
        }

        var sonuc = await toplayici.TurIsleAsync(
            yonetimDizesi, TenantMigrationKatalogu.Uygulayici, iptal);
        var acilan = await tarayici.EksikIsleriAcAsync(hedef, iptal);
        if (sonuc.Islenen > 0 || acilan > 0)
        {
            TurOzeti(log, sonuc.Islenen, sonuc.BeklenmeyenHata, acilan);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Tenant provisioning arka plan turu basarisiz.")]
    private static partial void TurHatasi(ILogger<TenantProvisioningArkaPlanServisi> log, Exception hata);

    [LoggerMessage(Level = LogLevel.Information, Message = "Tenant provisioning turu: islenen={Islenen}, beklenmeyenHata={BeklenmeyenHata}, acilanMigrationIsi={Acilan}.")]
    private static partial void TurOzeti(ILogger<TenantProvisioningArkaPlanServisi> log, int islenen, int beklenmeyenHata, int acilan);
}
