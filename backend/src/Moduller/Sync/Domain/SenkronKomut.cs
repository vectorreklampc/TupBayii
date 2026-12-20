namespace TupBayiProje.Moduller.Sync.Domain;

// Sozlesme §2/§4/§5: server tarafi islenen-komut kaydi — append-only
// (tup.senkron_komut). komutId dedupe'un ve replay kanitinin otoritesidir;
// durum tek defa yazilir, sonradan degistirilmez (terminal immutable).
public sealed class SenkronKomut
{
    private SenkronKomut() { } // EF Core

    public SenkronKomut(
        Guid komutId,
        string idempotencyKey,
        string payloadJson,
        string payloadHash,
        Guid actorKullaniciId,
        Guid cihazId,
        long cihazSirasi,
        string komutTipi,
        int zarfRevizyonu,
        SenkronKomutDurumu durum,
        string? terminalKod,
        DateTimeOffset kabulZamani,
        Guid? oncekiKomutId = null)
    {
        KomutId = komutId;
        IdempotencyKey = idempotencyKey;
        PayloadJson = payloadJson;
        PayloadHash = payloadHash;
        ActorKullaniciId = actorKullaniciId;
        CihazId = cihazId;
        CihazSirasi = cihazSirasi;
        KomutTipi = komutTipi;
        ZarfRevizyonu = zarfRevizyonu;
        Durum = durum;
        TerminalKod = terminalKod;
        KabulZamani = kabulZamani;
        OncekiKomutId = oncekiKomutId;
    }

    public Guid KomutId { get; private set; }

    public string IdempotencyKey { get; private set; } = string.Empty;

    // §4: ayni idempotencyKey + ayni payload replay; farkli payload
    // IDEMPOTENCY_CONFLICT. Karsilastirma ham payloadJson metni uzerinden
    // yapilir — istemci tekrar denemesi saklanan zarf metnini aynen gonderir;
    // ozet replay'te karsilastirmayi hizlandirir, esitlik metin uzerindedir.
    public string PayloadJson { get; private set; } = string.Empty;

    public string PayloadHash { get; private set; } = string.Empty;

    public Guid ActorKullaniciId { get; private set; }

    public Guid CihazId { get; private set; }

    public long CihazSirasi { get; private set; }

    public string KomutTipi { get; private set; } = string.Empty;

    public int ZarfRevizyonu { get; private set; }

    public SenkronKomutDurumu Durum { get; private set; }

    public string? TerminalKod { get; private set; }

    // §5: server saati — istemci saati siralama authority degildir.
    public DateTimeOffset KabulZamani { get; private set; }

    public Guid? OncekiKomutId { get; private set; }
}
