using TupBayiProje.Moduller.TenantOperations.Domain;
using Xunit;

namespace TupBayiProje.BirimTests.TenantOperations;

// TBP-90 / SOT-OPS-001: isletme operasyon ayarlari — isletme basina tek
// kayit, kisitli varsayilanlar, tum politika alanlari atomik guncellenir.
public sealed class IsletmeOperasyonAyarlariTests
{
    private static readonly DateTimeOffset Simdi = new(2026, 12, 12, 16, 0, 0, TimeSpan.Zero);
    private static readonly Guid IsletmeId = Guid.CreateVersion7();

    [Fact]
    public void Olustur_KisitliVarsayilanlarlaKurar()
    {
        var ayarlar = IsletmeOperasyonAyarlari.Olustur(IsletmeId, Simdi);

        Assert.NotEqual(Guid.Empty, ayarlar.Id);
        Assert.Equal(7, ayarlar.Id.Version);
        Assert.Equal(IsletmeId, ayarlar.IsletmeId);
        Assert.False(ayarlar.NegatifStokIzinli);
        Assert.True(ayarlar.FiyatDegisikligiYoneticiOnayiZorunlu);
        Assert.True(ayarlar.KrediLimitAsimiYoneticiOnayiZorunlu);
        Assert.True(ayarlar.SayimFarkiGerekceZorunlu);
        Assert.False(ayarlar.FarkliMarkaDegisimiIzinli);
        Assert.True(ayarlar.GunSonuFarkOnayiZorunlu);
        Assert.Equal(Simdi, ayarlar.OlusturmaZamani);
        Assert.Equal(Simdi, ayarlar.GuncellemeZamani);
    }

    [Fact]
    public void Olustur_BosIsletmeKimligi_Reddeder() =>
        Assert.Throws<ArgumentException>(() => IsletmeOperasyonAyarlari.Olustur(Guid.Empty, Simdi));

    [Fact]
    public void Guncelle_TumAlanlariAtomikDegistirir()
    {
        var ayarlar = IsletmeOperasyonAyarlari.Olustur(IsletmeId, Simdi);
        var sonra = Simdi.AddHours(1);

        ayarlar.Guncelle(
            negatifStokIzinli: true,
            fiyatDegisikligiYoneticiOnayiZorunlu: false,
            krediLimitAsimiYoneticiOnayiZorunlu: false,
            sayimFarkiGerekceZorunlu: false,
            farkliMarkaDegisimiIzinli: true,
            gunSonuFarkOnayiZorunlu: false,
            simdi: sonra);

        Assert.True(ayarlar.NegatifStokIzinli);
        Assert.False(ayarlar.FiyatDegisikligiYoneticiOnayiZorunlu);
        Assert.False(ayarlar.KrediLimitAsimiYoneticiOnayiZorunlu);
        Assert.False(ayarlar.SayimFarkiGerekceZorunlu);
        Assert.True(ayarlar.FarkliMarkaDegisimiIzinli);
        Assert.False(ayarlar.GunSonuFarkOnayiZorunlu);
        Assert.Equal(Simdi, ayarlar.OlusturmaZamani);
        Assert.Equal(sonra, ayarlar.GuncellemeZamani);
    }
}
