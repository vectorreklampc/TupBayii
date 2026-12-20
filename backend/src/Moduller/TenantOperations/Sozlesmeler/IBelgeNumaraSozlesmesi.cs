using System.Data.Common;

namespace TupBayiProje.Moduller.TenantOperations.Sozlesmeler;

// TBP-91 + Satis-POS sozlesmesi 2.6: insan okunabilir belge numarasi
// yalniz Tenant Operations'in authoritative sozlugunden uretilir.
// baglanti + islem cagiranin tek commit siniridir — sayac artimi ayni
// transaction'a katilir, boylece cagiran rollback'inde numara yanmaz
// ve uretim kismi-commit birakmaz.
public interface IBelgeNumaraSozlesmesi
{
    // SAT-YYYY-NNNNNN biciminde siradaki satis belge numarasi.
    Task<string> SonrakiSatisNumarasiAsync(
        DbConnection baglanti,
        DbTransaction islem,
        Guid isletmeId,
        int yil,
        CancellationToken iptal = default);

    // ORD-YYYY-NNNNNN biciminde siradaki siparis belge numarasi
    // (TBP-131 / Siparis-Teslimat-Filo sozlesmesi 2.1).
    Task<string> SonrakiSiparisNumarasiAsync(
        DbConnection baglanti,
        DbTransaction islem,
        Guid isletmeId,
        int yil,
        CancellationToken iptal = default);

    // TAH-YYYY-NNNNNN biciminde siradaki tahsilat makbuz numarasi
    // (TBP-144 / SOT-ACC-002 sozlesmesi 2.3; BelgeTuru.Tahsilat).
    Task<string> SonrakiTahsilatNumarasiAsync(
        DbConnection baglanti,
        DbTransaction islem,
        Guid isletmeId,
        int yil,
        CancellationToken iptal = default);

    // DUZ-YYYY-NNNNNN biciminde siradaki duzeltme belge numarasi
    // (TBP-148 / SOT-ACC-002 sozlesmesi 3; BelgeTuru.Duzeltme).
    Task<string> SonrakiDuzeltmeNumarasiAsync(
        DbConnection baglanti,
        DbTransaction islem,
        Guid isletmeId,
        int yil,
        CancellationToken iptal = default);
}
