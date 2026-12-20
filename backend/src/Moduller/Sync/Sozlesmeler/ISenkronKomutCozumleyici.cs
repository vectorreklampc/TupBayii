namespace TupBayiProje.Moduller.Sync.Sozlesmeler;

// TBP-160 / sozlesme §4: komut tipi basina domain cozumleyici portu.
// Cozumleyici, intake dogrulamalarini gecmis ve sira slot'unu tuketmis
// bir zarf icin domain kararini verir; donen sonuc senkron_komut'un
// terminal durumudur. Cozumleyici sessiz merge yapamaz — sonuc kumesi
// kapalidir (KomutCozumSonuc); otomatik cozumleme icin tek yol
// domain'in kendi optimistic-version/bariyer kuralini Islendi veya
// Ret olarak raporlamasidir.
public interface ISenkronKomutCozumleyici
{
    Task<KomutCozumSonuc> CozAsync(SenkronZarf zarf, CancellationToken iptal);
}

// Komut tipi -> cozumleyici eslemesinin kapali kutugu. Kayitli olmayan
// komut tipi null doner: intake komutu KabulEdildi olarak kalici
// kuyruga yazar; domain dispatch'i sonraki akis ticket'larina aittir.
public interface ISenkronKomutCozumleyiciKutugu
{
    ISenkronKomutCozumleyici? Bul(string komutTipi);
}
