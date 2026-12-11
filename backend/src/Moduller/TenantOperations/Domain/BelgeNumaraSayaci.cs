namespace TupBayiProje.Moduller.TenantOperations.Domain;

// TBP-91: isletme + belge turu + yil basina tek sayac kaydi. Sayacin atomik
// artimi BelgeNumaraUretici'nin INSERT ... ON CONFLICT DO UPDATE RETURNING
// komutuyla yapilir — bu entity EF ile okuma/mapping icindir.
public sealed class BelgeNumaraSayaci
{
    public const int SiraHaneSayisi = 6;

    private BelgeNumaraSayaci(Guid id, Guid isletmeId, BelgeTuru turu, int yil, long sonSira)
    {
        Id = id;
        IsletmeId = isletmeId;
        Turu = turu;
        Yil = yil;
        SonSira = sonSira;
    }

    public Guid Id { get; private set; }

    public Guid IsletmeId { get; private set; }

    public BelgeTuru Turu { get; private set; }

    public int Yil { get; private set; }

    public long SonSira { get; private set; }

    public DateTimeOffset OlusturmaZamani { get; private set; }

    public static string NumaraMetni(BelgeTuru turu, int yil, long sira)
    {
        if (sira <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(sira), sira, "Sira pozitif olmalidir.");
        }

        if (yil < 1 || yil > 9999)
        {
            throw new ArgumentOutOfRangeException(nameof(yil), yil, "Yil 1..9999 olmalidir.");
        }

        return $"{turu.Onek()}-{yil:D4}-{sira:D6}";
    }
}
