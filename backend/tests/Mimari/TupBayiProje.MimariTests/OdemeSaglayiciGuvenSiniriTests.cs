using System.Reflection;
using System.Runtime.CompilerServices;
using TupBayiProje.Moduller.Billing.Domain;
using Xunit;

namespace TupBayiProje.MimariTests;

// TBP-168: provider dogrulama sonucu/veri tipleri ve saglayici olay artefakti
// yalniz Billing.Altyapi'nin (adapter) mint edebildigi internal-ctor'lu sealed
// class'lar ve korumali entity'dir — modul disi sahte uretim, dis assembly
// turetmesi, public set/init kurcalamasi ve friend listesi genislemesi bu
// testle sabitlenir (DogrulanmisTenantBaglamiSozlesmesiTests emsali).
public sealed class OdemeSaglayiciGuvenSiniriTests
{
    private static readonly Type[] GuvenTipleri =
    [
        typeof(OdemeSaglayiciOlayi),
        typeof(DogrulanmisSaglayiciOlayVerisi),
        typeof(SaglayiciOlayDogrulamaSonucu),
        typeof(SaglayiciDenemeSonucu),
        typeof(SaglayiciKomutSonucu),
        typeof(SaglayiciOlayDogrulamaSonucu.ImzaGecersiz),
        typeof(SaglayiciOlayDogrulamaSonucu.YukGecersiz),
        typeof(SaglayiciOlayDogrulamaSonucu.Dogrulanmis),
        typeof(SaglayiciOlayDogrulamaSonucu.Karantina),
        typeof(SaglayiciDenemeSonucu.Kabul),
        typeof(SaglayiciDenemeSonucu.GeciciHata),
        typeof(SaglayiciDenemeSonucu.KaliciHata),
        typeof(SaglayiciKomutSonucu.Tamam),
        typeof(SaglayiciKomutSonucu.GeciciHata),
        typeof(SaglayiciKomutSonucu.KaliciHata),
    ];

    [Fact]
    public void GuvenTipleri_PublicKurucuyaSahipDegildir()
    {
        Assert.All(GuvenTipleri, tip =>
            Assert.Empty(tip.GetConstructors(BindingFlags.Public | BindingFlags.Instance)));
    }

    [Fact]
    public void GuvenTipleri_PublicSetterVeInitIcermez()
    {
        Assert.All(GuvenTipleri, tip => Assert.All(
            tip.GetProperties(BindingFlags.Public | BindingFlags.Instance),
            ozellik => Assert.True(ozellik.SetMethod is null || !ozellik.SetMethod.IsPublic)));
    }

    // Kapali kumenin gercekten kapali kalmasi: non-sealed record tabanlarinin
    // sentezledigi protected copy ctor dis assembly'den turetmeye izin verirdi.
    // Abstract class + private ctor ile family/protected kurucu da kapatilir.
    [Fact]
    public void GuvenTipleri_AssemblyDisindanErisilebilirKurucuYok()
    {
        Assert.All(GuvenTipleri, tip => Assert.DoesNotContain(
            tip.GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance),
            kurucu => kurucu.IsPublic || kurucu.IsFamily || kurucu.IsFamilyOrAssembly));
    }

    // Yeni varyant GuvenTipleri'ne yazilmadan eklenirse testten kacmasin:
    // kapali tabanlarin nested tipleri kesfedilir ve listede sabitlenir.
    [Fact]
    public void KapaliKumeler_VaryantlarKesfedilirVeSabitlenir()
    {
        var varyantlar = new[]
            {
                typeof(SaglayiciOlayDogrulamaSonucu),
                typeof(SaglayiciDenemeSonucu),
                typeof(SaglayiciKomutSonucu),
            }
            .SelectMany(taban => taban.GetNestedTypes(BindingFlags.Public));

        Assert.All(varyantlar, tip =>
        {
            Assert.True(tip.IsSealed);
            Assert.Contains(tip, GuvenTipleri);
        });
    }

    // Public uretici hicbir guven tipinde ve Billing.Domain'in baska public
    // tipinde olamaz — mint yollari yalniz internal seam'lerdir. Interface
    // taramanin disindadir: IOdemeSaglayicisi donusleri tasarlanmis sonuc
    // akisidir, uretim adapter icindedir. Task<>/koleksiyon icindeki donus de
    // uretim sayilir (DogrulanmisTenantBaglamiSozlesmesiTests emsali).
    [Fact]
    public void GuvenTipleri_PublicUretimYok()
    {
        var ureticiler = typeof(OdemeNiyeti).Assembly.GetExportedTypes()
            .Where(tip => !tip.IsInterface)
            .SelectMany(tip => tip.GetMethods(
                BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            .Where(metot => !metot.IsSpecialName)
            .Where(metot => GuvenTipiIcerir(metot.ReturnType))
            .Select(metot => $"{metot.DeclaringType!.FullName}.{metot.Name}");

        Assert.Empty(ureticiler);
    }

    private static bool GuvenTipiIcerir(Type tip) =>
        GuvenTipleri.Contains(tip) ||
        (tip.HasElementType && GuvenTipiIcerir(tip.GetElementType()!)) ||
        (tip.IsGenericType && tip.GetGenericArguments().Any(GuvenTipiIcerir));

    // Internal uretim seam'i friend assembly'lere aciktir; liste tam
    // esitlikle sabitlenir, genisleme bilincli karar ister.
    [Fact]
    public void BillingDomain_FriendAssemblyKumesiTamOlarakSabittir()
    {
        var friendler = typeof(OdemeNiyeti).Assembly
            .GetCustomAttributes<InternalsVisibleToAttribute>()
            .Select(nitelik => nitelik.AssemblyName)
            .Order(StringComparer.Ordinal);

        Assert.Equal(
            [
                "TupBayiProje.BirimTests",
                "TupBayiProje.EntegrasyonTests",
                "TupBayiProje.Moduller.Billing.Altyapi",
            ],
            friendler);
    }
}
