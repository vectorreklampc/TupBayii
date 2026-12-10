using System.Threading.RateLimiting;

namespace TupBayiProje.Api;

// TBP-249 login abuse: hesap kilidi yalniz var olan kullaniciyi korur; bilinmeyen ad da sahte PBKDF2 calistirir.
// Bu politika tum kullanici adlari icin tek, surec ici ortak sinirdir: ayni anda en fazla EsZamanliIzin parola
// dogrulamasi ve dakikada en fazla DakikalikIzin login denemesi. Istemci/proxy kaynakli kimlik (X-Forwarded-For,
// kullanici adi) anahtar olarak kullanilmaz; sahtelenerek sinir asilamaz. Sinira takilan istek uca ulasmaz ve
// sozlesmedeki genel 401 ile reddedilir (fail-closed). Sinir instance basinadir; cok instance'ta toplam sinir
// instance sayisiyla carpilir, dagitik (paylasimli) limiter gerekir.
internal static class GirisHizSiniri
{
    public const string Politika = "giris";
    public const int EsZamanliIzin = 4;
    public const int EsZamanliKuyruk = 16;
    public const int DakikalikIzin = 30;

    public static IServiceCollection AddGirisHizSiniri(this IServiceCollection servisler) =>
        servisler.AddRateLimiter(secenekler =>
        {
            secenekler.AddPolicy(Politika, _ => RateLimitPartition.Get(Politika, _ => RateLimiter.CreateChained(
                new ConcurrencyLimiter(new ConcurrencyLimiterOptions
                {
                    PermitLimit = EsZamanliIzin,
                    QueueLimit = EsZamanliKuyruk,
                    QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                }),
                new TokenBucketRateLimiter(new TokenBucketRateLimiterOptions
                {
                    TokenLimit = DakikalikIzin,
                    TokensPerPeriod = DakikalikIzin,
                    ReplenishmentPeriod = TimeSpan.FromMinutes(1),
                    QueueLimit = 0,
                }))));
            secenekler.OnRejected = (baglam, _) =>
                new ValueTask(HataYaniti.KimlikDogrulanamadi(baglam.HttpContext).ExecuteAsync(baglam.HttpContext));
        });
}
