using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection.Extensions;
using TupBayiProje.Api;
using TupBayiProje.Moduller.Accounting.Altyapi;
using TupBayiProje.Moduller.Billing.Altyapi;
using TupBayiProje.Moduller.Customers.Altyapi;
using TupBayiProje.Moduller.Cylinders.Altyapi;
using TupBayiProje.Moduller.Delivery.Altyapi;
using TupBayiProje.Moduller.Fleet.Altyapi;
using TupBayiProje.Moduller.Inventory.Altyapi;
using TupBayiProje.Moduller.Identity.Altyapi;
using TupBayiProje.Moduller.Licensing.Altyapi;
using TupBayiProje.Moduller.Licensing.Sozlesmeler;
using TupBayiProje.Moduller.Notifications.Altyapi;
using TupBayiProje.Moduller.Pricing.Altyapi;
using TupBayiProje.Moduller.Orders.Altyapi;
using TupBayiProje.Moduller.Sales.Altyapi;
using TupBayiProje.Moduller.Sync.Altyapi;
using TupBayiProje.Moduller.Tenancy.Altyapi;
using TupBayiProje.Moduller.Tenancy.Sozlesmeler;
using TupBayiProje.Moduller.TenantOperations.Altyapi;

var builder = WebApplication.CreateBuilder(args);
if (builder.Configuration.GetValue<bool>("TenantSecret:DeliveryEnabled"))
{
    // Container pilotunda baglanti dizeleri yalniz dar izinli host dosyalarindan yuklenir.
    foreach (var ad in new[] { "Master", "TenancyRuntime", "AuditRuntime" })
    {
        var yol = builder.Configuration[$"ConnectionFiles:{ad}"];
        if (string.IsNullOrWhiteSpace(yol) || !Path.IsPathFullyQualified(yol))
            throw new InvalidOperationException($"ConnectionFiles:{ad} yolu eksik.");
        builder.Configuration[$"ConnectionStrings:{ad}"] = GuvenliBaglantiDosyasi.Oku(yol);
    }
}
// Compose file secret'lari uygulamaya dosya yolu ayarlariyla baglanir; /run/secrets altindaki
// tum dosyalari genel konfigurasyon olarak yuklemek guven sinirini genisletir ve yapilandirmayi
// sessizce override edebilir. Eksik yol ayarlari tenant secret servisi cozulurken fail-closed kalir.

// Master baglantisi yalniz sunucu yapilandirmasindan (ortam degiskeni/secret store) okunur; kaynakta tutulmaz.
builder.Services.AddDbContext<IdentityMasterVeritabaniBaglami>((servisler, secenekler) =>
    secenekler.UseNpgsql(MasterBaglantiDizesi(servisler.GetRequiredService<IConfiguration>())));
builder.Services.AddDbContext<MasterVeritabaniBaglami>((servisler, secenekler) =>
    secenekler.UseNpgsql(MasterBaglantiDizesi(servisler.GetRequiredService<IConfiguration>())));
builder.Services.AddDbContext<LicensingMasterVeritabaniBaglami>((servisler, secenekler) =>
    secenekler.UseNpgsql(MasterBaglantiDizesi(servisler.GetRequiredService<IConfiguration>())));
builder.Services.AddDbContext<BillingMasterVeritabaniBaglami>((servisler, secenekler) =>
    secenekler.UseNpgsql(MasterBaglantiDizesi(servisler.GetRequiredService<IConfiguration>())));
builder.Services.TryAddSingleton(TimeProvider.System);
builder.Services.AddScoped<ITenantKaydiDogrulayici, TenantKaydiDogrulayici>();
builder.Services.AddScoped<OturumTenantBaglamiCozucusu>();
builder.Services.AddScoped<OturumServisi>();
builder.Services.AddScoped<OperatorOturumServisi>();
// TBP-174 / SOT-LIC-001 §4: enforcement kararinin tek ureticisi;
// sync intake endpoint baglandiginda scoped baglamdan cozulur.
builder.Services.AddScoped<ILisansDenetimiSozlesmesi, LisansDenetimi>();
// TBP-86: tenant migration isleyicisinin SQL uygulayicisi; DDL icerigi Tenant Operations katalogu.
builder.Services.AddSingleton<ITenantMigrationUygulayici>(
    new SqlTenantMigrationUygulayici(
        [.. TenantOperationsMigrationAdimlari.Adimlar,
         .. CustomersMigrationAdimlari.Adimlar,
         .. PricingMigrationAdimlari.Adimlar,
         .. AccountingMigrationAdimlari.Adimlar,
         .. CylindersMigrationAdimlari.Adimlar,
         .. InventoryMigrationAdimlari.Adimlar,
         .. SalesMigrationAdimlari.Adimlar,
         .. FleetMigrationAdimlari.Adimlar,
         .. DeliveryMigrationAdimlari.Adimlar,
         .. OrdersMigrationAdimlari.Adimlar,
         .. SyncMigrationAdimlari.Adimlar,
         .. NotificationsMigrationAdimlari.Adimlar]));
builder.Services.AddTenantSecretOkumaYolu(builder.Configuration);
if (builder.Configuration.GetValue<bool>("TenantSecret:DeliveryEnabled"))
    builder.Services.AddHostedService<OperatorWrappedSecretTeslimDinleyicisi>();
if (builder.Configuration.GetValue<bool>("Bildirim:IsleyiciEnabled"))
    builder.Services.AddHostedService<BildirimIsleyiciServisi>();
builder.Services.AddAuthentication(OturumKimlikDogrulamaIsleyicisi.Sema)
    .AddScheme<AuthenticationSchemeOptions, OturumKimlikDogrulamaIsleyicisi>(OturumKimlikDogrulamaIsleyicisi.Sema, null);
builder.Services.AddAuthorization(secenekler =>
{
    secenekler.AddPolicy(
        OturumKimlikDogrulamaIsleyicisi.TenantOturumuPolitikasi,
        politika => politika.RequireClaim(OturumKimlikDogrulamaIsleyicisi.OturumTipiClaim, "tenant"));
    secenekler.AddPolicy(
        OturumKimlikDogrulamaIsleyicisi.OperatorOturumuPolitikasi,
        politika => politika.RequireClaim(OturumKimlikDogrulamaIsleyicisi.OturumTipiClaim, "operator"));
});
// Politika retleri de HATA_ZARFI eneline girer (or. operator token'i tenant ucunda 403 + traceId).
builder.Services.AddSingleton<Microsoft.AspNetCore.Authorization.IAuthorizationMiddlewareResultHandler, HataZarfliYetkilendirmeSonuclandirici>();
builder.Services.AddGirisHizSiniri();

var app = builder.Build();
MasterBaglantiDizesi(app.Configuration);

// Her yanit, hata yanitlari dahil, govdedeki traceId ile ayni TraceId header'ini tasir.
app.Use((baglam, sonraki) =>
{
    baglam.Response.OnStarting(() =>
    {
        baglam.Response.Headers[HataYaniti.TraceIdBasligi] = baglam.TraceIdentifier;
        return Task.CompletedTask;
    });
    return sonraki(baglam);
});
app.UseExceptionHandler(hata => hata.Run(baglam => HataYaniti.IcHata(baglam).ExecuteAsync(baglam)));
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();
app.MapOturumUclari();
app.MapOperatorOturumUclari();
app.MapMusteriCariUclari();
app.MapSatisUclari();
app.MapPosUclari();
app.MapYoneticiDashboardUclari();
app.MapSatisRaporUclari();
app.MapEnvanterRaporUclari();
app.MapFinansRaporUclari();
app.MapTeslimatRaporUclari();
app.MapBildirimUclari();

app.Run();

static string MasterBaglantiDizesi(IConfiguration yapilandirma) =>
    yapilandirma.GetConnectionString("Master") is { Length: > 0 } deger
        ? deger
        : throw new InvalidOperationException("ConnectionStrings:Master yapilandirilmamis.");
