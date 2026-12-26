namespace TupBayiProje.Moduller.Notifications.Domain;

// SOT-NOT-001 / sozlesme 5.2: kanal teslim durumu. Susturuldu ve Karantina
// terminaldir; Iletildi de terminaldir (uygulama ici kanal).
public enum BildirimDurumu
{
    Planlandi = 0,
    Gonderiliyor = 1,
    Iletildi = 2,
    Susturuldu = 3,
    Karantina = 4,
}
