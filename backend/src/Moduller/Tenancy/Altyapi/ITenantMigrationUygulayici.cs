namespace TupBayiProje.Moduller.Tenancy.Altyapi;

// TBP-67 / ADR-016: tenant DB'sine fiziksel migration uygulayan port. Uygulama
// idempotent olmalidir — claim sonrasi worker dusmesi isi Calisiyor'da birakir ve
// tekrar kosum ayni adimlari yeniden oynatabilir. Icerik uretimi (tenant migration
// adimlarinin kaynagi) TBP-68+ kapsamindadir; worker port uzerinden cagirir.
public interface ITenantMigrationUygulayici
{
    Task UygulaAsync(
        string tenantBaglantiDizesi, string hedefSurumId, CancellationToken cancellationToken = default);
}
