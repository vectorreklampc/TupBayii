namespace TupBayiProje.Moduller.Notifications.Domain;

// Sozlesme 5.2: kullanici aksiyon durumu teslim durumundan ayriktir.
// Okunmadi -> Okundu veya -> AksiyonAlindi; geriye donus yoktur.
public enum BildirimKullaniciDurumu
{
    Okunmadi = 0,
    Okundu = 1,
    AksiyonAlindi = 2,
}
