namespace TupBayiProje.Moduller.Notifications.Domain;

// Sozlesme 5.2/5.3 + 1/2 kisitlari: outbox tuketim kaydi ayri tablodur.
// Claim lease'li ve durable'dir; sureci coken claim'in lease'i dolunca
// sonraki isleyici denemeyi sayip yeniden sahiplenir. Watermark okuma
// yoktur — gec commit eden satir atlanmaz cunku eslestirme message_id
// uzerinden yapilir.
public sealed class BildirimTuketimi
{
    private BildirimTuketimi(Guid messageId, string kaynakTablo)
    {
        MessageId = messageId;
        KaynakTablo = kaynakTablo;
    }

    // Outbox satirinin message_id'si — dedup claim'in kendisi.
    public Guid MessageId { get; private set; }

    // Olayin geldigi outbox tablosu (teslimat_olay | gun_sonu_olay).
    public string KaynakTablo { get; private set; } = string.Empty;

    public BildirimTuketimDurumu Durum { get; private set; }

    public int DenemeSayisi { get; private set; }

    // Claim'in bitis zamani; gecmisse lease dolmus sayilir.
    public DateTimeOffset KilitZamani { get; private set; }

    // Kalici hata sinifi (karantina nedeni); transient denemelerde bos.
    public string? SonHata { get; private set; }

    public DateTimeOffset OlusturmaZamani { get; private set; }

    public DateTimeOffset GuncellemeZamani { get; private set; }

    public static BildirimTuketimi ClaimOlustur(
        Guid messageId, string kaynakTablo, DateTimeOffset simdi, TimeSpan kilitSuresi)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(kaynakTablo);
        return new BildirimTuketimi(messageId, kaynakTablo)
        {
            Durum = BildirimTuketimDurumu.Isleniyor,
            DenemeSayisi = 1,
            KilitZamani = simdi + kilitSuresi,
            OlusturmaZamani = simdi,
            GuncellemeZamani = simdi,
        };
    }

    // Lease'i dolmus claim'in yeniden sahiplenmesi — deneme sayisi artar.
    public void YenidenKilitle(DateTimeOffset simdi, TimeSpan kilitSuresi)
    {
        if (Durum is not BildirimTuketimDurumu.Isleniyor || KilitZamani > simdi)
        {
            throw new InvalidOperationException(
                $"BILDIRIM_DURUM_GECERSIZ: tuketim {MessageId} yeniden kilitlenemez " +
                $"(currentState={Durum}).");
        }

        DenemeSayisi += 1;
        KilitZamani = simdi + kilitSuresi;
        GuncellemeZamani = simdi;
    }

    public void IslendiIsaretle(DateTimeOffset simdi)
    {
        if (Durum is not BildirimTuketimDurumu.Isleniyor)
        {
            throw new InvalidOperationException(
                $"BILDIRIM_DURUM_GECERSIZ: tuketim {MessageId} Islendi " +
                $"isaretlenemez (currentState={Durum}).");
        }

        Durum = BildirimTuketimDurumu.Islendi;
        GuncellemeZamani = simdi;
    }

    public void KarantinayaAt(string? hata, DateTimeOffset simdi)
    {
        if (Durum is not BildirimTuketimDurumu.Isleniyor)
        {
            throw new InvalidOperationException(
                $"BILDIRIM_DURUM_GECERSIZ: tuketim {MessageId} Karantina " +
                $"isaretlenemez (currentState={Durum}).");
        }

        Durum = BildirimTuketimDurumu.Karantina;
        SonHata = hata;
        GuncellemeZamani = simdi;
    }
}
