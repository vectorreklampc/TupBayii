namespace TupBayiProje.Moduller.Sync.Domain;

// Sozlesme §5: (tenant, cihaz) bazinda son islenen sira — tenant DB'de
// saklandigindan tenant boyutu saklidir; cihaz bazli monoton sayactir.
public sealed class CihazSenkronDurumu
{
    private CihazSenkronDurumu() { } // EF Core

    public CihazSenkronDurumu(Guid cihazId, long sonIslenenSira, DateTimeOffset guncellemeZamani)
    {
        CihazId = cihazId;
        SonIslenenSira = sonIslenenSira;
        GuncellemeZamani = guncellemeZamani;
    }

    public Guid CihazId { get; private set; }

    public long SonIslenenSira { get; private set; }

    public DateTimeOffset GuncellemeZamani { get; private set; }

    // Sira geri alinamaz: yalniz daha buyuk sira ilerletir (§5 — out-of-order
    // komut mevcut state'i geri alamaz).
    public void Ilerlet(long gelenSira, DateTimeOffset simdi)
    {
        if (gelenSira > SonIslenenSira)
        {
            SonIslenenSira = gelenSira;
        }
        GuncellemeZamani = simdi;
    }
}
