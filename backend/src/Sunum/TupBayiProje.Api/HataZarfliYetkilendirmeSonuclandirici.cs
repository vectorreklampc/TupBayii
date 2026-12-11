using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;

namespace TupBayiProje.Api;

// Politika reddedildiginde (or. operator token'i tenant ucunda) varsayilan 403 plain-text'i
// HATA_ZARFI eneline cevirir; kimlik dogrulanamayan istekler varsayilan 401 akisinda kalir.
internal sealed class HataZarfliYetkilendirmeSonuclandirici : IAuthorizationMiddlewareResultHandler
{
    private readonly AuthorizationMiddlewareResultHandler varsayilan = new();

    public Task HandleAsync(
        RequestDelegate sonraki,
        HttpContext baglam,
        AuthorizationPolicy politika,
        PolicyAuthorizationResult sonuc)
    {
        if (sonuc.Forbidden)
        {
            return HataYaniti.Yasak(baglam).ExecuteAsync(baglam);
        }

        return varsayilan.HandleAsync(sonraki, baglam, politika, sonuc);
    }
}
