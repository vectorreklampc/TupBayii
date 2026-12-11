namespace TupBayiProje.Moduller.Tenancy.Sozlesmeler;

// TBP-86 / ADR-016: tenant DB migration icerigi moduller ile Tenancy arasindaki tek
// contract'tir. Business modul kendi tup-sema DDL adimlarini buradan beyan eder;
// Tenancy'deki SqlTenantMigrationUygulayici bunlari forward-only ve idempotent uygular.
// SurumId kanonik yyyyMMddHHmmss_Ad bicimindedir (Tenancy.Domain SurumKimligiDogrulayici
// ile ayni kalip); sabit genislikli zaman damgasi ordinal siralamayi monotonlukla esdeger kilar.
public sealed record TenantMigrationAdimi(
    string SurumId,
    IReadOnlyList<string> SqlKomutlari);
